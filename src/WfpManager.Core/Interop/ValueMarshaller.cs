using System.Globalization;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Windows.Win32.NetworkManagement.WindowsFilteringPlatform;
using Windows.Win32.Security;
using WfpManager.Core.Model;

namespace WfpManager.Core.Interop;

/// <summary>
/// Converts FWP_VALUE0 / FWP_CONDITION_VALUE0 unions to <see cref="WfpValue"/> and back.
/// Both native unions share the same layout (type + pointer-sized union), so one core routine handles both.
/// </summary>
internal static unsafe class ValueMarshaller
{
    private const string RawPrefix = "b64:";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static WfpValue Read(FWP_VALUE0* value) => ReadCore((WfpDataType)value->type, (byte*)&value->Anonymous);

    public static WfpValue Read(FWP_CONDITION_VALUE0* value) => ReadCore((WfpDataType)value->type, (byte*)&value->Anonymous);

    public static void Write(WfpValue value, FWP_VALUE0* target, NativeArena arena)
    {
        if (value.Type is WfpDataType.V4AddrMask or WfpDataType.V6AddrMask or WfpDataType.Range)
        {
            throw new ArgumentException($"{value.Type} is only valid inside a filter condition.", nameof(value));
        }

        target->type = (FWP_DATA_TYPE)value.Type;
        WriteCore(value, (byte*)&target->Anonymous, arena);
    }

    public static void Write(WfpValue value, FWP_CONDITION_VALUE0* target, NativeArena arena)
    {
        target->type = (FWP_DATA_TYPE)value.Type;
        WriteCore(value, (byte*)&target->Anonymous, arena);
    }

    private static WfpValue ReadCore(WfpDataType type, byte* u)
    {
        string? data = type switch
        {
            WfpDataType.Empty => null,
            WfpDataType.UInt8 => (*u).ToString(Inv),
            WfpDataType.UInt16 => (*(ushort*)u).ToString(Inv),
            WfpDataType.UInt32 => (*(uint*)u).ToString(Inv),
            WfpDataType.UInt64 => Deref(*(ulong**)u)?.ToString(Inv),
            WfpDataType.Int8 => (*(sbyte*)u).ToString(Inv),
            WfpDataType.Int16 => (*(short*)u).ToString(Inv),
            WfpDataType.Int32 => (*(int*)u).ToString(Inv),
            WfpDataType.Int64 => Deref(*(long**)u)?.ToString(Inv),
            WfpDataType.Float => (*(float*)u).ToString("R", Inv),
            WfpDataType.Double => Deref(*(double**)u)?.ToString("R", Inv),
            WfpDataType.ByteArray16 => Hex(*(byte**)u, 16),
            WfpDataType.ByteArray6 => Hex(*(byte**)u, 6),
            WfpDataType.ByteBlob or WfpDataType.TokenAccessInformation => BlobToBase64(*(FWP_BYTE_BLOB**)u),
            WfpDataType.Sid => SidToString(*(SID**)u),
            WfpDataType.SecurityDescriptor => SecurityDescriptorToString(*(FWP_BYTE_BLOB**)u),
            WfpDataType.TokenInformation => TokenInfoToString(*(FWP_TOKEN_INFORMATION**)u),
            WfpDataType.UnicodeString => *(char**)u == null ? null : new string(*(char**)u),
            WfpDataType.V4AddrMask => V4MaskToString(*(FWP_V4_ADDR_AND_MASK**)u),
            WfpDataType.V6AddrMask => V6MaskToString(*(FWP_V6_ADDR_AND_MASK**)u),
            WfpDataType.Range => null,
            _ => null,
        };

        if (type == WfpDataType.Range)
        {
            var range = *(FWP_RANGE0**)u;
            if (range == null)
            {
                return new WfpValue { Type = type };
            }

            return new WfpValue { Type = type, Low = Read(&range->valueLow), High = Read(&range->valueHigh) };
        }

        return new WfpValue { Type = type, Data = data };
    }

