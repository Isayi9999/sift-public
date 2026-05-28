namespace Sift.Core.Interfaces;

public interface IUpdateNotificationService
{
    string CurrentVersion { get; }
    string? PendingVersion { get; }
    bool IsUpdateReady { get; }
    void RestartToUpdate();
}
