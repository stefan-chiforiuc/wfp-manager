using System.Globalization;
using System.Net;
using System.Text;
using WfpManager.Core.Interop;
using WfpManager.Core.Model;

namespace WfpManager.Core.Naming;

/// <summary>Human readable formatting of WFP enums, flags and condition values.</summary>
public static class WfpFormat
{
    public static string Action(uint actionType) => actionType switch
    {
        0x1001 => "Block",
        0x1002 => "Permit",
        0x5003 => "Callout (terminating)",
        0x6004 => "Callout (inspection)",
        0x4005 => "Callout (unknown)",
        0x2006 => "Continue",
        0x0007 => "None",
        0x0008 => "None (no match)",
        _ => $"0x{actionType:X}",
    };

    public static bool IsCallout(uint actionType) => ObjectMapper.IsCalloutAction(actionType);

    public static string Match(uint matchType) => matchType switch
    {
        0 => "==",
        1 => ">",
        2 => "<",
        3 => ">=",
        4 => "<=",
        5 => "in range",
        6 => "all flags set",
        7 => "any flag set",
        8 => "no flag set",
        9 => "== (case-insensitive)",
        10 => "!=",
        11 => "prefix",
        12 => "not prefix",
        _ => matchType.ToString(CultureInfo.InvariantCulture),
    };

    private static readonly (uint Bit, string Name)[] FilterFlagNames =
    [
        (0x01, "Persistent"),
        (0x02, "BootTime"),
        (0x04, "HasProviderContext"),
        (0x08, "ClearActionRight"),
        (0x10, "PermitIfCalloutUnregistered"),
        (0x20, "Disabled"),
        (0x40, "Indexed"),
        (0x80, "HasSecurityRealmProviderContext"),
        (0x100, "SystemOsOnly"),
        (0x200, "GameOsOnly"),
        (0x400, "SilentMode"),
        (0x800, "IPsecNoAcquireInitiate"),
    ];

    public static string FilterFlags(uint flags)
    {
        if (flags == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        var known = 0u;
        foreach (var (bit, name) in FilterFlagNames)
        {
            known |= bit;
            if ((flags & bit) != 0)
            {
                parts.Add(name);
            }
        }

        if ((flags & ~known) != 0)
        {
            parts.Add($"0x{flags & ~known:X}");
        }

        return string.Join(", ", parts);
    }

    public static string Protocol(uint value) => value switch
    {
        1 => "ICMP",
        2 => "IGMP",
        6 => "TCP",
        17 => "UDP",
        41 => "IPv6",
        47 => "GRE",
        50 => "ESP",
        51 => "AH",
        58 => "ICMPv6",
        _ => value.ToString(CultureInfo.InvariantCulture),
    };

    public static string FieldName(Guid fieldKey) => KnownGuids.TryGetShortName(fieldKey) ?? fieldKey.ToString("B");

    /// <summary>Formats a condition value with knowledge of the field it applies to (addresses, app ids, protocols...).</summary>
    public static string ConditionValue(ConditionInfo condition) => Value(condition.Value, KnownGuids.TryGetConstantName(condition.FieldKey));

    public static string Value(WfpValue value, string? fieldConstantName = null)
    {
        var field = fieldConstantName ?? string.Empty;
        var isAddress = field.Contains("_ADDRESS", StringComparison.Ordinal)
            && !field.Contains("_TYPE", StringComparison.Ordinal)
            && !field.Contains("MAC", StringComparison.Ordinal);

        switch (value.Type)
        {
            case WfpDataType.Range:
                return $"{Value(value.Low ?? WfpValue.Empty, fieldConstantName)} - {Value(value.High ?? WfpValue.Empty, fieldConstantName)}";
            case WfpDataType.UInt32 when isAddress && uint.TryParse(value.Data, CultureInfo.InvariantCulture, out var v4):
                return ValueMarshaller.FormatIPv4(v4);
            case WfpDataType.ByteArray16 when isAddress && value.Data is { Length: 32 }:
                return new IPAddress(Convert.FromHexString(value.Data)).ToString();
            case WfpDataType.UInt8 when field.EndsWith("IP_PROTOCOL", StringComparison.Ordinal) && uint.TryParse(value.Data, CultureInfo.InvariantCulture, out var proto):
                return Protocol(proto);
            case WfpDataType.ByteBlob:
                return BlobText(value.Data);
            case WfpDataType.Sid:
                return SidText(value.Data);
            case WfpDataType.ByteArray6 when value.Data is { Length: 12 }:
                return string.Join('-', Enumerable.Range(0, 6).Select(i => value.Data.Substring(i * 2, 2)));
            case WfpDataType.Empty:
                return "(empty)";
            default:
                return value.Data ?? string.Empty;
        }
    }

    /// <summary>Decodes blobs that contain UTF-16 text (app ids are NT device paths); otherwise shows a short hex preview.</summary>
    public static string BlobText(string? base64)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return string.Empty;
        }

        var bytes = Convert.FromBase64String(base64);
        if (bytes.Length >= 2 && bytes.Length % 2 == 0)
        {
            var text = Encoding.Unicode.GetString(bytes).TrimEnd('\0');
            if (text.Length > 0 && text.All(c => !char.IsControl(c)))
            {
                return text;
            }
        }

        var hex = Convert.ToHexString(bytes);
        return hex.Length > 64 ? $"{hex[..64]}... ({bytes.Length} bytes)" : hex;
    }

    public static string SidText(string? sid)
    {
        if (string.IsNullOrEmpty(sid))
        {
            return string.Empty;
        }

        try
        {
            var account = WfpEngine.TryTranslate(new System.Security.Principal.SecurityIdentifier(sid));
            return account is null ? sid : $"{account} ({sid})";
        }
        catch (Exception)
        {
            return sid;
        }
    }

    public static string Weight(WfpValue? weight)
    {
        if (weight is null || weight.Type == WfpDataType.Empty)
        {
            return "auto";
        }

        if (weight.Type == WfpDataType.UInt64 && ulong.TryParse(weight.Data, CultureInfo.InvariantCulture, out var w))
        {
            return $"0x{w:X16}";
        }

        return weight.Data ?? string.Empty;
    }
}