    private static void WriteCore(WfpValue value, byte* u, NativeArena arena)
    {
        var d = value.Data;
        switch (value.Type)
        {
            case WfpDataType.Empty:
                break;
            case WfpDataType.UInt8:
                *u = byte.Parse(Req(d), Inv);
                break;
            case WfpDataType.UInt16:
                *(ushort*)u = ushort.Parse(Req(d), Inv);
                break;
            case WfpDataType.UInt32:
                *(uint*)u = uint.Parse(Req(d), Inv);
                break;
            case WfpDataType.UInt64:
                *(ulong**)u = arena.Value(ulong.Parse(Req(d), Inv));
                break;
            case WfpDataType.Int8:
                *(sbyte*)u = sbyte.Parse(Req(d), Inv);
                break;
            case WfpDataType.Int16:
                *(short*)u = short.Parse(Req(d), Inv);
                break;
            case WfpDataType.Int32:
                *(int*)u = int.Parse(Req(d), Inv);
                break;
            case WfpDataType.Int64:
                *(long**)u = arena.Value(long.Parse(Req(d), Inv));
                break;
            case WfpDataType.Float:
                *(float*)u = float.Parse(Req(d), Inv);
                break;
            case WfpDataType.Double:
                *(double**)u = arena.Value(double.Parse(Req(d), Inv));
                break;
            case WfpDataType.ByteArray16:
                *(byte**)u = FixedBytes(d, 16, arena);
                break;
            case WfpDataType.ByteArray6:
                *(byte**)u = FixedBytes(d, 6, arena);
                break;
            case WfpDataType.ByteBlob:
            case WfpDataType.TokenAccessInformation:
                *(FWP_BYTE_BLOB**)u = Blob(d is null ? [] : Convert.FromBase64String(d), arena);
                break;
            case WfpDataType.Sid:
                *(byte**)u = arena.Bytes(SidBytes(Req(d)));
                break;
            case WfpDataType.SecurityDescriptor:
                *(FWP_BYTE_BLOB**)u = Blob(SecurityDescriptorBytes(Req(d)), arena);
                break;
            case WfpDataType.TokenInformation:
                *(FWP_TOKEN_INFORMATION**)u = TokenInfo(Req(d), arena);
                break;
            case WfpDataType.UnicodeString:
                *(char**)u = arena.String(d ?? string.Empty);
                break;
            case WfpDataType.V4AddrMask:
                *(FWP_V4_ADDR_AND_MASK**)u = V4Mask(Req(d), arena);
                break;
            case WfpDataType.V6AddrMask:
                *(FWP_V6_ADDR_AND_MASK**)u = V6Mask(Req(d), arena);
                break;
            case WfpDataType.Range:
                var range = arena.Alloc<FWP_RANGE0>();
                Write(value.Low ?? WfpValue.Empty, &range->valueLow, arena);
                Write(value.High ?? WfpValue.Empty, &range->valueHigh, arena);
                *(FWP_RANGE0**)u = range;
                break;
            default:
                throw new NotSupportedException($"FWP data type {(int)value.Type} is not supported.");
        }
    }

    // ---- helpers: native -> text -------------------------------------------------------------

    private static T? Deref<T>(T* p) where T : unmanaged => p == null ? null : *p;

    private static string? Hex(byte* p, int length) => p == null ? null : Convert.ToHexString(new ReadOnlySpan<byte>(p, length));

    internal static byte[] BlobBytes(FWP_BYTE_BLOB* blob)
        => blob == null || blob->data == null || blob->size == 0 ? [] : new ReadOnlySpan<byte>(blob->data, (int)blob->size).ToArray();

    internal static string? BlobToBase64(FWP_BYTE_BLOB* blob) => blob == null ? null : Convert.ToBase64String(BlobBytes(blob));

    internal static string? BlobToBase64(in FWP_BYTE_BLOB blob)
    {
        if (blob.size == 0 || blob.data == null)
        {
            return null;
        }

        return Convert.ToBase64String(new ReadOnlySpan<byte>(blob.data, (int)blob.size));
    }

    internal static string? SidToString(SID* sid) => sid == null ? null : new SecurityIdentifier((nint)sid).Value;

    private static string? SecurityDescriptorToString(FWP_BYTE_BLOB* blob)
    {
        var bytes = BlobBytes(blob);
        if (bytes.Length == 0)
        {
            return null;
        }

        try
        {
            return new RawSecurityDescriptor(bytes, 0).GetSddlForm(AccessControlSections.All);
        }
        catch (Exception)
        {
            return RawPrefix + Convert.ToBase64String(bytes);
        }
    }

    private static string? TokenInfoToString(FWP_TOKEN_INFORMATION* info)
    {
        if (info == null)
        {
            return null;
        }

        static string Part(SID_AND_ATTRIBUTES* items, uint count)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                sb.Append(SidToString((SID*)items[i].Sid.Value)).Append(':').Append(items[i].Attributes.ToString("X", Inv));
            }

