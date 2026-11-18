using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using WfpManager.App.Services;
using WfpManager.Core.Naming;
using WfpManager.Core.Services;
using WfpManager.Core.Storage;

namespace WfpManager.App.ViewModels;

/// <summary>Filters that were deactivated by this app (backed up and deleted) and can be activated again.</summary>
public sealed partial class DisabledViewModel : ObservableObject
{
    private readonly BackupStore _store;
    private readonly FilterToggleService _toggle;
    private readonly WfpState _state;
    private readonly StatusService _status;
    private readonly IDialogService _dialogs;
    private readonly IMessenger _messenger;
    private readonly DataPaths _paths;

    public DisabledViewModel(BackupStore store, FilterToggleService toggle, WfpState state, StatusService status, IDialogService dialogs, IMessenger messenger, DataPaths paths)
    {
        _store = store;
        _toggle = toggle;
        _state = state;
        _status = status;
        _dialogs = dialogs;
        _messenger = messenger;
        _paths = paths;
        _state.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WfpState.Catalog))
            {
                Reload();
            }
        };
    }

    public ObservableCollection<DisabledRow> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ActivateCommand), nameof(DeleteBackupCommand))]
    public partial DisabledRow? Selected { get; set; }

    public ObservableCollection<ConditionRow> SelectedConditions { get; } = [];

    partial void OnSelectedChanged(DisabledRow? value)
    {
        SelectedConditions.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var c in value.Record.Filter.Conditions)
        {
            SelectedConditions.Add(new ConditionRow(WfpFormat.FieldName(c.FieldKey), WfpFormat.Match(c.MatchType), WfpFormat.ConditionValue(c), c.Value.Type.ToString(), c.FieldKey));
        }
    }

    [RelayCommand]
    public void Reload()
    {
        var selected = Selected?.Key;
        var catalog = _state.Catalog;
        var activeKeys = catalog.Snapshot.Filters.Select(f => f.FilterKey).ToHashSet();
        Items.Clear();
        foreach (var r in _store.LoadAll())
        {
            var f = r.Filter;
            Items.Add(new DisabledRow(
                r,
                r.DisabledAt.LocalDateTime,
                f.Name,
                WfpFormat.Action(f.ActionType),
                r.LayerName ?? catalog.LayerName(f.LayerKey),
                r.ProviderName ?? catalog.ProviderName(f.ProviderKey),
                f.FilterKey,
                r.DisabledBy ?? string.Empty,
                activeKeys.Contains(f.FilterKey) ? "Re-created by its owner" : "Disabled"));
        }

        Selected = selected is { } k ? Items.FirstOrDefault(i => i.Key == k) : null;
    }

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task ActivateAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        if (!_dialogs.Confirm("Activate filter", $"Re-add filter '{row.Name}' to the filtering engine?"))
        {
            return;
        }

        try
        {
            ActivationResult? result = null;
            await _status.RunAsync($"Activating '{row.Name}'", async () =>
            {
                result = await Task.Run(() => _toggle.Activate(row.Record));
                await _state.RefreshAsync();
            });
            _status.Set($"Filter '{row.Name}' activated with new ID {result!.NewFilterId}.");
            if (result.SecurityNote is not null)
            {
                _dialogs.Info("Filter activated", result.SecurityNote);
            }

            Reload();
        }
        catch (Exception ex)
        {
            _dialogs.Error("Activate failed", ex);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DeleteBackup()
    {
        if (Selected is not { } row)
        {
            return;
        }

        if (_dialogs.Confirm("Delete backup", $"Permanently delete the saved definition of '{row.Name}'? It can no longer be activated from this app.", warning: true))
        {
            _store.Delete(row.Key);
            Reload();
        }
    }

    [RelayCommand]
    private void ShowInFilters()
    {
        if (Selected is { } row)
        {
            _messenger.Send(new NavigateToFilterMessage($"key:{row.Key}"));
        }
    }

    [RelayCommand]
    private void OpenFolder() => Process.Start(new ProcessStartInfo(_paths.DisabledFilters) { UseShellExecute = true });
}
