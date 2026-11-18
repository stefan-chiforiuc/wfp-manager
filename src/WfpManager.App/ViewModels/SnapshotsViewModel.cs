using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using WfpManager.App.Services;
using WfpManager.Core.Model;
using WfpManager.Core.Services;
using WfpManager.Core.Storage;

namespace WfpManager.App.ViewModels;

public sealed record SnapshotChoice(string Display, SnapshotFile? File)
{
    public override string ToString() => Display;
}

/// <summary>On-demand snapshots and a diff between two of them (or a snapshot and the live state).</summary>
public sealed partial class SnapshotsViewModel : ObservableObject
{
    private static readonly SnapshotChoice Live = new("Live (current state)", null);
    private readonly SnapshotService _snapshots;
    private readonly AuditService _audit;
    private readonly StatusService _status;
    private readonly IDialogService _dialogs;
    private readonly IMessenger _messenger;
    private readonly DataPaths _paths;
    private SnapshotDiffResult? _lastDiff;

    public SnapshotsViewModel(SnapshotService snapshots, AuditService audit, StatusService status, IDialogService dialogs, IMessenger messenger, DataPaths paths)
    {
        _snapshots = snapshots;
        _audit = audit;
        _status = status;
        _dialogs = dialogs;
        _messenger = messenger;
        _paths = paths;
        Reload();
    }

    public ObservableCollection<SnapshotFile> Snapshots { get; } = [];

    public ObservableCollection<SnapshotChoice> LeftChoices { get; } = [];

    public ObservableCollection<SnapshotChoice> RightChoices { get; } = [];

    public ObservableCollection<DiffRow> DiffRows { get; } = [];

    public ObservableCollection<FieldChange> SelectedChanges { get; } = [];

    public ObservableCollection<WfpAuditEvent> AuditEvents { get; } = [];

