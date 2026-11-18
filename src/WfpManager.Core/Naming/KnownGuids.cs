using System.Collections.Frozen;
using System.Reflection;
using Windows.Win32;

namespace WfpManager.Core.Naming;

/// <summary>
/// Names of well-known WFP GUIDs (FWPM_LAYER_*, FWPM_CONDITION_*, FWPM_SUBLAYER_*, FWPM_PROVIDER_*, FWPM_CALLOUT_*),
/// taken from the CsWin32-generated constants, which come from the Windows SDK metadata.
/// </summary>
public static class KnownGuids
{
    private static readonly string[] Prefixes = ["FWPM_LAYER_", "FWPM_CONDITION_", "FWPM_SUBLAYER_", "FWPM_PROVIDER_", "FWPM_CALLOUT_"];

    private static readonly Lazy<FrozenDictionary<Guid, string>> s_names = new(Build);

    public static IReadOnlyDictionary<Guid, string> All => s_names.Value;

    /// <summary>Returns the SDK constant name (for example FWPM_CONDITION_IP_REMOTE_PORT) or null.</summary>
    public static string? TryGetConstantName(Guid key) => s_names.Value.TryGetValue(key, out var name) ? name : null;

    /// <summary>Returns a short friendly name (prefix removed), or null when unknown.</summary>
    public static string? TryGetShortName(Guid key)
    {
        var name = TryGetConstantName(key);
        if (name is null)
        {
            return null;
        }

        foreach (var prefix in Prefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return name[prefix.Length..];
            }
        }

        return name;
    }

    private static FrozenDictionary<Guid, string> Build()
    {
        var map = new Dictionary<Guid, string>();
        foreach (var field in typeof(PInvoke).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
        {
            if (field.FieldType != typeof(Guid) || !Prefixes.Any(p => field.Name.StartsWith(p, StringComparison.Ordinal)))
            {
                continue;
            }

            var value = (Guid)field.GetValue(null)!;
            // Prefer the shortest name when the SDK defines aliases.
            if (!map.TryGetValue(value, out var existing) || field.Name.Length < existing.Length)
            {
                map[value] = field.Name;
            }
        }

        return map.ToFrozenDictionary();
    }
}
