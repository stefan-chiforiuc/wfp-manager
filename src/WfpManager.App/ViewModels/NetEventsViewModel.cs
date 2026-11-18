using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using WfpManager.App.Services;
using WfpManager.Core.Interop;
using WfpManager.Core.Naming;

namespace WfpManager.App.ViewModels;

public sealed record NetEventRow(
    DateTime Time,
    string Type,
    string Direction,
    string Protocol,
    string Local,
    string Remote,
    string Application,
    ulong? FilterId,
    string Filter,
    string Layer,
    string User);

/// <summary>Recent network events (FwpmNetEventEnum5): which filter dropped or allowed which traffic.</summary>
public sealed partial class NetEventsViewModel : ObservableObject
{
    private readonly WfpEngine _engine;
    private readonly WfpState _state;
    private readonly StatusService _status;
    private readonly IDialogService _dialogs;
    private readonly IMessenger _messenger;

    public NetEventsViewModel(WfpEngine engine, WfpState state, StatusService status, IDialogService dialogs, IMessenger messenger)
    {
        _engine = engine;
        _state = state;
        _status = status;
        _dialogs = dialogs;
        _messenger = messenger;
        View = CollectionViewSource.GetDefaultView(Events);
        View.Filter = o => SearchText.Length == 0 || o.ToString()!.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
        SelectedRange = Ranges[1];
    }

    public IReadOnlyList<TimeRangeOption> Ranges { get; } =
    [
        new("Last 10 minutes", TimeSpan.FromMinutes(10)),
        new("Last hour", TimeSpan.FromHours(1)),
        new("Last 4 hours", TimeSpan.FromHours(4)),
        new("Last 24 hours", TimeSpan.FromDays(1)),
    ];

    public ObservableCollection<NetEventRow> Events { get; } = [];

    public ICollectionView View { get; }

    [ObservableProperty]
    public partial TimeRangeOption SelectedRange { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DropsOnly { get; set; } = true;

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowFilterCommand))]
    public partial NetEventRow? Selected { get; set; }

    partial void OnSearchTextChanged(string value)
    {
        View.Refresh();
        CountText = $"{View.Cast<object>().Count():N0} of {Events.Count:N0} events";
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var catalog = _state.Catalog;
            var since = DateTimeOffset.Now - SelectedRange.Span;
            var dropsOnly = DropsOnly;
            List<NetEventRow> rows = [];
            await _status.RunAsync("Reading network events", async () =>
            {
                rows = await Task.Run(() => _engine.GetNetEvents(since, 20_000)
                    .Where(e => !dropsOnly || e.Type.Contains("DROP", StringComparison.Ordinal))
                    .OrderByDescending(e => e.Time)
                    .Select(e => new NetEventRow(
                        e.Time.LocalDateTime,
                        e.Type,
                        e.Direction ?? string.Empty,
                        e.IpProtocol is { } p ? WfpFormat.Protocol(p) : string.Empty,
                        Endpoint(e.LocalAddress, e.LocalPort),
                        Endpoint(e.RemoteAddress, e.RemotePort),
                        e.AppId ?? string.Empty,
                        e.FilterId,
                        e.FilterId is { } id ? catalog.FilterById(id)?.Name ?? $"(filter {id} no longer exists)" : string.Empty,
                        LayerOf(e.FilterId, catalog),
                        e.UserSid is null ? string.Empty : WfpFormat.SidText(e.UserSid)))
                    .ToList());
            });

            Events.Clear();
            foreach (var r in rows)
            {
                Events.Add(r);
            }

            OnSearchTextChanged(SearchText);
            _status.Set($"Loaded {rows.Count:N0} network events.");
        }
        catch (WfpException ex) when (ex.ErrorCode == WfpException.FWP_E_NET_EVENTS_DISABLED)
        {
            _dialogs.Info("Network events", "Network event collection is disabled. Enable 'Collect network events' on the Settings page.");
        }
        catch (Exception ex)
        {
            _dialogs.Error("Network events", ex);
        }
    }

    /// <summary>
    /// The layerId in a net event is the kernel (FWPS) layer id, which differs from FWPM layer ids,
    /// so the layer is taken from the filter that matched.
    /// </summary>
    private static string LayerOf(ulong? filterId, WfpCatalog catalog)
        => filterId is { } id && catalog.FilterById(id) is { } f ? catalog.LayerName(f.LayerKey) : string.Empty;

    private static string Endpoint(string? address, ushort? port)
        => address is null ? string.Empty : port is { } p ? (address.Contains(':', StringComparison.Ordinal) ? $"[{address}]:{p}" : $"{address}:{p}") : address;

    private bool CanShowFilter() => Selected?.FilterId is not null;

    [RelayCommand(CanExecute = nameof(CanShowFilter))]
    private void ShowFilter()
    {
        if (Selected?.FilterId is { } id)
        {
            _messenger.Send(new NavigateToFilterMessage($"id:{id}"));
        }
    }
}
