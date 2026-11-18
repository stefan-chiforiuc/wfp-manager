using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.Security.Authentication.Identity;
using Windows.Win32.System.Diagnostics.Debug;
using Windows.Win32.System.LibraryLoader;
using Windows.Win32.System.Threading;
using WfpManager.Core.Model;

namespace WfpManager.Core.Services;

/// <summary>
/// "Who changed the filters": manages the WFP audit policy and reads/watches the Security log
/// events 5440-5450 (Filtering Platform Policy Change), resolving the process that made each change.
/// </summary>
public sealed unsafe class AuditService : IDisposable
{
    /// <summary>Audit subcategory "Filtering Platform Policy Change".</summary>
    public static readonly Guid FilteringPlatformPolicyChange = new("0CCE9233-69AE-11D9-BED3-505054503030");

    /// <summary>Audit subcategory "Other Policy Change Events" (event 5447 is documented under it).</summary>
    public static readonly Guid OtherPolicyChange = new("0CCE9234-69AE-11D9-BED3-505054503030");

    private const string EventXPathIds = "(EventID >= 5440 and EventID <= 5450)";
    private const uint PolicyAuditSuccess = 0x1;
    private const uint PolicyAuditFailure = 0x2;
    private const uint PolicyAuditNone = 0x4;
    private static readonly XNamespace EventNs = "http://schemas.microsoft.com/win/2004/08/events/event";

    private readonly ConcurrentDictionary<string, string> _parameterMessages = new();
    private readonly ConcurrentDictionary<int, (DateTime Start, string Path)?> _processCache = new();
    private EventLogWatcher? _watcher;

    public event Action<WfpAuditEvent>? EventReceived;

    // ------------------------------------------------------------------ audit policy

