namespace WfpManager.Core.Storage;

/// <summary>
/// Portable data location: a "data" folder next to the executable (no registry, no AppData).
/// Can be overridden with the WFPMANAGER_DATA environment variable.
/// </summary>
public sealed class DataPaths
{
    public DataPaths(string? root = null)
    {
        Root = root
            ?? Environment.GetEnvironmentVariable("WFPMANAGER_DATA")
            ?? Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, "data");
        Directory.CreateDirectory(DisabledFilters);
        Directory.CreateDirectory(Snapshots);
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Exports);
    }

    public string Root { get; }

    public string DisabledFilters => Path.Combine(Root, "disabled");

    public string Snapshots => Path.Combine(Root, "snapshots");

    public string Logs => Path.Combine(Root, "logs");

    public string Exports => Path.Combine(Root, "exports");
}
