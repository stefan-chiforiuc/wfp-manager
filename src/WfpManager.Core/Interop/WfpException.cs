using System.ComponentModel;
using System.Reflection;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace WfpManager.Core.Interop;

/// <summary>Error returned by a WFP management function (FWP_E_*, RPC_* or Win32 error).</summary>
public sealed class WfpException : Exception
{
    public WfpException(string operation, uint errorCode)
        : base($"{operation} failed: {Describe(errorCode)}")
    {
        Operation = operation;
        ErrorCode = errorCode;
        HResult = unchecked((int)errorCode);
    }

    public string Operation { get; }
    public uint ErrorCode { get; }

    /// <summary>Symbolic name such as FWP_E_ALREADY_EXISTS, when known.</summary>
    public string? ErrorName => KnownErrors.TryGetValue(ErrorCode, out var n) ? n : null;

    public const uint FWP_E_FILTER_NOT_FOUND = 0x80320003;
    public const uint FWP_E_NOT_FOUND = 0x80320008;
    public const uint FWP_E_ALREADY_EXISTS = 0x80320009;
    public const uint FWP_E_WRONG_SESSION = 0x8032000C;
    public const uint FWP_E_NET_EVENTS_DISABLED = 0x80320013;
    public const uint FWP_E_LIFETIME_MISMATCH = 0x80320016;
    public const uint FWP_E_STILL_ON = 0x80320039;
    public const uint ERROR_ACCESS_DENIED = 5;

    private static readonly Lazy<Dictionary<uint, string>> s_known = new(BuildKnownErrors);

    private static Dictionary<uint, string> KnownErrors => s_known.Value;

    public static string Describe(uint code)
    {
        string message;
        try
        {
            message = new Win32Exception(unchecked((int)code)).Message;
        }
        catch
        {
            message = string.Empty;
        }

        var name = KnownErrors.TryGetValue(code, out var n) ? n : null;
        if (string.IsNullOrWhiteSpace(message) || message.StartsWith("Unknown error", StringComparison.OrdinalIgnoreCase))
        {
            return name is null ? $"0x{code:X8}" : $"{name} (0x{code:X8})";
        }

        return name is null ? $"{message} (0x{code:X8})" : $"{message} [{name}, 0x{code:X8}]";
    }

    internal static void Check(uint code, string operation)
    {
        if (code != 0)
        {
            throw new WfpException(operation, code);
        }
    }

    /// <summary>Builds the FWP_E_* name table from the CsWin32-generated constants (Windows SDK metadata).</summary>
    private static Dictionary<uint, string> BuildKnownErrors()
    {
        var map = new Dictionary<uint, string>();
        // CsWin32 emits FWP_E_* as static members of HRESULT (older versions put them on PInvoke).
        var fields = typeof(HRESULT).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .Concat(typeof(PInvoke).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public));
        foreach (var field in fields)
        {
            if (!field.Name.StartsWith("FWP_E_", StringComparison.Ordinal) || field.FieldType != typeof(HRESULT))
            {
                continue;
            }

            var value = (HRESULT)field.GetValue(null)!;
            map.TryAdd(unchecked((uint)value.Value), field.Name);
        }

        map.TryAdd(ERROR_ACCESS_DENIED, "ERROR_ACCESS_DENIED");
        return map;
    }
}
