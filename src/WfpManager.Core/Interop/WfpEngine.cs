using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.WindowsFilteringPlatform;
using Windows.Win32.Security;
using WfpManager.Core.Model;

namespace WfpManager.Core.Interop;

/// <summary>
/// A (non-dynamic) session to the Base Filtering Engine. All calls are serialized because a WFP session
/// supports a single transaction at a time.
/// </summary>
public sealed unsafe class WfpEngine : IDisposable
{
    private const uint RPC_C_AUTHN_WINNT = 10;
    private const uint PageSize = 1000;
    private readonly EngineSafeHandle _handle;
    private readonly Lock _gate = new();

    private WfpEngine(EngineSafeHandle handle) => _handle = handle;

    /// <summary>Opens a session to the local filter engine. Requires administrator rights for most operations.</summary>
    public static WfpEngine Open(string sessionName = "WFP Manager")
    {
        FWPM_SESSION0 session = default;
        FWPM_ENGINE_HANDLE engine;
        fixed (char* name = sessionName)
        {
            session.displayData.name = new PWSTR(name);
            session.txnWaitTimeoutInMSec = 15_000;
            WfpException.Check(PInvoke.FwpmEngineOpen0(default, RPC_C_AUTHN_WINNT, null, &session, &engine), "FwpmEngineOpen0");
        }

        return new WfpEngine(new EngineSafeHandle((nint)engine.Value));
    }

