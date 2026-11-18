using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace WfpManager.App.Services;

/// <summary>Status bar text and a busy indicator shared by all pages.</summary>
public sealed partial class StatusService(ILogger<StatusService> logger) : ObservableObject
{
    private int _busy;

    [ObservableProperty]
    public partial string Message { get; set; } = "Ready";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>Runs <paramref name="work"/> with the busy indicator; errors are logged, reported and rethrown.</summary>
    public async Task RunAsync(string message, Func<Task> work)
    {
        Message = message;
        IsBusy = ++_busy > 0;
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{Operation} failed", message);
            Message = $"{message} failed: {ex.Message}";
            throw;
        }
        finally
        {
            IsBusy = --_busy > 0;
        }
    }

    public void Set(string message)
    {
        logger.LogInformation("{Status}", message);
        Message = message;
    }
}
