namespace WfpManager.Core.Model;

/// <summary>
/// Serializable, lossless representation of an FWP_VALUE0 / FWP_CONDITION_VALUE0.
/// <see cref="Data"/> holds a canonical text encoding that depends on <see cref="Type"/>.
/// </summary>
public sealed record WfpValue
{
    /// <summary>FWP_DATA_TYPE.</summary>
    public WfpDataType Type { get; init; }

    /// <summary>
    /// Canonical encoding:
    /// integers/floats: invariant number; byte arrays: hex; blobs: base64; SID: SDDL SID string;
    /// security descriptor: SDDL; unicode string: itself; V4 mask: "a.b.c.d/m.m.m.m"; V6 mask: "addr/prefix";
    /// token information: "sid:attr,sid:attr|sid:attr".
    /// </summary>
    public string? Data { get; init; }

    /// <summary>Lower bound for <see cref="WfpDataType.Range"/>.</summary>
    public WfpValue? Low { get; init; }

    /// <summary>Upper bound for <see cref="WfpDataType.Range"/>.</summary>
    public WfpValue? High { get; init; }

    public static WfpValue Empty { get; } = new() { Type = WfpDataType.Empty };

    public override string ToString() => Type switch
    {
        WfpDataType.Empty => "(empty)",
        WfpDataType.Range => $"[{Low} .. {High}]",
        _ => Data ?? string.Empty,
    };
}

/// <summary>Mirror of FWP_DATA_TYPE.</summary>
public enum WfpDataType
{
    Empty = 0,
    UInt8 = 1,
    UInt16 = 2,
    UInt32 = 3,
    UInt64 = 4,
    Int8 = 5,
    Int16 = 6,
    Int32 = 7,
    Int64 = 8,
    Float = 9,
    Double = 10,
    ByteArray16 = 11,
    ByteBlob = 12,
    Sid = 13,
    SecurityDescriptor = 14,
    TokenInformation = 15,
    TokenAccessInformation = 16,
    UnicodeString = 17,
    ByteArray6 = 18,
    V4AddrMask = 256,
    V6AddrMask = 257,
    Range = 258,
}
