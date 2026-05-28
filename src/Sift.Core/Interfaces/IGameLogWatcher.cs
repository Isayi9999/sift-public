namespace Sift.Core.Interfaces;

public record ZoneChangeEvent(string AreaName, int AreaLevel, DateTimeOffset Timestamp, long InstanceId = 0);

public interface IGameLogWatcher : IDisposable
{
    bool IsWatching { get; }
    string? LogFilePath { get; }
    event Action<ZoneChangeEvent>? ZoneChanged;
    event Action<string>? PlayerSlain;
    void Start(string logFilePath);
    void Stop();
}
