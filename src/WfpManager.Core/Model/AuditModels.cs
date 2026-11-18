namespace WfpManager.Core.Model;

/// <summary>A parsed WFP policy-change event from the Security log (IDs 5440-5450).</summary>
public sealed record WfpAuditEvent
{
    public long RecordId { get; init; }
    public int EventId { get; init; }
    public DateTimeOffset TimeCreated { get; init; }
    /// <summary>Filter, Callout, Provider, ProviderContext, SubLayer.</summary>
    public string ObjectType { get; init; } = string.Empty;
    /// <summary>Add / Delete / Present (persistent object events).</summary>
    public string ChangeType { get; init; } = string.Empty;
    public int? ProcessId { get; init; }
    public string? ProcessPath { get; init; }
    public string? UserSid { get; init; }
    public string? UserName { get; init; }
    public Guid? ProviderKey { get; init; }
    public string? ProviderName { get; init; }
    public Guid? ObjectKey { get; init; }
    public string? ObjectName { get; init; }
    public ulong? ObjectId { get; init; }
    public Guid? LayerKey { get; init; }
    public string? LayerName { get; init; }
    public string? Weight { get; init; }
    public string? Conditions { get; init; }
    public string? Action { get; init; }
    public Guid? CalloutKey { get; init; }
    public string? CalloutName { get; init; }
    public IReadOnlyDictionary<string, string> RawData { get; init; } = new Dictionary<string, string>();
}

public sealed record AuditSubcategoryState(Guid SubcategoryGuid, string Name, bool Success, bool Failure);

/// <summary>A network event (FWPM_NET_EVENT5): drop/allow plus the filter responsible.</summary>
public sealed record NetEventInfo
{
    public DateTimeOffset Time { get; init; }
    public string Type { get; init; } = string.Empty;
    public byte? IpProtocol { get; init; }
    public string? LocalAddress { get; init; }
    public ushort? LocalPort { get; init; }
    public string? RemoteAddress { get; init; }
    public ushort? RemotePort { get; init; }
    public string? AppId { get; init; }
    public string? UserSid { get; init; }
    public ulong? FilterId { get; init; }
    public ushort? LayerId { get; init; }
    public string? Direction { get; init; }
    public bool? IsLoopback { get; init; }
}

public sealed record FilterChangeNotification(bool Added, Guid FilterKey, ulong FilterId);