    private FWPM_ENGINE_HANDLE Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_handle.IsClosed, this);
            return new FWPM_ENGINE_HANDLE(_handle.DangerousGetHandle());
        }
    }

    public void Dispose() => _handle.Dispose();

    // ---------------------------------------------------------------- enumeration

    private delegate uint EnumNext<THandle, T>(FWPM_ENGINE_HANDLE engine, THandle enumHandle, uint requested, T*** entries, uint* returned)
        where T : unmanaged;

    private delegate TOut MapItem<T, TOut>(T* item) where T : unmanaged;

    private List<TOut> Enumerate<THandle, T, TOut>(
        Func<FWPM_ENGINE_HANDLE, THandle> create,
        EnumNext<THandle, T> next,
        Func<FWPM_ENGINE_HANDLE, THandle, uint> destroy,
        MapItem<T, TOut> map,
        string what,
        int max = int.MaxValue)
        where T : unmanaged
    {
        lock (_gate)
        {
            var engine = Handle;
            var enumHandle = create(engine);
            var result = new List<TOut>();
            try
            {
                while (result.Count < max)
                {
                    T** entries = null;
                    uint count = 0;
                    WfpException.Check(next(engine, enumHandle, PageSize, &entries, &count), what);
                    try
                    {
                        for (var i = 0; i < count && result.Count < max; i++)
                        {
                            result.Add(map(entries[i]));
                        }
                    }
                    finally
                    {
                        if (entries != null)
                        {
                            PInvoke.FwpmFreeMemory0((void**)&entries);
                        }
                    }

                    if (count < PageSize)
                    {
                        break;
                    }
                }
            }
            finally
            {
                destroy(engine, enumHandle);
            }

            return result;
        }
    }

    public List<FilterInfo> GetFilters() => Enumerate<FWPM_FILTER_ENUM_HANDLE, FWPM_FILTER0, FilterInfo>(
        e => { FWPM_FILTER_ENUM_HANDLE h; WfpException.Check(PInvoke.FwpmFilterCreateEnumHandle0(e, null, &h), "FwpmFilterCreateEnumHandle0"); return h; },
        PInvoke.FwpmFilterEnum0,
        PInvoke.FwpmFilterDestroyEnumHandle0,
        ObjectMapper.ToFilter,
        "FwpmFilterEnum0");

    public List<LayerInfo> GetLayers() => Enumerate<FWPM_LAYER_ENUM_HANDLE, FWPM_LAYER0, LayerInfo>(
        e => { FWPM_LAYER_ENUM_HANDLE h; WfpException.Check(PInvoke.FwpmLayerCreateEnumHandle0(e, null, &h), "FwpmLayerCreateEnumHandle0"); return h; },
        PInvoke.FwpmLayerEnum0,
        PInvoke.FwpmLayerDestroyEnumHandle0,
        ObjectMapper.ToLayer,
        "FwpmLayerEnum0");

    public List<SubLayerInfo> GetSubLayers() => Enumerate<FWPM_SUBLAYER_ENUM_HANDLE, FWPM_SUBLAYER0, SubLayerInfo>(
        e => { FWPM_SUBLAYER_ENUM_HANDLE h; WfpException.Check(PInvoke.FwpmSubLayerCreateEnumHandle0(e, null, &h), "FwpmSubLayerCreateEnumHandle0"); return h; },
        PInvoke.FwpmSubLayerEnum0,
        PInvoke.FwpmSubLayerDestroyEnumHandle0,
        ObjectMapper.ToSubLayer,
        "FwpmSubLayerEnum0");

    public List<ProviderInfo> GetProviders() => Enumerate<FWPM_PROVIDER_ENUM_HANDLE, FWPM_PROVIDER0, ProviderInfo>(
        e => { FWPM_PROVIDER_ENUM_HANDLE h; WfpException.Check(PInvoke.FwpmProviderCreateEnumHandle0(e, null, &h), "FwpmProviderCreateEnumHandle0"); return h; },
        PInvoke.FwpmProviderEnum0,
        PInvoke.FwpmProviderDestroyEnumHandle0,
        ObjectMapper.ToProvider,
        "FwpmProviderEnum0");

    public List<CalloutInfo> GetCallouts() => Enumerate<FWPM_CALLOUT_ENUM_HANDLE, FWPM_CALLOUT0, CalloutInfo>(
        e => { FWPM_CALLOUT_ENUM_HANDLE h; WfpException.Check(PInvoke.FwpmCalloutCreateEnumHandle0(e, null, &h), "FwpmCalloutCreateEnumHandle0"); return h; },
        PInvoke.FwpmCalloutEnum0,
        PInvoke.FwpmCalloutDestroyEnumHandle0,
        ObjectMapper.ToCallout,
        "FwpmCalloutEnum0");

    public List<ProviderContextInfo> GetProviderContexts() => Enumerate<FWPM_PROVIDER_CONTEXT_ENUM_HANDLE, FWPM_PROVIDER_CONTEXT3, ProviderContextInfo>(
        e => { FWPM_PROVIDER_CONTEXT_ENUM_HANDLE h; WfpException.Check(PInvoke.FwpmProviderContextCreateEnumHandle0(e, null, &h), "FwpmProviderContextCreateEnumHandle0"); return h; },
        PInvoke.FwpmProviderContextEnum3,
        PInvoke.FwpmProviderContextDestroyEnumHandle0,
        ObjectMapper.ToProviderContext,
        "FwpmProviderContextEnum3");

    /// <summary>Returns network events (drops/allows...) logged since <paramref name="since"/>, newest last.</summary>
    public List<NetEventInfo> GetNetEvents(DateTimeOffset since, int max = 5000)
    {
        var now = DateTimeOffset.UtcNow;
        return Enumerate<FWPM_NET_EVENT_ENUM_HANDLE, FWPM_NET_EVENT5, NetEventInfo>(
            e =>
            {
                FWPM_NET_EVENT_ENUM_TEMPLATE0 template = default;
                template.startTime = ToFileTime(since);
                template.endTime = ToFileTime(now);
                FWPM_NET_EVENT_ENUM_HANDLE h;
                WfpException.Check(PInvoke.FwpmNetEventCreateEnumHandle0(e, &template, &h), "FwpmNetEventCreateEnumHandle0");
                return h;
            },
            PInvoke.FwpmNetEventEnum5,
            PInvoke.FwpmNetEventDestroyEnumHandle0,
            NetEventMapper.ToNetEvent,
            "FwpmNetEventEnum5",
            max);
    }

    private static System.Runtime.InteropServices.ComTypes.FILETIME ToFileTime(DateTimeOffset value)
    {
        var ft = value.ToFileTime();
        return new System.Runtime.InteropServices.ComTypes.FILETIME
        {
            dwLowDateTime = unchecked((int)(ft & 0xFFFFFFFF)),
            dwHighDateTime = unchecked((int)(ft >> 32)),
        };
    }

    // ---------------------------------------------------------------- single filter operations

    /// <summary>Gets a filter by key or null when it does not exist.</summary>
    public FilterInfo? GetFilter(Guid key)
    {
        lock (_gate)
        {
            FWPM_FILTER0* filter = null;
            var code = PInvoke.FwpmFilterGetByKey0(Handle, &key, &filter);
            if (code is WfpException.FWP_E_FILTER_NOT_FOUND or WfpException.FWP_E_NOT_FOUND)
            {
                return null;
            }

            WfpException.Check(code, "FwpmFilterGetByKey0");
            try
            {
                return ObjectMapper.ToFilter(filter);
            }
            finally
            {
                PInvoke.FwpmFreeMemory0((void**)&filter);
            }
        }
    }

    /// <summary>Owner and SDDL of a filter's security descriptor.</summary>
    public ObjectSecurityInfo GetFilterSecurity(Guid key)
    {
        lock (_gate)
        {
            PSID owner, group;
            ACL* dacl, sacl;
            PSECURITY_DESCRIPTOR sd;
            const uint info = (uint)(OBJECT_SECURITY_INFORMATION.OWNER_SECURITY_INFORMATION
                | OBJECT_SECURITY_INFORMATION.GROUP_SECURITY_INFORMATION
                | OBJECT_SECURITY_INFORMATION.DACL_SECURITY_INFORMATION);
            WfpException.Check(
                PInvoke.FwpmFilterGetSecurityInfoByKey0(Handle, &key, info, &owner, &group, &dacl, &sacl, &sd),
                "FwpmFilterGetSecurityInfoByKey0");
            try
            {
                var length = PInvoke.GetSecurityDescriptorLength(sd);
                var bytes = new ReadOnlySpan<byte>(sd.Value, (int)length).ToArray();
                var raw = new RawSecurityDescriptor(bytes, 0);
                var ownerSid = raw.Owner;
                return new ObjectSecurityInfo(ownerSid?.Value, TryTranslate(ownerSid), raw.GetSddlForm(AccessControlSections.All));
            }
            finally
            {
                var p = sd.Value;
                PInvoke.FwpmFreeMemory0(&p);
            }
        }
    }

    internal static string? TryTranslate(SecurityIdentifier? sid)
    {
        if (sid is null)
        {
            return null;
        }

        try
        {
            return sid.Translate(typeof(NTAccount)).Value;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Adds a filter inside a transaction and returns its new runtime ID.</summary>
    /// <param name="securityDescriptorSddl">Optional SDDL applied to the new object.</param>
    public ulong AddFilter(FilterInfo filter, string? securityDescriptorSddl = null)
    {
        lock (_gate)
        {
            using var arena = new NativeArena();
            var native = ObjectMapper.ToNativeFilter(filter, arena);
            byte* sd = null;
            if (!string.IsNullOrEmpty(securityDescriptorSddl))
            {
                sd = arena.Bytes(ValueMarshaller.SecurityDescriptorBytes(securityDescriptorSddl));
            }

            var id = arena.Alloc<ulong>();
            InTransaction(() => WfpException.Check(PInvoke.FwpmFilterAdd0(Handle, native, new PSECURITY_DESCRIPTOR(sd), id), "FwpmFilterAdd0"));
            return *id;
        }
    }

    /// <summary>Deletes a filter by key inside a transaction.</summary>
    public void DeleteFilter(Guid key)
    {
        lock (_gate)
        {
            var keyPtr = &key;
            InTransaction(() => WfpException.Check(PInvoke.FwpmFilterDeleteByKey0(Handle, keyPtr), "FwpmFilterDeleteByKey0"));
        }
    }

    /// <summary>Runs <paramref name="body"/> in an explicit read/write transaction (abort on failure).</summary>
    private void InTransaction(Action body)
    {
        var engine = Handle;
        WfpException.Check(PInvoke.FwpmTransactionBegin0(engine, 0), "FwpmTransactionBegin0");
        var committed = false;
        try
        {
            body();
            WfpException.Check(PInvoke.FwpmTransactionCommit0(engine), "FwpmTransactionCommit0");
            committed = true;
        }
        finally
        {
            if (!committed)
            {
                _ = PInvoke.FwpmTransactionAbort0(engine);
            }
        }
    }

    // ---------------------------------------------------------------- engine options

    public EngineOptionsInfo GetEngineOptions()
    {
        lock (_gate)
        {
            return new EngineOptionsInfo
            {
                CollectNetEvents = TryGetOption(FWPM_ENGINE_OPTION.FWPM_ENGINE_COLLECT_NET_EVENTS),
                NetEventMatchAnyKeywords = TryGetOption(FWPM_ENGINE_OPTION.FWPM_ENGINE_NET_EVENT_MATCH_ANY_KEYWORDS),
                MonitorIpsecConnections = TryGetOption(FWPM_ENGINE_OPTION.FWPM_ENGINE_MONITOR_IPSEC_CONNECTIONS),
                PacketQueuing = TryGetOption(FWPM_ENGINE_OPTION.FWPM_ENGINE_PACKET_QUEUING),
                TxnWatchdogTimeoutInMSec = TryGetOption(FWPM_ENGINE_OPTION.FWPM_ENGINE_TXN_WATCHDOG_TIMEOUT_IN_MSEC),
            };
        }
    }

    private uint? TryGetOption(FWPM_ENGINE_OPTION option)
    {
        FWP_VALUE0* value = null;
        if (PInvoke.FwpmEngineGetOption0(Handle, option, &value) != 0 || value == null)
        {
            return null;
        }

        try
        {
            return value->type == FWP_DATA_TYPE.FWP_UINT32 ? value->uint32 : null;
        }
        finally
        {
            PInvoke.FwpmFreeMemory0((void**)&value);
        }
    }

    /// <summary>Sets an engine option. Must not be called inside a transaction (enforced by the session lock).</summary>
    public void SetEngineOption(WfpEngineOption option, uint value)
    {
        lock (_gate)
        {
            FWP_VALUE0 v = default;
            v.type = FWP_DATA_TYPE.FWP_UINT32;
            v.uint32 = value;
            WfpException.Check(PInvoke.FwpmEngineSetOption0(Handle, (FWPM_ENGINE_OPTION)option, &v), "FwpmEngineSetOption0");
        }
    }

    // ---------------------------------------------------------------- change notifications

    /// <summary>Subscribes to filter add/delete notifications. Callbacks arrive on a thread-pool thread.</summary>
    public IDisposable SubscribeFilterChanges(Action<FilterChangeNotification> callback)
    {
        lock (_gate)
        {
            var gch = GCHandle.Alloc(callback);
            FWPM_FILTER_SUBSCRIPTION0 subscription = default;
            subscription.flags = (uint)(FWPM_SUBSCRIPTION_FLAGS.FWPM_SUBSCRIPTION_FLAG_NOTIFY_ON_ADD | FWPM_SUBSCRIPTION_FLAGS.FWPM_SUBSCRIPTION_FLAG_NOTIFY_ON_DELETE);
            HANDLE change;
            var code = PInvoke.FwpmFilterSubscribeChanges0(Handle, &subscription, &OnFilterChange, (void*)GCHandle.ToIntPtr(gch), &change);
            if (code != 0)
            {
                gch.Free();
                WfpException.Check(code, "FwpmFilterSubscribeChanges0");
            }

            return new Subscription(this, change, gch);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnFilterChange(void* context, FWPM_FILTER_CHANGE0* change)
    {
        try
        {
            if (GCHandle.FromIntPtr((nint)context).Target is Action<FilterChangeNotification> cb)
            {
                cb(new FilterChangeNotification(change->changeType == FWPM_CHANGE_TYPE.FWPM_CHANGE_ADD, change->filterKey, change->filterId));
            }
        }
        catch (Exception)
        {
            // Never let an exception cross the native boundary.
        }
    }

    private sealed class Subscription(WfpEngine owner, HANDLE change, GCHandle gch) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            if (!owner._handle.IsClosed)
            {
                _ = PInvoke.FwpmFilterUnsubscribeChanges0(owner.Handle, change);
            }

            gch.Free();
        }
    }

    private sealed class EngineSafeHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public EngineSafeHandle(nint handle)
            : base(ownsHandle: true) => SetHandle(handle);

        protected override bool ReleaseHandle() => PInvoke.FwpmEngineClose0(new FWPM_ENGINE_HANDLE(handle)) == 0;
    }
}

