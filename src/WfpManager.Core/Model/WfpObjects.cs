namespace WfpManager.Core.Model;

public sealed record ConditionInfo
{
    public Guid FieldKey { get; init; }
    /// <summary>FWP_MATCH_TYPE.</summary>
    public uint MatchType { get; init; }
    public WfpValue Value { get; init; } = WfpValue.Empty;
}

public sealed record FilterInfo
{
    public Guid FilterKey { get; init; }
    /// <summary>Runtime ID assigned by BFE (changes when a filter is re-added).</summary>
    public ulong FilterId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    /// <summary>FWPM_FILTER_FLAG_* bit mask.</summary>
    public uint Flags { get; init; }
    public Guid? ProviderKey { get; init; }
    /// <summary>Base64 of the providerData blob.</summary>
    public string? ProviderData { get; init; }
    public Guid LayerKey { get; init; }
    public Guid SubLayerKey { get; init; }
    public WfpValue Weight { get; init; } = WfpValue.Empty;
    public WfpValue? EffectiveWeight { get; init; }
    public List<ConditionInfo> Conditions { get; init; } = [];
    /// <summary>FWP_ACTION_TYPE.</summary>
    public uint ActionType { get; init; }
    /// <summary>calloutKey when the action invokes a callout, otherwise the filterType GUID.</summary>
    public Guid ActionKey { get; init; }
    public ulong RawContext { get; init; }
    public Guid? ProviderContextKey { get; init; }
}

public sealed record LayerFieldInfo(Guid FieldKey, uint FieldType, WfpDataType DataType);

public sealed record LayerInfo
{
    public Guid LayerKey { get; init; }
    public ushort LayerId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public uint Flags { get; init; }
    public Guid DefaultSubLayerKey { get; init; }
    public List<LayerFieldInfo> Fields { get; init; } = [];
}

public sealed record SubLayerInfo
{
    public Guid SubLayerKey { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public uint Flags { get; init; }
    public Guid? ProviderKey { get; init; }
    public string? ProviderData { get; init; }
    public ushort Weight { get; init; }
}

public sealed record ProviderInfo
{
    public Guid ProviderKey { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public uint Flags { get; init; }
    public string? ServiceName { get; init; }
    public string? ProviderData { get; init; }
}

public sealed record CalloutInfo
{
    public Guid CalloutKey { get; init; }
    public uint CalloutId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public uint Flags { get; init; }
    public Guid? ProviderKey { get; init; }
    public string? ProviderData { get; init; }
    public Guid ApplicableLayer { get; init; }
}

public sealed record ProviderContextInfo
{
    public Guid ProviderContextKey { get; init; }
    public ulong ProviderContextId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public uint Flags { get; init; }
    public Guid? ProviderKey { get; init; }
    public string? ProviderData { get; init; }
    /// <summary>FWPM_PROVIDER_CONTEXT_TYPE.</summary>
    public uint ContextType { get; init; }
}

public sealed record EngineOptionsInfo
{
    public uint? CollectNetEvents { get; init; }
    public uint? NetEventMatchAnyKeywords { get; init; }
    public uint? MonitorIpsecConnections { get; init; }
    public uint? PacketQueuing { get; init; }
    public uint? TxnWatchdogTimeoutInMSec { get; init; }
}

/// <summary>Security information of a WFP object.</summary>
public sealed record ObjectSecurityInfo(string? OwnerSid, string? OwnerAccount, string? Sddl);
