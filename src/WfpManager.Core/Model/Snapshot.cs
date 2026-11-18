namespace WfpManager.Core.Model;

public sealed record WfpSnapshot
{
    public int SchemaVersion { get; init; } = 1;
    public string Label { get; init; } = string.Empty;
    public DateTimeOffset TakenAt { get; init; }
    public string MachineName { get; init; } = Environment.MachineName;
    public string OsVersion { get; init; } = Environment.OSVersion.VersionString;
    public List<LayerInfo> Layers { get; init; } = [];
    public List<SubLayerInfo> SubLayers { get; init; } = [];
    public List<ProviderInfo> Providers { get; init; } = [];
    public List<CalloutInfo> Callouts { get; init; } = [];
    public List<ProviderContextInfo> ProviderContexts { get; init; } = [];
    public List<FilterInfo> Filters { get; init; } = [];
    public EngineOptionsInfo EngineOptions { get; init; } = new();
}

/// <summary>A filter removed from the engine by this app; holds everything needed to re-add it.</summary>
public sealed record DisabledFilterRecord
{
    public int SchemaVersion { get; init; } = 1;
    public required FilterInfo Filter { get; init; }
    public DateTimeOffset DisabledAt { get; init; }
    public string MachineName { get; init; } = Environment.MachineName;
    public string? DisabledBy { get; init; }
    public string? LayerName { get; init; }
    public string? ProviderName { get; init; }
    public string? OwnerSid { get; init; }
    public string? SecuritySddl { get; init; }
    public string? Note { get; init; }
}

public enum DiffKind { Added, Removed, Modified }

public sealed record FieldChange(string Path, string? OldValue, string? NewValue);

public sealed record DiffEntry
{
    public DiffKind Kind { get; init; }
    /// <summary>Filter, SubLayer, Provider, Callout, ProviderContext, Layer or EngineOptions.</summary>
    public string ObjectType { get; init; } = string.Empty;
    public Guid Key { get; init; }
    public string Name { get; init; } = string.Empty;
    public List<FieldChange> Changes { get; init; } = [];
}

public sealed record SnapshotDiffResult
{
    public string LeftLabel { get; init; } = string.Empty;
    public string RightLabel { get; init; } = string.Empty;
    public DateTimeOffset LeftTakenAt { get; init; }
    public DateTimeOffset RightTakenAt { get; init; }
    public List<DiffEntry> Entries { get; init; } = [];
}
