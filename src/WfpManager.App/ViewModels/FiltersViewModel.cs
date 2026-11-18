using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using WfpManager.App.Services;
using WfpManager.Core.Interop;
using WfpManager.Core.Naming;
using WfpManager.Core.Services;
using WfpManager.Core.Storage;

namespace WfpManager.App.ViewModels;

public sealed partial class FiltersViewModel : ObservableObject, IRecipient<NavigateToFilterMessage>
{
    public const string All = "(all)";
    private readonly WfpState _state;
    private readonly WfpEngine _engine;
    private readonly FilterToggleService _toggle;
    private readonly StatusService _status;
    private readonly IDialogService _dialogs;
    private List<FilterRow> _rows = [];

    public FiltersViewModel(WfpState state, WfpEngine engine, FilterToggleService toggle, StatusService status, IDialogService dialogs, IMessenger messenger)
    {
        _state = state;
        _engine = engine;
        _toggle = toggle;
        _status = status;
        _dialogs = dialogs;
        messenger.Register(this);
        _state.PropertyChanged += async (_, e) =>
        {
            if (e.PropertyName == nameof(WfpState.Catalog))
            {
                await RebuildAsync();
            }
        };
    }

    [ObservableProperty]
    public partial ICollectionView? View { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedLayer { get; set; } = All;

    [ObservableProperty]
    public partial string SelectedAction { get; set; } = All;

    [ObservableProperty]
    public partial string SelectedProvider { get; set; } = All;

    [ObservableProperty]
    public partial ObservableCollection<string> LayerOptions { get; private set; } = [All];

    [ObservableProperty]
    public partial ObservableCollection<string> ActionOptions { get; private set; } = [All];

    [ObservableProperty]
    public partial ObservableCollection<string> ProviderOptions { get; private set; } = [All];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeactivateCommand), nameof(CopyJsonCommand), nameof(ExportJsonCommand))]
    public partial FilterRow? Selected { get; set; }

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? SelectedOwner { get; private set; }

    public ObservableCollection<ConditionRow> SelectedConditions { get; } = [];

    public ObservableCollection<PropertyRow> SelectedProperties { get; } = [];

    public ObservableCollection<ChangeLogEntry> ChangeLog => _state.ChangeLog;

    public WfpState State => _state;

    public void Receive(NavigateToFilterMessage message)
    {
        SelectedLayer = All;
        SelectedAction = All;
        SelectedProvider = All;
        SearchText = message.Query;
        Selected = View?.Cast<FilterRow>().FirstOrDefault();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedLayerChanged(string value) => ApplyFilter();

    partial void OnSelectedActionChanged(string value) => ApplyFilter();

    partial void OnSelectedProviderChanged(string value) => ApplyFilter();

    partial void OnSelectedChanged(FilterRow? value) => _ = LoadDetailsAsync(value);

    private async Task RebuildAsync()
    {
        var catalog = _state.Catalog;
        var selectedKey = Selected?.Key;
        var rows = await Task.Run(() => catalog.Snapshot.Filters.Select(f => new FilterRow(f, catalog)).ToList());
        _rows = rows;

        var oldSort = View?.SortDescriptions.ToList() ?? [new SortDescription(nameof(FilterRow.Id), ListSortDirection.Ascending)];
        var view = CollectionViewSource.GetDefaultView(rows);
        foreach (var sort in oldSort)
        {
            view.SortDescriptions.Add(sort);
        }

        view.Filter = Matches;
        View = view;

        LayerOptions = [All, .. rows.Select(r => r.Layer).Distinct().Order()];
        ActionOptions = [All, .. rows.Select(r => r.Action).Distinct().Order()];
        ProviderOptions = [All, .. rows.Select(r => r.Provider).Where(p => p.Length > 0).Distinct().Order()];
        if (!LayerOptions.Contains(SelectedLayer))
        {
            SelectedLayer = All;
        }

        if (!ProviderOptions.Contains(SelectedProvider))
        {
            SelectedProvider = All;
        }

        UpdateCount();
        Selected = selectedKey is { } k ? rows.FirstOrDefault(r => r.Key == k) : null;
    }

    private bool Matches(object item)
    {
        var row = (FilterRow)item;
        if (SelectedLayer != All && row.Layer != SelectedLayer)
        {
            return false;
        }

        if (SelectedAction != All && row.Action != SelectedAction)
        {
            return false;
        }

        if (SelectedProvider != All && row.Provider != SelectedProvider)
        {
            return false;
        }

        var q = SearchText.Trim();
        if (q.Length == 0)
        {
            return true;
        }

        if (q.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
        {
            return ulong.TryParse(q.AsSpan(3).Trim(), CultureInfo.InvariantCulture, out var id) && row.Id == id;
        }

        if (q.StartsWith("key:", StringComparison.OrdinalIgnoreCase))
        {
            return Guid.TryParse(q.AsSpan(4).Trim(), out var key) && row.Key == key;
        }

        return q.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).All(row.SearchText.Contains);
    }

    private void UpdateCount()
    {
        var shown = View?.Cast<object>().Count() ?? 0;
        CountText = $"{shown:N0} of {_rows.Count:N0} filters";
    }

    private async Task LoadDetailsAsync(FilterRow? row)
    {
        SelectedConditions.Clear();
        SelectedProperties.Clear();
        SelectedOwner = null;
        if (row is null)
        {
            return;
        }

        var f = row.Filter;
        var catalog = _state.Catalog;
        foreach (var c in f.Conditions)
        {
            SelectedConditions.Add(new ConditionRow(WfpFormat.FieldName(c.FieldKey), WfpFormat.Match(c.MatchType), WfpFormat.ConditionValue(c), c.Value.Type.ToString(), c.FieldKey));
        }

        void P(string name, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                SelectedProperties.Add(new PropertyRow(name, value));
            }
        }

        P("Name", f.Name);
        P("Description", f.Description);
        P("Filter ID", f.FilterId.ToString(CultureInfo.InvariantCulture));
        P("Filter key", f.FilterKey.ToString("B"));
        P("Action", row.Action);
        if (WfpFormat.IsCallout(f.ActionType))
        {
            P("Callout", $"{row.Callout} {f.ActionKey:B}");
        }

        P("Layer", $"{row.Layer} {f.LayerKey:B}");
        P("Sublayer", $"{row.SubLayer} {f.SubLayerKey:B}");
        P("Provider", f.ProviderKey is { } pk ? $"{row.Provider} {pk:B}" : "(none)");
        P("Provider service", catalog.Provider(f.ProviderKey)?.ServiceName);
        P("Weight", WfpFormat.Weight(f.Weight));
        P("Effective weight", WfpFormat.Weight(f.EffectiveWeight));
        P("Flags", row.Flags.Length == 0 ? "(none)" : row.Flags);
        if (f.ProviderContextKey is { } ctx)
        {
            P("Provider context", $"{catalog.ProviderContextName(ctx)} {ctx:B}");
        }
        else if (f.RawContext != 0)
        {
            P("Raw context", $"0x{f.RawContext:X}");
        }

        P("Provider data", f.ProviderData is null ? null : WfpFormat.BlobText(f.ProviderData));

        try
        {
            var security = await Task.Run(() => _engine.GetFilterSecurity(f.FilterKey));
            if (Selected == row)
            {
                SelectedOwner = security.OwnerAccount is null ? security.OwnerSid : $"{security.OwnerAccount} ({security.OwnerSid})";
                P("Owner", SelectedOwner);
                P("Security (SDDL)", security.Sddl);
            }
        }
        catch (WfpException ex)
        {
            P("Owner", $"unavailable: {ex.Message}");
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => _status.RunAsync("Refreshing WFP state", _state.RefreshAsync);

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = string.Empty;
        SelectedLayer = All;
        SelectedAction = All;
        SelectedProvider = All;
    }

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeactivateAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var warnings = FilterToggleService.AssessRisk(row.Filter, _state.Catalog);
        var message = $"Deactivate filter '{row.Name}' (ID {row.Id})?\n\n" +
                      "The full definition is saved to the 'Disabled' list and the filter is deleted from the engine. " +
                      "You can activate it again from the Disabled page.\n\n" +
                      (warnings.Count > 0 ? "Warnings:\n- " + string.Join("\n- ", warnings) : string.Empty);
        if (!_dialogs.Confirm("Deactivate filter", message, warning: warnings.Count > 0))
        {
            return;
        }

        try
        {
            await _status.RunAsync($"Deactivating filter {row.Id}", async () =>
            {
                await Task.Run(() => _toggle.Deactivate(row.Key, _state.Catalog));
                await _state.RefreshAsync();
            });
            _status.Set($"Filter '{row.Name}' (ID {row.Id}) deactivated and backed up.");
        }
        catch (Exception ex)
        {
            _dialogs.Error("Deactivate failed", ex);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void CopyJson()
    {
        if (Selected is { } row)
        {
            Clipboard.SetText(JsonSerializer.Serialize(row.Filter, WfpJsonContext.Default.FilterInfo));
            _status.Set("Filter JSON copied to clipboard.");
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ExportJson()
    {
        if (Selected is not { } row)
        {
            return;
        }

        var path = _dialogs.SaveFile("Export filter", "JSON (*.json)|*.json", $"filter-{row.Id}.json");
        if (path is not null)
        {
            JsonFile.Write(path, row.Filter, WfpJsonContext.Default.FilterInfo);
            _status.Set($"Exported to {path}");
        }
    }

    private void ApplyFilter()
    {
        View?.Refresh();
        UpdateCount();
    }
}
