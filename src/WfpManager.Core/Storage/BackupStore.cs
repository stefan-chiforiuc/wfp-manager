using WfpManager.Core.Model;

namespace WfpManager.Core.Storage;

/// <summary>Stores definitions of deactivated (deleted) filters so they can be re-added later.</summary>
public sealed class BackupStore(DataPaths paths)
{
    private string PathFor(Guid key) => Path.Combine(paths.DisabledFilters, $"{key:D}.json");

    public void Save(DisabledFilterRecord record)
        => JsonFile.Write(PathFor(record.Filter.FilterKey), record, WfpJsonContext.Default.DisabledFilterRecord);

    public bool Exists(Guid key) => File.Exists(PathFor(key));

    public void Delete(Guid key)
    {
        var path = PathFor(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public List<DisabledFilterRecord> LoadAll()
    {
        var list = new List<DisabledFilterRecord>();
        foreach (var file in Directory.EnumerateFiles(paths.DisabledFilters, "*.json"))
        {
            try
            {
                if (JsonFile.Read(file, WfpJsonContext.Default.DisabledFilterRecord) is { } record)
                {
                    list.Add(record);
                }
            }
            catch (Exception)
            {
                // Skip unreadable files; they stay on disk for manual inspection.
            }
        }

        return [.. list.OrderByDescending(r => r.DisabledAt)];
    }
}
