using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace Sift.App.Services;

public class UpdateService
{
    private readonly UpdateManager _updateManager;
    private readonly ILogger<UpdateService> _logger;
    private UpdateInfo? _updateInfo;

    public bool IsUpdateReady => _updateInfo is not null;
    public string? PendingVersion => _updateInfo?.TargetFullRelease?.Version?.ToString();
    public string CurrentVersion => _updateManager.CurrentVersion?.ToString() ?? "dev";
    public bool IsInstalled => _updateManager.IsInstalled;

    public UpdateService(ILogger<UpdateService> logger)
    {
        _logger = logger;
        _updateManager = new UpdateManager(
            new GithubSource("https://github.com/Isayi9999/sift-public", null, false));
    }

    public async Task StartPeriodicCheckAsync(Action onUpdateReady, CancellationToken ct)
    {
        await CheckAndDownloadAsync();
        if (IsUpdateReady)
        {
            onUpdateReady();
            return;
        }

        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested && !IsUpdateReady)
            {
                await Task.Delay(TimeSpan.FromMinutes(5), ct);
                await CheckAndDownloadAsync();
                if (IsUpdateReady)
                    onUpdateReady();
            }
        }, ct);
    }

    private async Task CheckAndDownloadAsync()
    {
        try
        {
            if (!_updateManager.IsInstalled)
            {
                _logger.LogDebug("App is not installed via Velopack, skipping update check");
                return;
            }

            _logger.LogInformation("Checking for updates...");
            var newVersion = await _updateManager.CheckForUpdatesAsync();

            if (newVersion is null)
            {
                _logger.LogInformation("No update available");
                return;
            }

            _logger.LogInformation("Update available: {Version}", newVersion.TargetFullRelease.Version);
            await _updateManager.DownloadUpdatesAsync(newVersion);
            _updateInfo = newVersion;
            _logger.LogInformation("Update downloaded and ready: {Version}", PendingVersion);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Update check failed");
        }
    }

    public void ApplyAndRestart()
    {
        if (_updateInfo is null) return;

        try
        {
            _logger.LogInformation("Applying update and restarting...");
            _updateManager.ApplyUpdatesAndRestart(_updateInfo.TargetFullRelease);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to apply update and restart");
        }
    }

    public void ApplyOnExit()
    {
        if (_updateInfo is null) return;

        try
        {
            _logger.LogInformation("Queuing update to apply on exit...");
            _updateManager.WaitExitThenApplyUpdates(_updateInfo.TargetFullRelease);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to queue update for exit");
        }
    }
}