    [ObservableProperty]
    public partial string NewLabel { get; set; } = "before";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteSnapshotCommand))]
    public partial SnapshotFile? SelectedSnapshot { get; set; }

    [ObservableProperty]
    public partial SnapshotChoice? Left { get; set; }

    [ObservableProperty]
    public partial SnapshotChoice? Right { get; set; }

    [ObservableProperty]
    public partial bool IgnoreRuntimeIds { get; set; } = true;

    [ObservableProperty]
    public partial string Summary { get; private set; } = "Take a snapshot, run the application you want to inspect, then compare the snapshot with the live state (or a second snapshot).";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowFilterCommand))]
    public partial DiffRow? SelectedDiff { get; set; }

    partial void OnSelectedDiffChanged(DiffRow? value)
    {
        SelectedChanges.Clear();
        foreach (var c in value?.Entry.Changes ?? [])
        {
            SelectedChanges.Add(c);
        }
    }

    [RelayCommand]
    private void Reload()
    {
        var left = Left?.File?.Path;
        var right = Right?.File?.Path;
        Snapshots.Clear();
        LeftChoices.Clear();
        RightChoices.Clear();
        RightChoices.Add(Live);
        foreach (var s in _snapshots.List())
        {
            Snapshots.Add(s);
            LeftChoices.Add(new SnapshotChoice(s.DisplayName, s));
            RightChoices.Add(new SnapshotChoice(s.DisplayName, s));
        }

        Left = LeftChoices.FirstOrDefault(c => c.File?.Path == left) ?? LeftChoices.FirstOrDefault();
        Right = RightChoices.FirstOrDefault(c => c.File?.Path == right) ?? Live;
    }

    [RelayCommand]
    private async Task TakeSnapshotAsync()
    {
        try
        {
            SnapshotFile? file = null;
            await _status.RunAsync("Taking snapshot", async () => file = await Task.Run(() => _snapshots.TakeAndSave(NewLabel)));
            Reload();
            Left = LeftChoices.FirstOrDefault(c => c.File?.Path == file!.Path) ?? Left;
            _status.Set($"Snapshot '{file!.Label}' saved.");
            NewLabel = NewLabel == "before" ? "after" : NewLabel;
        }
        catch (Exception ex)
        {
            _dialogs.Error("Snapshot failed", ex);
        }
    }

    private bool HasSnapshotSelection() => SelectedSnapshot is not null;

    [RelayCommand(CanExecute = nameof(HasSnapshotSelection))]
    private void DeleteSnapshot()
    {
        if (SelectedSnapshot is { } s && _dialogs.Confirm("Delete snapshot", $"Delete snapshot '{s.DisplayName}'?"))
        {
            _snapshots.Delete(s);
            Reload();
        }
    }

    [RelayCommand]
    private async Task CompareAsync()
    {
        if (Left is null || Right is null)
        {
            _dialogs.Info("Compare", "Take at least one snapshot first.");
            return;
        }

        try
        {
            SnapshotDiffResult? diff = null;
            List<WfpAuditEvent> events = [];
            string? auditNote = null;
            var ignore = IgnoreRuntimeIds;
            var (leftChoice, rightChoice) = (Left, Right);
            await _status.RunAsync("Comparing snapshots", async () =>
            {
                (diff, events, auditNote) = await Task.Run(() =>
                {
                    var l = Load(leftChoice);
                    var r = Load(rightChoice);
                    var d = SnapshotDiff.Compare(l, r, ignore);
                    var (from, to) = l.TakenAt <= r.TakenAt ? (l.TakenAt, r.TakenAt) : (r.TakenAt, l.TakenAt);
                    try
                    {
                        return (d, _audit.ReadEvents(from.AddSeconds(-2), to.AddSeconds(2)), (string?)null);
                    }
                    catch (Exception ex)
                    {
                        return (d, new List<WfpAuditEvent>(), (string?)$"Audit log unavailable: {ex.Message}");
                    }
                });
            });

            _lastDiff = diff;
            ShowDiff(diff!, events);
            var counts = diff!.Entries.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count());
            Summary = $"{diff.LeftLabel} -> {diff.RightLabel}: {counts.GetValueOrDefault(DiffKind.Added)} added, " +
                      $"{counts.GetValueOrDefault(DiffKind.Removed)} removed, {counts.GetValueOrDefault(DiffKind.Modified)} modified. " +
                      $"{events.Count} audit events in this time window." + (auditNote is null ? string.Empty : $" ({auditNote})");
            _status.Set(Summary);
        }
        catch (Exception ex)
        {
            _dialogs.Error("Compare failed", ex);
        }
    }

    private WfpSnapshot Load(SnapshotChoice choice) => choice.File is null ? _snapshots.Capture("Live") : _snapshots.Load(choice.File);

    private void ShowDiff(SnapshotDiffResult diff, List<WfpAuditEvent> events)
    {
        DiffRows.Clear();
        AuditEvents.Clear();
        foreach (var e in events)
        {
            AuditEvents.Add(e);
        }

        // Latest audit event per object key = who made the change.
        var byKey = events.Where(e => e.ObjectKey is not null)
            .GroupBy(e => e.ObjectKey!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.TimeCreated).First());

        foreach (var entry in diff.Entries.OrderBy(e => e.ObjectType).ThenBy(e => e.Kind).ThenBy(e => e.Name))
        {
            var who = byKey.TryGetValue(entry.Key, out var ev)
                ? $"{ShortProcess(ev.ProcessPath)} (PID {ev.ProcessId}, {ev.UserName})"
                : string.Empty;
            var summary = entry.Kind == DiffKind.Modified
                ? string.Join("; ", entry.Changes.Take(4).Select(c => c.Path)) + (entry.Changes.Count > 4 ? $" (+{entry.Changes.Count - 4})" : string.Empty)
                : string.Empty;
            DiffRows.Add(new DiffRow(entry, entry.Kind.ToString(), entry.ObjectType, entry.Name, entry.Key, summary, who));
        }
    }

    /// <summary>"C:\...\svchost.exe [mpssvc]" -> "svchost.exe [mpssvc]".</summary>
    private static string ShortProcess(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.StartsWith('('))
        {
            return path ?? string.Empty;
        }

        var bracket = path.IndexOf(" [", StringComparison.Ordinal);
        return bracket < 0 ? Path.GetFileName(path) : Path.GetFileName(path[..bracket]) + path[bracket..];
    }

    private bool CanShowFilter() => SelectedDiff is { ObjectType: "Filter", Kind: not "Removed" };

    [RelayCommand(CanExecute = nameof(CanShowFilter))]
    private void ShowFilter()
    {
        if (SelectedDiff is { } d)
        {
            _messenger.Send(new NavigateToFilterMessage($"key:{d.Key}"));
        }
    }

    [RelayCommand]
    private void ExportJson()
    {
        if (_lastDiff is null)
        {
            return;
        }

        var path = _dialogs.SaveFile("Export diff", "JSON (*.json)|*.json", $"wfp-diff-{DateTime.Now:yyyyMMdd-HHmmss}.json", _paths.Exports);
        if (path is not null)
        {
            JsonFile.Write(path, _lastDiff, WfpJsonContext.Default.SnapshotDiffResult);
            _status.Set($"Diff exported to {path}");
        }
    }

    [RelayCommand]
    private void ExportCsv()
    {
        if (_lastDiff is null)
        {
            return;
        }

        var path = _dialogs.SaveFile("Export diff", "CSV (*.csv)|*.csv", $"wfp-diff-{DateTime.Now:yyyyMMdd-HHmmss}.csv", _paths.Exports);
        if (path is null)
        {
            return;
        }

        static string Q(string? v) => "\"" + (v ?? string.Empty).Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        var sb = new StringBuilder("Kind,ObjectType,Name,Key,ChangedBy,Field,Old,New\r\n");
        foreach (var row in DiffRows)
        {
            var changes = row.Entry.Changes.Count == 0 ? [new FieldChange(string.Empty, null, null)] : row.Entry.Changes;
            foreach (var c in changes)
            {
                sb.Append(CultureInfo.InvariantCulture, $"{Q(row.Kind)},{Q(row.ObjectType)},{Q(row.Name)},{Q(row.Key.ToString("B"))},{Q(row.ChangedBy)},{Q(c.Path)},{Q(c.OldValue)},{Q(c.NewValue)}\r\n");
            }
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        _status.Set($"Diff exported to {path}");
    }
}
