using Windows.Win32;
using Windows.Win32.System.Services;

namespace WfpManager.Core.Services;

/// <summary>Maps process ids to the Windows services they host (e.g. svchost.exe PID 1234 = mpssvc).</summary>
internal static unsafe class ServiceLookup
{
    public static Dictionary<int, List<string>> GetServicesByProcessId()
    {
        var result = new Dictionary<int, List<string>>();
        var scm = PInvoke.OpenSCManager(default, default, PInvoke.SC_MANAGER_ENUMERATE_SERVICE);
        if (scm.IsNull)
        {
            return result;
        }

        try
        {
            uint needed = 0, count = 0, resume = 0;
            PInvoke.EnumServicesStatusEx(scm, SC_ENUM_TYPE.SC_ENUM_PROCESS_INFO, ENUM_SERVICE_TYPE.SERVICE_WIN32,
                ENUM_SERVICE_STATE.SERVICE_ACTIVE, null, 0, &needed, &count, &resume, default);
            if (needed == 0)
            {
                return result;
            }

            var buffer = new byte[needed + 8192];
            fixed (byte* p = buffer)
            {
                resume = 0;
                if (!PInvoke.EnumServicesStatusEx(scm, SC_ENUM_TYPE.SC_ENUM_PROCESS_INFO, ENUM_SERVICE_TYPE.SERVICE_WIN32,
                        ENUM_SERVICE_STATE.SERVICE_ACTIVE, p, (uint)buffer.Length, &needed, &count, &resume, default))
                {
                    return result;
                }

                var items = (ENUM_SERVICE_STATUS_PROCESSW*)p;
                for (var i = 0; i < count; i++)
                {
                    var pid = (int)items[i].ServiceStatusProcess.dwProcessId;
                    if (pid == 0)
                    {
                        continue;
                    }

                    if (!result.TryGetValue(pid, out var list))
                    {
                        result[pid] = list = [];
                    }

                    list.Add(items[i].lpServiceName.ToString());
                }
            }
        }
        finally
        {
            PInvoke.CloseServiceHandle(scm);
        }

        return result;
    }
}