    public IReadOnlyList<AuditSubcategoryState> GetPolicy()
    {
        EnableSecurityPrivilege();
        var guids = stackalloc Guid[] { FilteringPlatformPolicyChange, OtherPolicyChange };
        AUDIT_POLICY_INFORMATION* info = null;
        if (!PInvoke.AuditQuerySystemPolicy(guids, 2, &info))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "AuditQuerySystemPolicy failed");
        }

        try
        {
            return
            [
                ToState(info[0], "Filtering Platform Policy Change"),
                ToState(info[1], "Other Policy Change Events"),
            ];
        }
        finally
        {
            PInvoke.AuditFree(info);
        }

        static AuditSubcategoryState ToState(AUDIT_POLICY_INFORMATION i, string name)
            => new(i.AuditSubCategoryGuid, name, (i.AuditingInformation & PolicyAuditSuccess) != 0, (i.AuditingInformation & PolicyAuditFailure) != 0);
    }

    public void SetPolicy(Guid subcategory, bool success, bool failure)
    {
        EnableSecurityPrivilege();
        var info = new AUDIT_POLICY_INFORMATION
        {
            AuditSubCategoryGuid = subcategory,
            AuditingInformation = !success && !failure
                ? PolicyAuditNone
                : (success ? PolicyAuditSuccess : 0) | (failure ? PolicyAuditFailure : 0),
        };
        if (!PInvoke.AuditSetSystemPolicy(&info, 1))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "AuditSetSystemPolicy failed");
        }
    }

    /// <summary>The audit APIs require SeSecurityPrivilege to be enabled in the process token.</summary>
    private static void EnableSecurityPrivilege()
    {
        HANDLE token;
        if (!PInvoke.OpenProcessToken(PInvoke.GetCurrentProcess(), TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY, &token))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "OpenProcessToken failed");
        }

        try
        {
            LUID luid;
            fixed (char* name = PInvoke.SE_SECURITY_NAME)
            {
                if (!PInvoke.LookupPrivilegeValue(default, name, &luid))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "LookupPrivilegeValue failed");
                }
            }

            TOKEN_PRIVILEGES privileges = default;
            privileges.PrivilegeCount = 1;
            privileges.Privileges[0] = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED };
            if (!PInvoke.AdjustTokenPrivileges(token, false, &privileges, 0, null, null))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "AdjustTokenPrivileges failed");
            }

            const int ERROR_NOT_ALL_ASSIGNED = 1300;
            if (Marshal.GetLastPInvokeError() == ERROR_NOT_ALL_ASSIGNED)
            {
                throw new UnauthorizedAccessException("SeSecurityPrivilege is not held. Run the application as administrator.");
            }
        }
        finally
        {
            PInvoke.CloseHandle(token);
        }
    }

    // ------------------------------------------------------------------ events

    /// <summary>Reads WFP policy-change events from the Security log, newest first.</summary>
    public List<WfpAuditEvent> ReadEvents(DateTimeOffset since, DateTimeOffset? until = null, int max = 5000)
    {
        var timeFilter = $"TimeCreated[@SystemTime >= '{since.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}'";
        if (until is { } u)
        {
            timeFilter += $" and @SystemTime <= '{u.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}'";
        }

        var query = new EventLogQuery("Security", PathType.LogName, $"*[System[{EventXPathIds} and {timeFilter}]]]")
        {
            ReverseDirection = true,
        };

        var list = new List<WfpAuditEvent>();
        using var reader = new EventLogReader(query);
        for (var record = reader.ReadEvent(); record is not null && list.Count < max; record = reader.ReadEvent())
        {
            using (record)
            {
                list.Add(Enrich(ParseEventXml(record.ToXml()), live: false));
            }
        }

        return list;
    }

    public bool IsWatching => _watcher?.Enabled == true;

    /// <summary>Starts a live watcher; process paths are resolved immediately so short-lived processes are captured.</summary>
    public void StartWatching()
    {
        if (_watcher is not null)
        {
            _watcher.Enabled = true;
            return;
        }

        var query = new EventLogQuery("Security", PathType.LogName, $"*[System[{EventXPathIds}]]");
        _watcher = new EventLogWatcher(query);
        _watcher.EventRecordWritten += (_, e) =>
        {
            if (e.EventRecord is null)
            {
                return;
            }

            using (e.EventRecord)
            {
                try
                {
                    EventReceived?.Invoke(Enrich(ParseEventXml(e.EventRecord.ToXml()), live: true));
                }
                catch (Exception)
                {
                    // Ignore malformed records.
                }
            }
        };
        _watcher.Enabled = true;
    }

    public void StopWatching()
    {
        if (_watcher is not null)
        {
            _watcher.Enabled = false;
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    /// <summary>Parses the XML of a 5440-5450 event (see the event 5447 documentation for the schema).</summary>
    public static WfpAuditEvent ParseEventXml(string xml)
    {
        var doc = XDocument.Parse(xml);
        var system = doc.Root!.Element(EventNs + "System")!;
        var data = doc.Root.Element(EventNs + "EventData")?
            .Elements(EventNs + "Data")
            .Where(d => d.Attribute("Name") is not null)
            .GroupBy(d => d.Attribute("Name")!.Value)
            .ToDictionary(g => g.Key, g => g.First().Value)
            ?? [];

        var eventId = int.Parse(system.Element(EventNs + "EventID")!.Value, CultureInfo.InvariantCulture);
        var time = DateTimeOffset.Parse(system.Element(EventNs + "TimeCreated")!.Attribute("SystemTime")!.Value, CultureInfo.InvariantCulture).ToLocalTime();
        var recordId = long.Parse(system.Element(EventNs + "EventRecordID")?.Value ?? "0", CultureInfo.InvariantCulture);

        var objectType = eventId switch
        {
            5440 or 5446 => "Callout",
            5441 or 5447 => "Filter",
            5442 or 5448 => "Provider",
            5443 or 5449 => "ProviderContext",
            5444 or 5450 => "SubLayer",
            _ => "Unknown",
        };

        string? Get(string name) => data.TryGetValue(name, out var v) && !string.IsNullOrWhiteSpace(v) && v != "-" ? v.Trim() : null;
        static Guid? G(string? v) => Guid.TryParse(v, out var g) ? g : null;

        var prefix = objectType switch
        {
            "Callout" => "Callout",
            "Filter" => "Filter",
            "Provider" => "Provider",
            "ProviderContext" => "ProviderContext",
            "SubLayer" => "SubLayer",
            _ => "Filter",
        };

        var changeType = eventId < 5446 ? "Present at startup" : Get("ChangeType") ?? string.Empty;

        return new WfpAuditEvent
        {
            RecordId = recordId,
            EventId = eventId,
            TimeCreated = time,
            ObjectType = objectType,
            ChangeType = changeType,
            ProcessId = int.TryParse(Get("ProcessId"), CultureInfo.InvariantCulture, out var pid) ? pid : null,
            UserSid = Get("UserSid"),
            UserName = Get("UserName"),
            ProviderKey = G(Get("ProviderKey")),
            ProviderName = Get("ProviderName"),
            ObjectKey = G(Get(prefix + "Key")),
            ObjectName = Get(prefix + "Name"),
            ObjectId = ulong.TryParse(Get(prefix + "Id"), CultureInfo.InvariantCulture, out var oid) ? oid : null,
            LayerKey = G(Get("LayerKey")),
            LayerName = Get("LayerName"),
            Weight = Get("Weight"),
            Conditions = Get("Conditions"),
            Action = Get("Action"),
            CalloutKey = objectType == "Filter" ? G(Get("CalloutKey")) : null,
            CalloutName = objectType == "Filter" ? Get("CalloutName") : null,
            RawData = data,
        };
    }

    /// <summary>Resolves %%NNNN insertion strings (localized) and the process image path.</summary>
    private WfpAuditEvent Enrich(WfpAuditEvent e, bool live) => e with
    {
        ChangeType = ResolveParameter(e.ChangeType),
        Action = e.Action is null ? null : ResolveParameter(e.Action),
        ProcessPath = e.ProcessId is { } pid ? ResolveProcess(pid, e.TimeCreated, live) : null,
    };

    private string ResolveParameter(string value)
    {
        if (!value.StartsWith("%%", StringComparison.Ordinal) || !uint.TryParse(value.AsSpan(2), CultureInfo.InvariantCulture, out var id))
        {
            return value;
        }

        return _parameterMessages.GetOrAdd(value, _ => FormatParameterMessage(id) ?? value);
    }

    /// <summary>Security-Auditing parameter strings live in msobjs.dll's message table.</summary>
    private static string? FormatParameterMessage(uint id)
    {
        HMODULE module;
        fixed (char* name = "msobjs.dll")
        {
            module = PInvoke.LoadLibraryEx(name, default, LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_AS_IMAGE_RESOURCE);
        }

        if (module.IsNull)
        {
            return null;
        }

        try
        {
            var buffer = stackalloc char[512];
            var length = PInvoke.FormatMessage(
                FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_FROM_HMODULE | FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_IGNORE_INSERTS,
                module.Value,
                id,
                0,
                new PWSTR(buffer),
                512,
                null);
            return length == 0 ? null : new string(buffer, 0, (int)length).Trim();
        }
        finally
        {
            PInvoke.FreeLibrary(module);
        }
    }

    /// <summary>
    /// Resolves the image path of a process id. For historical events the PID may have been reused, so the
    /// process start time is compared with the event time and the result is flagged when it is unreliable.
    /// </summary>
    private string? ResolveProcess(int pid, DateTimeOffset eventTime, bool live)
    {
        if (pid == 4)
        {
            return "System";
        }

        var info = _processCache.GetOrAdd(pid, static p => QueryProcess(p));
        if (info is null)
        {
            return live ? "(process already exited)" : "(process no longer running)";
        }

        var (start, path) = info.Value;
        if (!live && start > eventTime.UtcDateTime)
        {
            return $"(PID reused - now {Path.GetFileName(path)})";
        }

        return ServicesFor(pid) is { } services ? $"{path} [{services}]" : path;
    }

    private Dictionary<int, List<string>> _services = [];
    private DateTime _servicesAt;

    /// <summary>Names of the services hosted by a process (svchost.exe hosts e.g. mpssvc, BFE).</summary>
    private string? ServicesFor(int pid)
    {
        lock (_processCache)
        {
            if (DateTime.UtcNow - _servicesAt > TimeSpan.FromSeconds(10))
            {
                _services = ServiceLookup.GetServicesByProcessId();
                _servicesAt = DateTime.UtcNow;
            }

            return _services.TryGetValue(pid, out var list) ? string.Join(", ", list) : null;
        }
    }

    private static (DateTime Start, string Path)? QueryProcess(int pid)
    {
        var handle = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (handle.IsNull)
        {
            return null;
        }

        try
        {
            var buffer = stackalloc char[1024];
            uint size = 1024;
            if (!PInvoke.QueryFullProcessImageName(handle, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, new PWSTR(buffer), &size))
            {
                return null;
            }

            var path = new string(buffer, 0, (int)size);
            DateTime start;
            try
            {
                using var process = Process.GetProcessById(pid);
                start = process.StartTime.ToUniversalTime();
            }
            catch (Exception)
            {
                start = DateTime.MinValue;
            }

            return (start, path);
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }
    }

    /// <summary>Clears the PID cache (call before a fresh historical query).</summary>
    public void ClearProcessCache() => _processCache.Clear();
}
