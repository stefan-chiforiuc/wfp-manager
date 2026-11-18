using Windows.Win32.NetworkManagement.WindowsFilteringPlatform;
using WfpManager.Core.Interop;
using WfpManager.Core.Model;

namespace WfpManager.Core.Tests;

/// <summary>Round-trips managed filters through native FWPM_FILTER0 memory without touching the engine.</summary>
public unsafe class ValueMarshallerTests
{
    public static TheoryData<WfpValue> Values => new()
    {
        new WfpValue { Type = WfpDataType.UInt8, Data = "6" },
        new WfpValue { Type = WfpDataType.UInt16, Data = "443" },
        new WfpValue { Type = WfpDataType.UInt32, Data = "3405803785" },
        new WfpValue { Type = WfpDataType.UInt64, Data = "18446744073709551615" },
        new WfpValue { Type = WfpDataType.Int8, Data = "-5" },
        new WfpValue { Type = WfpDataType.Int16, Data = "-300" },
        new WfpValue { Type = WfpDataType.Int32, Data = "-70000" },
        new WfpValue { Type = WfpDataType.Int64, Data = "-9000000000" },
        new WfpValue { Type = WfpDataType.Float, Data = "1.5" },
        new WfpValue { Type = WfpDataType.Double, Data = "2.25" },
        new WfpValue { Type = WfpDataType.ByteArray16, Data = "20010DB8000000000000000000000001" },
        new WfpValue { Type = WfpDataType.ByteArray6, Data = "001122AABBCC" },
        new WfpValue { Type = WfpDataType.ByteBlob, Data = Convert.ToBase64String("\\device\\harddiskvolume3\\app.exe\0"u8.ToArray()) },
        new WfpValue { Type = WfpDataType.Sid, Data = "S-1-5-18" },
        new WfpValue { Type = WfpDataType.SecurityDescriptor, Data = "O:SYG:SYD:(A;;CC;;;WD)" },
        new WfpValue { Type = WfpDataType.UnicodeString, Data = "hello" },
        new WfpValue { Type = WfpDataType.V4AddrMask, Data = "192.168.1.0/255.255.255.0" },
        new WfpValue { Type = WfpDataType.V6AddrMask, Data = "2001:db8::/32" },
        new WfpValue { Type = WfpDataType.TokenInformation, Data = "S-1-5-32-544:7|S-1-5-18:0" },
        new WfpValue
        {
            Type = WfpDataType.Range,
            Low = new WfpValue { Type = WfpDataType.UInt16, Data = "1000" },
            High = new WfpValue { Type = WfpDataType.UInt16, Data = "2000" },
        },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void ConditionValue_RoundTrips(WfpValue value)
    {
        using var arena = new NativeArena();
        var native = arena.Alloc<FWP_CONDITION_VALUE0>();
        ValueMarshaller.Write(value, native, arena);
        var back = ValueMarshaller.Read(native);
        Assert.Equal(value, back);
    }

    [Fact]
    public void Filter_RoundTripsThroughNativeStruct()
    {
        var filter = new FilterInfo
        {
            FilterKey = Guid.NewGuid(),
            Name = "Test filter",
            Description = "desc",
            Flags = 0x01 | 0x04,
            ProviderKey = Guid.NewGuid(),
            ProviderData = Convert.ToBase64String([1, 2, 3]),
            LayerKey = Guid.NewGuid(),
            SubLayerKey = Guid.NewGuid(),
            Weight = new WfpValue { Type = WfpDataType.UInt64, Data = "12345" },
            Conditions =
            [
                new ConditionInfo { FieldKey = Guid.NewGuid(), MatchType = 0, Value = new WfpValue { Type = WfpDataType.UInt16, Data = "80" } },
                new ConditionInfo { FieldKey = Guid.NewGuid(), MatchType = 5, Value = new WfpValue { Type = WfpDataType.Range, Low = new WfpValue { Type = WfpDataType.UInt16, Data = "1" }, High = new WfpValue { Type = WfpDataType.UInt16, Data = "9" } } },
            ],
            ActionType = 0x5003,
            ActionKey = Guid.NewGuid(),
            ProviderContextKey = Guid.NewGuid(),
        };

        using var arena = new NativeArena();
        var native = ObjectMapper.ToNativeFilter(filter, arena);
        var back = ObjectMapper.ToFilter(native);

        Assert.Equal(filter.FilterKey, back.FilterKey);
        Assert.Equal(filter.Name, back.Name);
        Assert.Equal(filter.Description, back.Description);
        Assert.Equal(filter.Flags, back.Flags);
        Assert.Equal(filter.ProviderKey, back.ProviderKey);
        Assert.Equal(filter.ProviderData, back.ProviderData);
        Assert.Equal(filter.LayerKey, back.LayerKey);
        Assert.Equal(filter.SubLayerKey, back.SubLayerKey);
        Assert.Equal(filter.Weight, back.Weight);
        Assert.Equal(filter.Conditions, back.Conditions);
        Assert.Equal(filter.ActionType, back.ActionType);
        Assert.Equal(filter.ActionKey, back.ActionKey);
        Assert.Equal(filter.ProviderContextKey, back.ProviderContextKey);
    }

    [Fact]
    public void DisabledFlag_IsNotWrittenBack()
    {
        var filter = new FilterInfo { FilterKey = Guid.NewGuid(), Flags = 0x20 | 0x01, Weight = WfpValue.Empty };
        using var arena = new NativeArena();
        var native = ObjectMapper.ToNativeFilter(filter, arena);
        Assert.Equal(0x01u, (uint)native->flags);
    }
}
