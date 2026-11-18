using System.Globalization;
using WfpManager.Core.Model;
using WfpManager.Core.Naming;

namespace WfpManager.App.ViewModels;

/// <summary>Asks the shell to show the Filters page with a search query (e.g. "id:1234" or "key:{guid}").</summary>
public sealed record NavigateToFilterMessage(string Query);

/// <summary>Pre-formatted filter row (formatting 6000+ filters once keeps the grid fast).</summary>
public sealed class FilterRow
{
    public FilterRow(FilterInfo filter, WfpCatalog catalog)
    {
        Filter = filter;
        Id = filter.FilterId;
        Name = filter.Name;
        Action = WfpFormat.Action(filter.ActionType);
        Layer = catalog.LayerName(filter.LayerKey);
        SubLayer = catalog.SubLayerName(filter.SubLayerKey);
        Provider = catalog.ProviderName(filter.ProviderKey);
        Weight = WfpFormat.Weight(filter.EffectiveWeight ?? filter.Weight);
        Flags = WfpFormat.FilterFlags(filter.Flags);
        Callout = WfpFormat.IsCallout(filter.ActionType) ? catalog.CalloutName(filter.ActionKey) : string.Empty;
        var appCondition = filter.Conditions.FirstOrDefault(c => KnownGuids.TryGetConstantName(c.FieldKey) == "FWPM_CONDITION_ALE_APP_ID");
        Application = appCondition is null ? string.Empty : WfpFormat.ConditionValue(appCondition);
        ConditionCount = filter.Conditions.Count;
        Key = filter.FilterKey;
        IsPersistent = (filter.Flags & 0x1) != 0;
        IsBootTime = (filter.Flags & 0x2) != 0;
        SearchText = string.Join('\n', Name, filter.Description, Action, Layer, SubLayer, Provider, Callout, Application,
            Id.ToString(CultureInfo.InvariantCulture), Key.ToString("D")).ToLowerInvariant();
    }

    public FilterInfo Filter { get; }
    public ulong Id { get; }
    public string Name { get; }
    public string Action { get; }
    public string Layer { get; }
    public string SubLayer { get; }
    public string Provider { get; }
    public string Weight { get; }
    public string Flags { get; }
    public string Callout { get; }
    public string Application { get; }
    public int ConditionCount { get; }
    public Guid Key { get; }
    public bool IsPersistent { get; }
    public bool IsBootTime { get; }
    internal string SearchText { get; }
}

public sealed record ConditionRow(string Field, string Match, string Value, string Type, Guid FieldKey);

public sealed record PropertyRow(string Name, string Value);

public sealed record DisabledRow(
    DisabledFilterRecord Record,
    DateTime DisabledAt,
    string Name,
    string Action,
    string Layer,
    string Provider,
    Guid Key,
    string DisabledBy,
    string Status);

public sealed record DiffRow(DiffEntry Entry, string Kind, string ObjectType, string Name, Guid Key, string Summary, string ChangedBy);

// Rows for the generic object pages.
public sealed record LayerRow(ushort Id, string Name, string Description, int Fields, string DefaultSubLayer, uint Flags, Guid Key);

public sealed record SubLayerRow(string Name, ushort Weight, string Provider, string Description, uint Flags, Guid Key);

public sealed record ProviderRow(string Name, string ServiceName, string Description, uint Flags, Guid Key);

public sealed record CalloutRow(uint Id, string Name, string Layer, string Provider, string Description, uint Flags, Guid Key);

public sealed record ProviderContextRow(ulong Id, string Name, uint Type, string Provider, string Description, uint Flags, Guid Key);