            return sb.ToString();
        }

        return Part(info->sids, info->sidCount) + "|" + Part(info->restrictedSids, info->restrictedSidCount);
    }

    internal static string FormatIPv4(uint hostOrder)
        => $"{hostOrder >> 24}.{(hostOrder >> 16) & 0xFF}.{(hostOrder >> 8) & 0xFF}.{hostOrder & 0xFF}";

    internal static uint ParseIPv4(string text)
    {
        var b = IPAddress.Parse(text).GetAddressBytes();
        if (b.Length != 4)
        {
            throw new FormatException($"'{text}' is not an IPv4 address.");
        }

        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    private static string? V4MaskToString(FWP_V4_ADDR_AND_MASK* m)
        => m == null ? null : $"{FormatIPv4(m->addr)}/{FormatIPv4(m->mask)}";

    private static string? V6MaskToString(FWP_V6_ADDR_AND_MASK* m)
    {
        if (m == null)
        {
            return null;
        }

        var bytes = new ReadOnlySpan<byte>(&m->addr, 16).ToArray();
        return $"{new IPAddress(bytes)}/{m->prefixLength.ToString(Inv)}";
    }

    // ---- helpers: text -> native -------------------------------------------------------------

    private static string Req(string? data) => data ?? throw new FormatException("Value data is missing.");

    private static byte* FixedBytes(string? hex, int length, NativeArena arena)
    {
        var bytes = Convert.FromHexString(Req(hex));
        if (bytes.Length != length)
        {
            throw new FormatException($"Expected {length} bytes but got {bytes.Length}.");
        }

        return arena.Bytes(bytes);
    }

    internal static FWP_BYTE_BLOB* Blob(ReadOnlySpan<byte> bytes, NativeArena arena)
    {
        var blob = arena.Alloc<FWP_BYTE_BLOB>();
        blob->size = (uint)bytes.Length;
        blob->data = arena.Bytes(bytes);
        return blob;
    }

    internal static FWP_BYTE_BLOB BlobValue(string? base64, NativeArena arena)
    {
        if (string.IsNullOrEmpty(base64))
        {
            return default;
        }

        var bytes = Convert.FromBase64String(base64);
        return new FWP_BYTE_BLOB { size = (uint)bytes.Length, data = arena.Bytes(bytes) };
    }

    internal static byte[] SidBytes(string sddlSid)
    {
        var sid = new SecurityIdentifier(sddlSid);
        var buffer = new byte[sid.BinaryLength];
        sid.GetBinaryForm(buffer, 0);
        return buffer;
    }

    internal static byte[] SecurityDescriptorBytes(string text)
    {
        if (text.StartsWith(RawPrefix, StringComparison.Ordinal))
        {
            return Convert.FromBase64String(text[RawPrefix.Length..]);
        }

        var sd = new RawSecurityDescriptor(text);
        var buffer = new byte[sd.BinaryLength];
        sd.GetBinaryForm(buffer, 0);
        return buffer;
    }

    private static FWP_TOKEN_INFORMATION* TokenInfo(string text, NativeArena arena)
    {
        var parts = text.Split('|');
        var info = arena.Alloc<FWP_TOKEN_INFORMATION>();

        static SID_AND_ATTRIBUTES* Build(string part, NativeArena arena, out uint count)
        {
            var items = part.Split(',', StringSplitOptions.RemoveEmptyEntries);
            count = (uint)items.Length;
            if (items.Length == 0)
            {
                return null;
            }

            var array = arena.Alloc<SID_AND_ATTRIBUTES>(items.Length);
            for (var i = 0; i < items.Length; i++)
            {
                var sep = items[i].LastIndexOf(':');
                array[i].Sid = new PSID(arena.Bytes(SidBytes(items[i][..sep])));
                array[i].Attributes = uint.Parse(items[i][(sep + 1)..], NumberStyles.HexNumber, Inv);
            }

            return array;
        }

        info->sids = Build(parts[0], arena, out var c1);
        info->sidCount = c1;
        info->restrictedSids = Build(parts.Length > 1 ? parts[1] : string.Empty, arena, out var c2);
        info->restrictedSidCount = c2;
        return info;
    }

    private static FWP_V4_ADDR_AND_MASK* V4Mask(string text, NativeArena arena)
    {
        var slash = text.IndexOf('/');
        var m = arena.Alloc<FWP_V4_ADDR_AND_MASK>();
        m->addr = ParseIPv4(text[..slash]);
        m->mask = ParseIPv4(text[(slash + 1)..]);
        return m;
    }

    private static FWP_V6_ADDR_AND_MASK* V6Mask(string text, NativeArena arena)
    {
        var slash = text.LastIndexOf('/');
        var m = arena.Alloc<FWP_V6_ADDR_AND_MASK>();
        var bytes = IPAddress.Parse(text[..slash]).GetAddressBytes();
        bytes.CopyTo(new Span<byte>(&m->addr, 16));
        m->prefixLength = byte.Parse(text[(slash + 1)..], Inv);
        return m;
    }
}
