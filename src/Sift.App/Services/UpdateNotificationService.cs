using Sift.Core.Interfaces;

namespace Sift.App.Services;

public class UpdateNotificationService : IUpdateNotificationService
{
    private readonly UpdateService _updateService;

    public string CurrentVersion => _updateService.CurrentVersion;
    public string? PendingVersion => _updateService.PendingVersion;
    public bool IsUpdateReady => _updateService.IsUpdateReady;

    public UpdateNotificationService(UpdateService updateService)
    {
        _updateService = updateService;
    }

    public void RestartToUpdate() => _updateService.ApplyAndRestart();
}
