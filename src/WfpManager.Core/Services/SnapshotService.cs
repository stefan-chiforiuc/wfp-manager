using System.Globalization;
using System.Text.RegularExpressions;
using WfpManager.Core.Interop;
using WfpManager.Core.Model;
using WfpManager.Core.Storage;

namespace WfpManager.Core.Services;

public sealed record SnapshotFile(string Path, string Label, DateTimeOffset TakenAt)
{
    public string DisplayName => $"{TakenAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}  {Label}";
}

/// <summary>Captures the complete WFP state and stores it as JSON under data\snapshots.</summary>
public sealed partial class SnapshotService(WfpEngine engine, DataPaths paths)
{
    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";

    /// <summary>Reads the live state from the engine (not saved).</summary>
    public WfpSnapshot Capture(string label = "Live") => new()
    {
        Label = label,
        TakenAt = DateTimeOffset.UtcNow,
        Layers = engine.GetLayers(),
        SubLayers = engine.GetSubLayers(),
        Providers = engine.GetProviders(),
        Callouts = engine.GetCallouts(),
        ProviderContexts = engine.GetProviderContexts(),
        Filters = engine.GetFilters(),
        EngineOptions = engine.GetEngineOptions(),
    };

    public SnapshotFile TakeAndSave(string label)
    {
        var snapshot = Capture(string.IsNullOrWhiteSpace(label) ? "snapshot" : label.Trim());
        var file = Path.Combine(paths.Snapshots, $"{snapshot.TakenAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}_{Sanitize(snapshot.Label)}.json");
        JsonFile.Write(file, snapshot, WfpJsonContext.Default.WfpSnapshot);
        return new SnapshotFile(file, snapshot.Label, snapshot.TakenAt);
    }

    public List<SnapshotFile> List()
    {
        var list = new List<SnapshotFile>();
        foreach (var file in Directory.EnumerateFiles(paths.Snapshots, "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var sep = name.IndexOf('_');
            if (sep > 0 && DateTime.TryParseExact(name[..sep], TimeFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var taken))
            {
                list.Add(new SnapshotFile(file, name[(sep + 1)..], new DateTimeOffset(taken, TimeSpan.Zero)));
            }
        }

        return [.. list.OrderByDescending(s => s.TakenAt)];
    }

    public WfpSnapshot Load(SnapshotFile file)
        => JsonFile.Read(file.Path, WfpJsonContext.Default.WfpSnapshot)
           ?? throw new InvalidDataException($"Snapshot '{file.Path}' is empty.");

    public void Delete(SnapshotFile file) => File.Delete(file.Path);

    private static string Sanitize(string label)
    {
        var cleaned = InvalidChars().Replace(label, "-");
        return cleaned.Length > 60 ? cleaned[..60] : cleaned;
    }

    [GeneratedRegex(@"[^A-Za-z0-9\-\. ]")]
    private static partial Regex InvalidChars();
}