/// <summary>Mirror of FWPM_ENGINE_OPTION.</summary>
public enum WfpEngineOption
{
    CollectNetEvents = 0,
    NetEventMatchAnyKeywords = 1,
    NameCache = 2,
    MonitorIpsecConnections = 3,
    PacketQueuing = 4,
    TxnWatchdogTimeoutInMSec = 5,
}

internal static unsafe class NetEventMapper
{
    private const uint DirectionIn = 0x3900;
    private const uint DirectionOut = 0x3901;

    public static NetEventInfo ToNetEvent(FWPM_NET_EVENT5* e)
    {
        var h = e->header;
        var flags = h.flags;
        var isV6 = h.ipVersion == FWP_IP_VERSION.FWP_IP_VERSION_V6;
        long ft = ((long)(uint)h.timeStamp.dwHighDateTime << 32) | (uint)h.timeStamp.dwLowDateTime;

        string? Addr(bool local)
        {
            if (isV6)
            {
                var arr = local ? h.Anonymous1.localAddrV6 : h.Anonymous2.remoteAddrV6;
                return new System.Net.IPAddress(new ReadOnlySpan<byte>(&arr, 16)).ToString();
            }

            return ValueMarshaller.FormatIPv4(local ? h.Anonymous1.localAddrV4 : h.Anonymous2.remoteAddrV4);
        }

        string? appId = null;
        if ((flags & PInvoke.FWPM_NET_EVENT_FLAG_APP_ID_SET) != 0 && h.appId.size > 0)
        {
            appId = Encoding.Unicode.GetString(h.appId.data, (int)h.appId.size).TrimEnd('\0');
        }

        ulong? filterId = null;
        ushort? layerId = null;
        string? direction = null;
        bool? loopback = null;
        switch (e->type)
        {
            case FWPM_NET_EVENT_TYPE.FWPM_NET_EVENT_TYPE_CLASSIFY_DROP when e->Anonymous.classifyDrop != null:
                var d = e->Anonymous.classifyDrop;
                filterId = d->filterId;
                layerId = d->layerId;
                direction = Dir(d->msFwpDirection);
                loopback = d->isLoopback;
                break;
            case FWPM_NET_EVENT_TYPE.FWPM_NET_EVENT_TYPE_CLASSIFY_ALLOW when e->Anonymous.classifyAllow != null:
                var a = e->Anonymous.classifyAllow;
                filterId = a->filterId;
                layerId = a->layerId;
                direction = Dir(a->msFwpDirection);
                loopback = a->isLoopback;
                break;
            case FWPM_NET_EVENT_TYPE.FWPM_NET_EVENT_TYPE_CAPABILITY_DROP when e->Anonymous.capabilityDrop != null:
                filterId = e->Anonymous.capabilityDrop->filterId;
                break;
            case FWPM_NET_EVENT_TYPE.FWPM_NET_EVENT_TYPE_CAPABILITY_ALLOW when e->Anonymous.capabilityAllow != null:
                filterId = e->Anonymous.capabilityAllow->filterId;
                break;
            case FWPM_NET_EVENT_TYPE.FWPM_NET_EVENT_TYPE_CLASSIFY_DROP_MAC when e->Anonymous.classifyDropMac != null:
                filterId = e->Anonymous.classifyDropMac->filterId;
                layerId = e->Anonymous.classifyDropMac->layerId;
                direction = Dir(e->Anonymous.classifyDropMac->msFwpDirection);
                break;
        }

        return new NetEventInfo
        {
            Time = DateTimeOffset.FromFileTime(ft),
            Type = e->type.ToString().Replace("FWPM_NET_EVENT_TYPE_", string.Empty, StringComparison.Ordinal),
            IpProtocol = (flags & PInvoke.FWPM_NET_EVENT_FLAG_IP_PROTOCOL_SET) != 0 ? h.ipProtocol : null,
            LocalAddress = (flags & PInvoke.FWPM_NET_EVENT_FLAG_LOCAL_ADDR_SET) != 0 ? Addr(true) : null,
            RemoteAddress = (flags & PInvoke.FWPM_NET_EVENT_FLAG_REMOTE_ADDR_SET) != 0 ? Addr(false) : null,
            LocalPort = (flags & PInvoke.FWPM_NET_EVENT_FLAG_LOCAL_PORT_SET) != 0 ? h.localPort : null,
            RemotePort = (flags & PInvoke.FWPM_NET_EVENT_FLAG_REMOTE_PORT_SET) != 0 ? h.remotePort : null,
            AppId = appId,
            UserSid = (flags & PInvoke.FWPM_NET_EVENT_FLAG_USER_ID_SET) != 0 ? ValueMarshaller.SidToString(h.userId) : null,
            FilterId = filterId,
            LayerId = layerId,
            Direction = direction,
            IsLoopback = loopback,
        };

        static string? Dir(uint value) => value switch
        {
            DirectionIn => "In",
            DirectionOut => "Out",
            _ => null,
        };
    }
}
