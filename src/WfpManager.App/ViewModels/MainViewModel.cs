using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using WfpManager.App.Services;

namespace WfpManager.App.ViewModels;

public sealed record NavItem(string Title, string Glyph, object ViewModel);

public sealed partial class MainViewModel : ObservableObject, IRecipient<NavigateToFilterMessage>
{
    private readonly NavItem _filters;

    public MainViewModel(
        StatusService status,
        WfpState state,
        FiltersViewModel filters,
        DisabledViewModel disabled,
        AuditViewModel audit,
        SnapshotsViewModel snapshots,
        NetEventsViewModel netEvents,
        SettingsViewModel settings,
        IMessenger messenger)
    {
        Status = status;
        State = state;
        _filters = new NavItem("Filters", "\uE71C", filters);
        Pages =
        [
            _filters,
            new NavItem("Disabled filters", "\uE769", disabled),
            new NavItem("Who changed (audit)", "\uE9D9", audit),
            new NavItem("Snapshots & diff", "\uE722", snapshots),
            new NavItem("Network events", "\uE839", netEvents),
            new NavItem("Layers", "\uE81E", new ObjectsViewModel(ObjectKind.Layers, state, status)),
            new NavItem("Sublayers", "\uE8FD", new ObjectsViewModel(ObjectKind.SubLayers, state, status)),
            new NavItem("Providers", "\uE8F1", new ObjectsViewModel(ObjectKind.Providers, state, status)),
            new NavItem("Callouts", "\uE943", new ObjectsViewModel(ObjectKind.Callouts, state, status)),
            new NavItem("Provider contexts", "\uE8EC", new ObjectsViewModel(ObjectKind.ProviderContexts, state, status)),
            new NavItem("Settings", "\uE713", settings),
        ];
        SelectedPage = _filters;
        messenger.Register(this);
    }

    public StatusService Status { get; }

    public WfpState State { get; }

    public ObservableCollection<NavItem> Pages { get; }

    [ObservableProperty]
    public partial NavItem SelectedPage { get; set; }

    public void Receive(NavigateToFilterMessage message) => SelectedPage = _filters;
}
