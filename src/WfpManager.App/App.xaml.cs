using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WfpManager.App.Services;
using WfpManager.App.ViewModels;
using WfpManager.Core.Interop;
using WfpManager.Core.Services;
using WfpManager.Core.Storage;

namespace WfpManager.App;

/// <summary>Composition root: generic host with dependency injection and file logging.</summary>
public partial class App : Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        // ThemeMode="System" has already merged the Fluent dictionaries; our styles are based on them.
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/WfpManager;component/Themes/Styles.xaml", UriKind.Relative) });

        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            MessageBox.Show("WFP Manager must run as administrator to access the Windows Filtering Platform and the Security event log.",
                "WFP Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var paths = new DataPaths();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
            DisableDefaults = true,
        });
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new FileLoggerProvider(paths.Logs));
        builder.Logging.SetMinimumLevel(LogLevel.Information);

        var services = builder.Services;
        services.AddSingleton(paths);
        services.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
        services.AddSingleton(_ => WfpEngine.Open("WFP Manager"));
        services.AddSingleton<BackupStore>();
        services.AddSingleton<SnapshotService>();
        services.AddSingleton<FilterToggleService>();
        services.AddSingleton<AuditService>();
        services.AddSingleton<StatusService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<WfpState>();
        services.AddSingleton<FiltersViewModel>();
        services.AddSingleton<DisabledViewModel>();
        services.AddSingleton<AuditViewModel>();
        services.AddSingleton<SnapshotsViewModel>();
        services.AddSingleton<NetEventsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        _host = builder.Build();
        var logger = _host.Services.GetRequiredService<ILogger<App>>();
        logger.LogInformation("Starting WFP Manager {Version}, data folder {Data}", typeof(App).Assembly.GetName().Version, paths.Root);

        MainWindow window;
        try
        {
            window = _host.Services.GetRequiredService<MainWindow>();
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Could not open the filter engine");
            MessageBox.Show($"Could not open a session to the Base Filtering Engine:\n\n{ex.Message}", "WFP Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        MainWindow = window;
        window.Show();

        var state = _host.Services.GetRequiredService<WfpState>();
        var status = _host.Services.GetRequiredService<StatusService>();
        try
        {
            await status.RunAsync("Reading the filtering engine", state.RefreshAsync);
            state.StartMonitoring();
            status.Set($"Loaded {state.Catalog.Snapshot.Filters.Count:N0} filters. Live change notifications are on.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(window, ex.Message, "WFP Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        _host.Services.GetRequiredService<DisabledViewModel>().Reload();
        await _host.Services.GetRequiredService<AuditViewModel>().LoadPolicyAsync();
        await _host.Services.GetRequiredService<SettingsViewModel>().LoadAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            _host.Services.GetService<WfpState>()?.Dispose();
            _host.Services.GetService<AuditService>()?.Dispose();
            _host.Dispose();
        }

        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _host?.Services.GetService<ILogger<App>>()?.LogError(e.Exception, "Unhandled UI exception");
        MessageBox.Show(e.Exception.Message, "WFP Manager - unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
