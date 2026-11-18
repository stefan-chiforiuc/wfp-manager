using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using WfpManager.App.Services;
using WfpManager.Core.Model;
using WfpManager.Core.Services;

namespace WfpManager.App.ViewModels;

public sealed partial class AuditPolicyRow(Guid subcategory, string name) : ObservableObject
{
    public Guid Subcategory { get; } = subcategory;

    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool Success { get; set; }

    [ObservableProperty]
    public partial bool Failure { get; set; }
}

public sealed record TimeRangeOption(string Label, TimeSpan Span);

/// <summary>Who changed WFP: audit policy management plus the Security log events 5440-5450.</summary>
public sealed partial class AuditViewModel : ObservableObject
{
    private readonly AuditService _audit;
    private readonly StatusService _status;
    private readonly IDialogService _dialogs;
    private readonly IMessenger _messenger;

    public AuditViewModel(AuditService audit, StatusService status, IDialogService dialogs, IMessenger messenger)
    {
        _audit = audit;
        _status = status;
        _dialogs = dialogs;
        _messenger = messenger;
        EventsView = CollectionViewSource.GetDefaultView(Events);
        EventsView.Filter = MatchesSearch;
        _audit.EventReceived += e => Application.Current.Dispatcher.BeginInvoke(() =>
        {
            Events.Insert(0, e);
            UpdateCount();
        });
        SelectedRange = Ranges[1];
    }

    public ObservableCollection<AuditPolicyRow> Policy { get; } =
    [
        new(AuditService.FilteringPlatformPolicyChange, "Filtering Platform Policy Change"),
        new(AuditService.OtherPolicyChange, "Other Policy Change Events"),
    ];

    public IReadOnlyList<TimeRangeOption> Ranges { get; } =
    [
        new("Last hour", TimeSpan.FromHours(1)),
        new("Last 24 hours", TimeSpan.FromDays(1)),
        new("Last 7 days", TimeSpan.FromDays(7)),
        new("Last 30 days", TimeSpan.FromDays(30)),
    ];

    public ObservableCollection<WfpAuditEvent> Events { get; } = [];

    public ICollectionView EventsView { get; }

    public ObservableCollection<PropertyRow> SelectedDetails { get; } = [];

    [ObservableProperty]
    public partial TimeRangeOption SelectedRange { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLive { get; set; }

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string PolicySummary { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowFilterCommand))]
    public partial WfpAuditEvent? Selected { get; set; }

    partial void OnSearchTextChanged(string value)
    {
        EventsView.Refresh();
        UpdateCount();
    }

    partial void OnSelectedChanged(WfpAuditEvent? value)
    {
        SelectedDetails.Clear();
        if (value is null)
        {
            return;
        }

        SelectedDetails.Add(new PropertyRow("Process", $"{value.ProcessPath} (PID {value.ProcessId})"));
        foreach (var (k, v) in value.RawData)
        {
            SelectedDetails.Add(new PropertyRow(k, v));
        }
    }

    partial void OnIsLiveChanged(bool value)
    {
        try
        {
            if (value)
            {
                _audit.StartWatching();
                _status.Set("Watching the Security log for WFP policy changes.");
            }
            else
            {
                _audit.StopWatching();
            }
        }
        catch (Exception ex)
        {
            IsLive = false;
            _dialogs.Error("Live audit", ex);
        }
    }

    private bool MatchesSearch(object o)
    {
        if (SearchText.Length == 0)
        {
            return true;
        }

        var e = (WfpAuditEvent)o;
        return string.Join('\n', e.ObjectName, e.ProcessPath, e.UserName, e.ProviderName, e.LayerName, e.ChangeType, e.ObjectType, e.ObjectKey, e.ObjectId)
            .Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateCount() => CountText = $"{EventsView.Cast<object>().Count():N0} of {Events.Count:N0} events";

    [RelayCommand]
    public async Task LoadPolicyAsync()
    {
        try
        {
            var states = await Task.Run(_audit.GetPolicy);
            foreach (var s in states)
            {
                var row = Policy.First(p => p.Subcategory == s.SubcategoryGuid);
                row.Success = s.Success;
                row.Failure = s.Failure;
            }

            PolicySummary = Policy[0].Success
                ? "Auditing is enabled: filter changes are recorded with the process and user that made them."
                : "Auditing of filter changes is OFF. Enable 'Filtering Platform Policy Change' to record who changes filters.";
        }
        catch (Exception ex)
        {
            PolicySummary = $"Could not read the audit policy: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ApplyPolicyAsync()
    {
        try
        {
            await _status.RunAsync("Applying audit policy", () => Task.Run(() =>
            {
                foreach (var p in Policy)
                {
                    _audit.SetPolicy(p.Subcategory, p.Success, p.Failure);
                }
            }));
            await LoadPolicyAsync();
            _status.Set("Audit policy applied.");
        }
        catch (Exception ex)
        {
            _dialogs.Error("Audit policy", ex);
        }
    }

    [RelayCommand]
    private async Task EnableRecommendedAsync()
    {
        Policy[0].Success = true;
        Policy[0].Failure = true;
        Policy[1].Success = true;
        await ApplyPolicyAsync();
    }

    [RelayCommand]
    private async Task LoadEventsAsync()
    {
        try
        {
            List<WfpAuditEvent> events = [];
            await _status.RunAsync("Reading the Security log", async () =>
            {
                _audit.ClearProcessCache();
                var since = DateTimeOffset.Now - SelectedRange.Span;
                events = await Task.Run(() => _audit.ReadEvents(since));
            });
            Events.Clear();
            foreach (var e in events)
            {
                Events.Add(e);
            }

            UpdateCount();
            _status.Set($"Loaded {events.Count:N0} WFP policy-change events.");
        }
        catch (Exception ex)
        {
            _dialogs.Error("Read audit events", ex);
        }
    }

    private bool CanShowFilter() => Selected is { ObjectType: "Filter", ObjectKey: not null };

    [RelayCommand(CanExecute = nameof(CanShowFilter))]
    private void ShowFilter()
    {
        if (Selected?.ObjectKey is { } key)
        {
            _messenger.Send(new NavigateToFilterMessage($"key:{key}"));
        }
    }
}
