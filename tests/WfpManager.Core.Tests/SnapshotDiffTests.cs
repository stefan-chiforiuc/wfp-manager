using System.Text.Json;
using WfpManager.Core.Model;
using WfpManager.Core.Services;
using WfpManager.Core.Storage;

namespace WfpManager.Core.Tests;

public class SnapshotDiffTests
{
    private static FilterInfo Filter(Guid key, ulong id, params ConditionInfo[] conditions) => new()
    {
        FilterKey = key,
        FilterId = id,
        Name = "f",
        Weight = new WfpValue { Type = WfpDataType.UInt64, Data = "10" },
        Conditions = [.. conditions],
        ActionType = 0x1001,
    };

    private static ConditionInfo Port(string port) => new()
    {
        FieldKey = Guid.Parse("C35A604D-D22B-4E1A-91B4-68F674EE674B"),
        Value = new WfpValue { Type = WfpDataType.UInt16, Data = port },
    };

    [Fact]
    public void DetectsAddedRemovedAndModified()
    {
        var keep = Guid.NewGuid();
        var removed = Guid.NewGuid();
        var added = Guid.NewGuid();
        var left = new WfpSnapshot { Filters = [Filter(keep, 1, Port("80")), Filter(removed, 2)] };
        var right = new WfpSnapshot { Filters = [Filter(keep, 1, Port("443")) with { ActionType = 0x1002 }, Filter(added, 3)] };

        var diff = SnapshotDiff.Compare(left, right);

        Assert.Contains(diff.Entries, e => e.Kind == DiffKind.Added && e.Key == added);
        Assert.Contains(diff.Entries, e => e.Kind == DiffKind.Removed && e.Key == removed);
        var modified = Assert.Single(diff.Entries, e => e.Kind == DiffKind.Modified);
        Assert.Contains(modified.Changes, c => c.Path == "actionType" && c.OldValue == "4097" && c.NewValue == "4098");
        Assert.Contains(modified.Changes, c => c.Path == "conditions[-]");
        Assert.Contains(modified.Changes, c => c.Path == "conditions[+]");
    }

    [Fact]
    public void ReaddedFilter_WithNewRuntimeId_IsNotAChange()
    {
        var key = Guid.NewGuid();
        var left = new WfpSnapshot { Filters = [Filter(key, 100, Port("80"))] };
        var right = new WfpSnapshot { Filters = [Filter(key, 999, Port("80"))] };

        Assert.Empty(SnapshotDiff.Compare(left, right).Entries);
        Assert.NotEmpty(SnapshotDiff.Compare(left, right, ignoreRuntimeIds: false).Entries);
    }

    [Fact]
    public void ConditionOrder_DoesNotMatter()
    {
        var key = Guid.NewGuid();
        var left = new WfpSnapshot { Filters = [Filter(key, 1, Port("80"), Port("443"))] };
        var right = new WfpSnapshot { Filters = [Filter(key, 1, Port("443"), Port("80"))] };
        Assert.Empty(SnapshotDiff.Compare(left, right).Entries);
    }

    [Fact]
    public void EngineOptionChange_IsReported()
    {
        var left = new WfpSnapshot { EngineOptions = new EngineOptionsInfo { CollectNetEvents = 1 } };
        var right = new WfpSnapshot { EngineOptions = new EngineOptionsInfo { CollectNetEvents = 0 } };
        var entry = Assert.Single(SnapshotDiff.Compare(left, right).Entries);
        Assert.Equal("EngineOptions", entry.ObjectType);
    }

    [Fact]
    public void Snapshot_JsonRoundTrip()
    {
        var snapshot = new WfpSnapshot
        {
            Label = "x",
            TakenAt = DateTimeOffset.UtcNow,
            Filters = [Filter(Guid.NewGuid(), 5, Port("53"))],
        };
        var json = JsonSerializer.Serialize(snapshot, WfpJsonContext.Default.WfpSnapshot);
        var back = JsonSerializer.Deserialize(json, WfpJsonContext.Default.WfpSnapshot)!;
        Assert.Empty(SnapshotDiff.Compare(snapshot, back, ignoreRuntimeIds: false).Entries);
    }
}
