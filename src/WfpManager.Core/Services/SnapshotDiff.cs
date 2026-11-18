using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using WfpManager.Core.Model;
using WfpManager.Core.Storage;

namespace WfpManager.Core.Services;

/// <summary>
/// Compares two snapshots by object GUID key and reports Added / Removed / Modified objects
/// with field-level changes. Lists (e.g. filter conditions) are compared as multisets.
/// </summary>
public static class SnapshotDiff
{
    /// <summary>Fields that change whenever an object is re-added and are not meaningful policy changes.</summary>
    private static readonly HashSet<string> RuntimeFields = ["filterId", "calloutId", "providerContextId", "effectiveWeight"];

    public static SnapshotDiffResult Compare(WfpSnapshot left, WfpSnapshot right, bool ignoreRuntimeIds = true)
    {
        var entries = new List<DiffEntry>();
        var ignore = ignoreRuntimeIds ? RuntimeFields : [];
        var ctx = WfpJsonContext.Default;

        Collect("Filter", left.Filters, right.Filters, f => f.FilterKey, f => f.Name, ctx.FilterInfo, ignore, entries);
        Collect("SubLayer", left.SubLayers, right.SubLayers, s => s.SubLayerKey, s => s.Name, ctx.SubLayerInfo, ignore, entries);
        Collect("Provider", left.Providers, right.Providers, p => p.ProviderKey, p => p.Name, ctx.ProviderInfo, ignore, entries);
        Collect("Callout", left.Callouts, right.Callouts, c => c.CalloutKey, c => c.Name, ctx.CalloutInfo, ignore, entries);
        Collect("ProviderContext", left.ProviderContexts, right.ProviderContexts, c => c.ProviderContextKey, c => c.Name, ctx.ProviderContextInfo, ignore, entries);
        Collect("Layer", left.Layers, right.Layers, l => l.LayerKey, l => l.Name, ctx.LayerInfo, ignore, entries);
        Collect("EngineOptions", [left.EngineOptions], [right.EngineOptions], _ => Guid.Empty, _ => "Engine options", ctx.EngineOptionsInfo, ignore, entries);

        return new SnapshotDiffResult
        {
            LeftLabel = left.Label,
            RightLabel = right.Label,
            LeftTakenAt = left.TakenAt,
            RightTakenAt = right.TakenAt,
            Entries = entries,
        };
    }

    private static void Collect<T>(
        string type,
        IEnumerable<T> left,
        IEnumerable<T> right,
        Func<T, Guid> key,
        Func<T, string> name,
        JsonTypeInfo<T> typeInfo,
        HashSet<string> ignore,
        List<DiffEntry> output)
    {
        var l = left.DistinctBy(key).ToDictionary(key);
        var r = right.DistinctBy(key).ToDictionary(key);

        foreach (var (k, item) in r)
        {
            if (!l.ContainsKey(k))
            {
                output.Add(new DiffEntry { Kind = DiffKind.Added, ObjectType = type, Key = k, Name = name(item) });
            }
        }

        foreach (var (k, item) in l)
        {
            if (!r.TryGetValue(k, out var other))
            {
                output.Add(new DiffEntry { Kind = DiffKind.Removed, ObjectType = type, Key = k, Name = name(item) });
                continue;
            }

            var changes = new List<FieldChange>();
            CompareNodes(string.Empty, JsonSerializer.SerializeToNode(item, typeInfo), JsonSerializer.SerializeToNode(other, typeInfo), ignore, changes);
            if (changes.Count > 0)
            {
                output.Add(new DiffEntry { Kind = DiffKind.Modified, ObjectType = type, Key = k, Name = name(other), Changes = changes });
            }
        }
    }

    internal static void CompareNodes(string path, JsonNode? a, JsonNode? b, HashSet<string> ignore, List<FieldChange> changes)
    {
        if (JsonNode.DeepEquals(a, b))
        {
            return;
        }

        switch (a, b)
        {
            case (JsonObject oa, JsonObject ob):
                foreach (var name in oa.Select(p => p.Key).Union(ob.Select(p => p.Key)))
                {
                    if (ignore.Contains(name))
                    {
                        continue;
                    }

                    CompareNodes(Join(path, name), oa[name], ob[name], ignore, changes);
                }

                break;

            case (JsonArray xa, JsonArray xb):
                var remaining = xb.Select(n => n?.ToJsonString() ?? "null").ToList();
                foreach (var item in xa)
                {
                    var text = item?.ToJsonString() ?? "null";
                    if (!remaining.Remove(text))
                    {
                        changes.Add(new FieldChange(path + "[-]", text, null));
                    }
                }

                var leftover = xa.Select(n => n?.ToJsonString() ?? "null").ToList();
                foreach (var item in xb)
                {
                    var text = item?.ToJsonString() ?? "null";
                    if (!leftover.Remove(text))
                    {
                        changes.Add(new FieldChange(path + "[+]", null, text));
                    }
                }

                break;

            default:
                changes.Add(new FieldChange(path, Text(a), Text(b)));
                break;
        }
    }

    private static string Join(string path, string name) => path.Length == 0 ? name : $"{path}.{name}";

    private static string? Text(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => node.ToJsonString(),
    };
}
