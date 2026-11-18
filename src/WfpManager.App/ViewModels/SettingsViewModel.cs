using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WfpManager.App.Services;
using WfpManager.Core.Interop;
using WfpManager.Core.Model;
using WfpManager.Core.Storage;

namespace WfpManager.App.ViewModels;

/// <summary>Filter engine options (FwpmEngineGetOption0 / FwpmEngineSetOption0) and app settings.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private const uint KeywordInboundMulticast = 1;
    private const uint KeywordInboundBroadcast = 2;
    private const uint KeywordCapabilityDrop = 4;
    private const uint KeywordCapabilityAllow = 8;
    private const uint KeywordClassifyAllow = 16;
    private const uint KeywordPortScanningDrop = 32;
    private readonly WfpEngine _engine;
    private readonly StatusService _status;
    private readonly IDialogService _dialogs;
    private EngineOptionsInfo _loaded = new();

    public SettingsViewModel(WfpEngine engine, StatusService status, IDialogService dialogs, DataPaths paths)
    {
        _engine = engine;
        _status = status;
        _dialogs = dialogs;
        DataFolder = paths.Root;
    }

    public string DataFolder { get; }

    public IReadOnlyList<string> Themes { get; } = ["System", "Light", "Dark"];

    [ObservableProperty]
    public partial string SelectedTheme { get; set; } = "System";

    [ObservableProperty]
    public partial bool CollectNetEvents { get; set; }

    [ObservableProperty]
    public partial bool InboundMulticast { get; set; }

    [ObservableProperty]
    public partial bool InboundBroadcast { get; set; }

    [ObservableProperty]
    public partial bool CapabilityDrop { get; set; }

    [ObservableProperty]
    public partial bool CapabilityAllow { get; set; }

    [ObservableProperty]
    public partial bool ClassifyAllow { get; set; }

    [ObservableProperty]
    public partial bool PortScanningDrop { get; set; }

    [ObservableProperty]
    public partial bool MonitorIpsecConnections { get; set; }

    [ObservableProperty]
    public partial bool PacketQueueInbound { get; set; }

    [ObservableProperty]
    public partial bool PacketQueueForward { get; set; }

    [ObservableProperty]
    public partial string TxnWatchdogTimeout { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RawOptions { get; private set; } = string.Empty;

    partial void OnSelectedThemeChanged(string value)
    {
#pragma warning disable WPF0001 // ThemeMode is marked experimental; it is the documented way to switch the Fluent theme.
        Application.Current.ThemeMode = value switch
        {
            "Light" => ThemeMode.Light,
            "Dark" => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
#pragma warning restore WPF0001
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            _loaded = await Task.Run(_engine.GetEngineOptions);
            var k = _loaded.NetEventMatchAnyKeywords ?? 0;
            CollectNetEvents = _loaded.CollectNetEvents == 1;
            InboundMulticast = (k & KeywordInboundMulticast) != 0;
            InboundBroadcast = (k & KeywordInboundBroadcast) != 0;
            CapabilityDrop = (k & KeywordCapabilityDrop) != 0;
            CapabilityAllow = (k & KeywordCapabilityAllow) != 0;
            ClassifyAllow = (k & KeywordClassifyAllow) != 0;
            PortScanningDrop = (k & KeywordPortScanningDrop) != 0;
            MonitorIpsecConnections = _loaded.MonitorIpsecConnections == 1;
            PacketQueueInbound = ((_loaded.PacketQueuing ?? 0) & 1) != 0;
            PacketQueueForward = ((_loaded.PacketQueuing ?? 0) & 2) != 0;
            TxnWatchdogTimeout = _loaded.TxnWatchdogTimeoutInMSec?.ToString() ?? string.Empty;
            RawOptions = $"COLLECT_NET_EVENTS={_loaded.CollectNetEvents?.ToString() ?? "n/a"}  NET_EVENT_MATCH_ANY_KEYWORDS=0x{k:X}  " +
                         $"MONITOR_IPSEC_CONNECTIONS={_loaded.MonitorIpsecConnections?.ToString() ?? "n/a"}  PACKET_QUEUING={_loaded.PacketQueuing?.ToString() ?? "n/a"}  " +
                         $"TXN_WATCHDOG_TIMEOUT_IN_MSEC={_loaded.TxnWatchdogTimeoutInMSec?.ToString() ?? "n/a"}";
        }
        catch (Exception ex)
        {
            _dialogs.Error("Engine options", ex);
        }
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        var keywords = (InboundMulticast ? KeywordInboundMulticast : 0)
                       | (InboundBroadcast ? KeywordInboundBroadcast : 0)
                       | (CapabilityDrop ? KeywordCapabilityDrop : 0)
                       | (CapabilityAllow ? KeywordCapabilityAllow : 0)
                       | (ClassifyAllow ? KeywordClassifyAllow : 0)
                       | (PortScanningDrop ? KeywordPortScanningDrop : 0);
        var queue = (PacketQueueInbound ? 1u : 0) | (PacketQueueForward ? 2u : 0);
        uint? watchdog = uint.TryParse(TxnWatchdogTimeout, out var w) ? w : null;

        var changes = new List<(WfpEngineOption Option, uint Value)>();
        void Add(WfpEngineOption option, uint? current, uint desired)
        {
            if (current != desired)
            {
                changes.Add((option, desired));
            }
        }

        Add(WfpEngineOption.CollectNetEvents, _loaded.CollectNetEvents, CollectNetEvents ? 1u : 0u);
        Add(WfpEngineOption.NetEventMatchAnyKeywords, _loaded.NetEventMatchAnyKeywords, keywords);
        Add(WfpEngineOption.MonitorIpsecConnections, _loaded.MonitorIpsecConnections, MonitorIpsecConnections ? 1u : 0u);
        Add(WfpEngineOption.PacketQueuing, _loaded.PacketQueuing, queue);
        if (watchdog is { } wd)
        {
            Add(WfpEngineOption.TxnWatchdogTimeoutInMSec, _loaded.TxnWatchdogTimeoutInMSec, wd);
        }

        if (changes.Count == 0)
        {
            _status.Set("No engine option changed.");
            return;
        }

        var text = string.Join("\n", changes.Select(c => $"{c.Option} = {c.Value}"));
        if (!_dialogs.Confirm("Apply engine options", $"Change these filter engine options? They persist across reboots.\n\n{text}"))
        {
            return;
        }

        var errors = new List<string>();
        await _status.RunAsync("Applying engine options", () => Task.Run(() =>
        {
            foreach (var (option, value) in changes)
            {
                try
                {
                    _engine.SetEngineOption(option, value);
                }
                catch (WfpException ex) when (ex.ErrorCode == WfpException.FWP_E_STILL_ON)
                {
                    errors.Add($"{option}: cannot be turned off while the IPsec ETW operational log is enabled.");
                }
                catch (WfpException ex)
                {
                    errors.Add($"{option}: {ex.Message}");
                }
            }
        }));

        await LoadAsync();
        if (errors.Count > 0)
        {
            _dialogs.Info("Engine options", "Some options were not applied:\n\n" + string.Join("\n", errors));
        }
        else
        {
            _status.Set("Engine options applied.");
        }
    }

    [RelayCommand]
    private void OpenDataFolder() => Process.Start(new ProcessStartInfo(DataFolder) { UseShellExecute = true });
}
