using System.Collections;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WfpManager.App.Services;
using WfpManager.Core.Naming;

namespace WfpManager.App.ViewModels;

public enum ObjectKind { Layers, SubLayers, Providers, Callouts, ProviderContexts }

/// <summary>Generic, searchable list for layers, sublayers, providers, callouts and provider contexts.</summary>
public sealed partial class ObjectsViewModel : ObservableObject
{
    private readonly WfpState _state;
    private readonly StatusService _status;

    public ObjectsViewModel(ObjectKind kind, WfpState state, StatusService status)
    {
        Kind = kind;
        _state = state;
        _status = status;
        _state.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WfpState.Catalog))
            {
                Rebuild();
            }
        };
        Rebuild();
    }

    public ObjectKind Kind { get; }

    public string Title => Kind switch
    {
        ObjectKind.Layers => "Layers",
        ObjectKind.SubLayers => "Sublayers",
        ObjectKind.Providers => "Providers",
        ObjectKind.Callouts => "Callouts",
        ObjectKind.ProviderContexts => "Provider contexts",
        _ => Kind.ToString(),
    };

    [ObservableProperty]
    public partial ICollectionView? View { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    partial void OnSearchTextChanged(string value)
    {
        View?.Refresh();
        UpdateCount();
    }

    private void Rebuild()
    {
        var c = _state.Catalog;
        var s = c.Snapshot;
        IList rows = Kind switch
        {
            ObjectKind.Layers => s.Layers.OrderBy(l => l.LayerId)
                .Select(l => new LayerRow(l.LayerId, l.Name, l.Description ?? string.Empty, l.Fields.Count, c.SubLayerName(l.DefaultSubLayerKey), l.Flags, l.LayerKey)).ToList(),
            ObjectKind.SubLayers => s.SubLayers.OrderByDescending(x => x.Weight)
                .Select(x => new SubLayerRow(x.Name, x.Weight, c.ProviderName(x.ProviderKey), x.Description ?? string.Empty, x.Flags, x.SubLayerKey)).ToList(),
            ObjectKind.Providers => s.Providers.OrderBy(x => x.Name)
                .Select(x => new ProviderRow(x.Name, x.ServiceName ?? string.Empty, x.Description ?? string.Empty, x.Flags, x.ProviderKey)).ToList(),
            ObjectKind.Callouts => s.Callouts.OrderBy(x => x.CalloutId)
                .Select(x => new CalloutRow(x.CalloutId, x.Name, c.LayerName(x.ApplicableLayer), c.ProviderName(x.ProviderKey), x.Description ?? string.Empty, x.Flags, x.CalloutKey)).ToList(),
            ObjectKind.ProviderContexts => s.ProviderContexts.OrderBy(x => x.ProviderContextId)
                .Select(x => new ProviderContextRow(x.ProviderContextId, x.Name, x.ContextType, c.ProviderName(x.ProviderKey), x.Description ?? string.Empty, x.Flags, x.ProviderContextKey)).ToList(),
            _ => new List<object>(),
        };

        var view = CollectionViewSource.GetDefaultView(rows);
        view.Filter = o => SearchText.Length == 0 || o.ToString()!.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
        View = view;
        UpdateCount();
    }

    private void UpdateCount() => CountText = $"{View?.Cast<object>().Count() ?? 0:N0} items";

    [RelayCommand]
    private Task RefreshAsync() => _status.RunAsync("Refreshing WFP state", _state.RefreshAsync);
}
