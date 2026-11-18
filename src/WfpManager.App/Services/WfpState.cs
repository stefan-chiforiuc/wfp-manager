using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using WfpManager.Core.Interop;
using WfpManager.Core.Model;
using WfpManager.Core.Naming;
using WfpManager.Core.Services;

namespace WfpManager.App.Services;

public sealed record ChangeLogEntry(DateTime Time, string Change, ulong FilterId, Guid FilterKey, string Name);

/// <summary>
/// Shared live view of the engine: the current catalog (all WFP objects), plus live add/delete
/// notifications from FwpmFilterSubscribeChanges0 that trigger a debounced refresh.
/// </summary>
public sealed partial class WfpState : ObservableObject, IDisposable
{
    private readonly WfpEngine _engine;
    private readonly SnapshotService _snapshots;
    private readonly ILogger<WfpState> _logger;
    private readonly DispatcherTimer _debounce;
    private IDisposable? _subscription;
    private int _refreshing;

    public WfpState(WfpEngine engine, SnapshotService snapshots, ILogger<WfpState> logger)
    {
        _engine = engine;
        _snapshots = snapshots;
        _logger = logger;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            if (AutoRefresh)
            {
                await RefreshAsync();
            }
        };
    }

    [ObservableProperty]
    public partial WfpCatalog Catalog { get; private set; } = WfpCatalog.Empty;

    [ObservableProperty]
    public partial DateTime? LastRefresh { get; private set; }

    /// <summary>Refresh automatically when filters are added or deleted.</summary>
    [ObservableProperty]
    public partial bool AutoRefresh { get; set; } = true;

    /// <summary>Recent filter add/delete notifications (newest first).</summary>
    public ObservableCollection<ChangeLogEntry> ChangeLog { get; } = [];

    public event EventHandler<FilterChangeNotification>? FilterChanged;

    public async Task RefreshAsync()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            return;
        }

        try
        {
            var snapshot = await Task.Run(() => _snapshots.Capture());
            Catalog = new WfpCatalog(snapshot);
            LastRefresh = DateTime.Now;
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    public void StartMonitoring()
    {
        if (_subscription is not null)
        {
            return;
        }

        var dispatcher = Application.Current.Dispatcher;
        _subscription = _engine.SubscribeFilterChanges(n => dispatcher.BeginInvoke(() => OnChange(n)));
        _logger.LogInformation("Subscribed to filter change notifications");
    }

    private void OnChange(FilterChangeNotification n)
    {
        var name = Catalog.FilterById(n.FilterId)?.Name ?? (n.Added ? "(new filter)" : "(unknown)");
        ChangeLog.Insert(0, new ChangeLogEntry(DateTime.Now, n.Added ? "Added" : "Deleted", n.FilterId, n.FilterKey, name));
        while (ChangeLog.Count > 500)
        {
            ChangeLog.RemoveAt(ChangeLog.Count - 1);
        }

        FilterChanged?.Invoke(this, n);
        _debounce.Stop();
        _debounce.Start();
    }

    public void Dispose()
    {
        _debounce.Stop();
        _subscription?.Dispose();
        _subscription = null;
    }
}
