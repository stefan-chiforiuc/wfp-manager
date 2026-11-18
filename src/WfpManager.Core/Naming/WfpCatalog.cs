using WfpManager.Core.Model;

namespace WfpManager.Core.Naming;

/// <summary>Resolves GUIDs and runtime ids of WFP objects to display names, using live data plus SDK constants.</summary>
public sealed class WfpCatalog
{
    private readonly Dictionary<Guid, LayerInfo> _layers;
    private readonly Dictionary<ushort, LayerInfo> _layersById;
    private readonly Dictionary<Guid, SubLayerInfo> _subLayers;
    private readonly Dictionary<Guid, ProviderInfo> _providers;
    private readonly Dictionary<Guid, CalloutInfo> _callouts;
    private readonly Dictionary<Guid, ProviderContextInfo> _contexts;
    private readonly Dictionary<ulong, FilterInfo> _filtersById;

    public WfpCatalog(WfpSnapshot snapshot)
    {
        Snapshot = snapshot;
        _layers = snapshot.Layers.DistinctBy(l => l.LayerKey).ToDictionary(l => l.LayerKey);
        _layersById = snapshot.Layers.DistinctBy(l => l.LayerId).ToDictionary(l => l.LayerId);
        _subLayers = snapshot.SubLayers.DistinctBy(s => s.SubLayerKey).ToDictionary(s => s.SubLayerKey);
        _providers = snapshot.Providers.DistinctBy(p => p.ProviderKey).ToDictionary(p => p.ProviderKey);
        _callouts = snapshot.Callouts.DistinctBy(c => c.CalloutKey).ToDictionary(c => c.CalloutKey);
        _contexts = snapshot.ProviderContexts.DistinctBy(c => c.ProviderContextKey).ToDictionary(c => c.ProviderContextKey);
        _filtersById = snapshot.Filters.DistinctBy(f => f.FilterId).ToDictionary(f => f.FilterId);
    }

    public static WfpCatalog Empty { get; } = new(new WfpSnapshot());

    public WfpSnapshot Snapshot { get; }

    public string LayerName(Guid key) => Pick(_layers.TryGetValue(key, out var l) ? l.Name : null, key);

    public string LayerName(ushort id) => _layersById.TryGetValue(id, out var l) ? LayerName(l.LayerKey) : $"Layer #{id}";

    public LayerInfo? Layer(Guid key) => _layers.GetValueOrDefault(key);

    public string SubLayerName(Guid key) => Pick(_subLayers.TryGetValue(key, out var s) ? s.Name : null, key);

    public string ProviderName(Guid? key) => key is { } k ? Pick(_providers.TryGetValue(k, out var p) ? p.Name : null, k) : string.Empty;

    public ProviderInfo? Provider(Guid? key) => key is { } k ? _providers.GetValueOrDefault(k) : null;

    public string CalloutName(Guid key) => Pick(_callouts.TryGetValue(key, out var c) ? c.Name : null, key);

    public bool HasCallout(Guid key) => _callouts.ContainsKey(key);

    public bool HasProviderContext(Guid key) => _contexts.ContainsKey(key);

    public string ProviderContextName(Guid? key) => key is { } k ? Pick(_contexts.TryGetValue(k, out var c) ? c.Name : null, k) : string.Empty;

    public FilterInfo? FilterById(ulong id) => _filtersById.GetValueOrDefault(id);

    private static string Pick(string? liveName, Guid key)
        => !string.IsNullOrWhiteSpace(liveName) ? liveName : KnownGuids.TryGetShortName(key) ?? key.ToString("B");
}
