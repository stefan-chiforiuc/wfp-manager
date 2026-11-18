using System.Security.Principal;
using WfpManager.Core.Interop;
using WfpManager.Core.Model;
using WfpManager.Core.Naming;
using WfpManager.Core.Services;
using WfpManager.Core.Storage;

namespace WfpManager.Core.Tests;

/// <summary>Tests against the real Base Filtering Engine. Skipped unless the test process is elevated.</summary>
public class LiveEngineTests
{
    private static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    [Fact]
    public void EnumeratesAllObjectTypes()
    {
        Assert.SkipUnless(IsAdmin, "Requires an elevated process.");
        using var engine = WfpEngine.Open("WfpManager tests");
        var paths = new DataPaths(Path.Combine(Path.GetTempPath(), "wfpmgr-tests", Guid.NewGuid().ToString("N")));
        var snapshot = new SnapshotService(engine, paths).Capture();

        Assert.NotEmpty(snapshot.Layers);
        Assert.NotEmpty(snapshot.SubLayers);
        Assert.NotEmpty(snapshot.Providers);
        Assert.NotEmpty(snapshot.Callouts);
        Assert.NotEmpty(snapshot.Filters);
        Assert.NotNull(snapshot.EngineOptions.CollectNetEvents);

        var catalog = new WfpCatalog(snapshot);
        foreach (var filter in snapshot.Filters.Take(200))
        {
            Assert.False(string.IsNullOrEmpty(catalog.LayerName(filter.LayerKey)));
            foreach (var c in filter.Conditions)
            {
                _ = WfpFormat.ConditionValue(c);
            }
        }

        TestContext.Current.SendDiagnosticMessage(
            $"layers={snapshot.Layers.Count} sublayers={snapshot.SubLayers.Count} providers={snapshot.Providers.Count} " +
            $"callouts={snapshot.Callouts.Count} contexts={snapshot.ProviderContexts.Count} filters={snapshot.Filters.Count}");
    }

    [Fact]
    public void LiveFilters_RoundTripThroughNativeStruct()
    {
        Assert.SkipUnless(IsAdmin, "Requires an elevated process.");
        using var engine = WfpEngine.Open("WfpManager tests");
        foreach (var filter in engine.GetFilters())
        {
            using var arena = new NativeArena();
            unsafe
            {
                var back = ObjectMapper.ToFilter(ObjectMapper.ToNativeFilter(filter, arena));
                Assert.Equal(filter.Conditions, back.Conditions);
                Assert.Equal(filter.Weight, back.Weight);
                Assert.Equal(filter.ProviderData, back.ProviderData);
            }
        }
    }

    /// <summary>
    /// Adds a harmless, non-persistent PERMIT filter for TEST-NET-3 (203.0.113.9), deactivates it, re-activates it
    /// and finally deletes it. Opt-in with WFPMANAGER_LIVE_WRITE_TESTS=1.
    /// </summary>
    [Fact]
    public void DeactivateAndActivate_RestoresIdenticalFilter()
    {
        Assert.SkipUnless(IsAdmin && Environment.GetEnvironmentVariable("WFPMANAGER_LIVE_WRITE_TESTS") == "1",
            "Requires elevation and WFPMANAGER_LIVE_WRITE_TESTS=1.");

        using var engine = WfpEngine.Open("WfpManager tests");
        var paths = new DataPaths(Path.Combine(Path.GetTempPath(), "wfpmgr-tests", Guid.NewGuid().ToString("N")));
        var store = new BackupStore(paths);
        var toggle = new FilterToggleService(engine, store);

        var key = Guid.NewGuid();
        var original = new FilterInfo
        {
            FilterKey = key,
            Name = "WfpManager test filter",
            Description = "Temporary filter created by WfpManager tests",
            LayerKey = KnownGuids.All.First(kv => kv.Value == "FWPM_LAYER_ALE_AUTH_CONNECT_V4").Key,
            SubLayerKey = KnownGuids.All.First(kv => kv.Value == "FWPM_SUBLAYER_UNIVERSAL").Key,
            Weight = new WfpValue { Type = WfpDataType.UInt8, Data = "1" },
            ActionType = 0x1002,
            Conditions =
            [
                new ConditionInfo
                {
                    FieldKey = KnownGuids.All.First(kv => kv.Value == "FWPM_CONDITION_IP_REMOTE_ADDRESS").Key,
                    MatchType = 0,
                    Value = new WfpValue { Type = WfpDataType.V4AddrMask, Data = "203.0.113.9/255.255.255.255" },
                },
                new ConditionInfo
                {
                    FieldKey = KnownGuids.All.First(kv => kv.Value == "FWPM_CONDITION_IP_REMOTE_PORT").Key,
                    MatchType = 5,
                    Value = new WfpValue
                    {
                        Type = WfpDataType.Range,
                        Low = new WfpValue { Type = WfpDataType.UInt16, Data = "1000" },
                        High = new WfpValue { Type = WfpDataType.UInt16, Data = "2000" },
                    },
                },
            ],
        };

        engine.AddFilter(original);
        try
        {
            var before = engine.GetFilter(key)!;
            var catalog = new WfpCatalog(new SnapshotService(engine, paths).Capture());

            var record = toggle.Deactivate(key, catalog, "test");
            Assert.Null(engine.GetFilter(key));
            Assert.True(store.Exists(key));

            var result = toggle.Activate(record);
            Assert.False(store.Exists(key));
            var after = engine.GetFilter(key)!;
            Assert.Equal(result.NewFilterId, after.FilterId);

            var diff = SnapshotDiff.Compare(new WfpSnapshot { Filters = [before] }, new WfpSnapshot { Filters = [after] });
            Assert.Empty(diff.Entries);
        }
        finally
        {
            if (engine.GetFilter(key) is not null)
            {
                engine.DeleteFilter(key);
            }
        }
    }

    [Fact]
    public void ReadsAuditPolicy()
    {
        Assert.SkipUnless(IsAdmin, "Requires an elevated process.");
        using var audit = new AuditService();
        var policy = audit.GetPolicy();
        Assert.Equal(2, policy.Count);
        Assert.Equal(AuditService.FilteringPlatformPolicyChange, policy[0].SubcategoryGuid);
        _ = audit.ReadEvents(DateTimeOffset.Now.AddDays(-1), max: 50);
    }
}
