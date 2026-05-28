using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Sift.Core.Interfaces;

namespace Sift.Core.Services;

public partial class GameLogWatcher : IGameLogWatcher
{
    private readonly ILogger<GameLogWatcher> _logger;
    private CancellationTokenSource? _cts;
    private Task? _watchTask;
    private long _pendingClientSafeInstanceId;

    [GeneratedRegex(@"\[DEBUG Client \d+\] Generating level (\d+) area ""([^""]+)"" with seed \d+")]
    private static partial Regex ZoneChangePattern();

    [GeneratedRegex(@"\[DEBUG Client \d+\] Client-Safe Instance ID = (\d+)")]
    private static partial Regex ClientSafeInstancePattern();

    [GeneratedRegex(@"\[INFO Client \d+\] : (.+) has been slain")]
    private static partial Regex PlayerSlainPattern();

    public bool IsWatching => _cts is not null && !_cts.IsCancellationRequested;
    public string? LogFilePath { get; private set; }
    public event Action<ZoneChangeEvent>? ZoneChanged;
    public event Action<string>? PlayerSlain;

    public GameLogWatcher(ILogger<GameLogWatcher> logger)
    {
        _logger = logger;
    }

    public void Start(string logFilePath)
    {
        Stop();

        if (!File.Exists(logFilePath))
        {
            _logger.LogWarning("Client.txt not found at {Path}", logFilePath);
            return;
        }

        LogFilePath = logFilePath;
        _cts = new CancellationTokenSource();
        _watchTask = TailLoopAsync(logFilePath, _cts.Token);
        _logger.LogInformation("Game log watcher started: {Path}", logFilePath);
    }

    public void Stop()
    {
        if (_cts is null) return;
        _cts.Cancel();
        _cts.Dispose();
        _cts = null;
        _watchTask = null;
        LogFilePath = null;
        _logger.LogInformation("Game log watcher stopped");
    }

    private async Task TailLoopAsync(string path, CancellationToken ct)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(0, SeekOrigin.End);
            using var reader = new StreamReader(stream);

            while (!ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(ct);
                if (line is not null)
                {
                    ProcessLine(line);
                }
                else
                {
                    await Task.Delay(500, ct);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Game log watcher error");
        }
    }

    private void ProcessLine(string line)
    {
        var instanceMatch = ClientSafeInstancePattern().Match(line);
        if (instanceMatch.Success)
        {
            if (long.TryParse(instanceMatch.Groups[1].Value, out var instanceId))
                _pendingClientSafeInstanceId = instanceId;
            return;
        }

        var zoneMatch = ZoneChangePattern().Match(line);
        if (zoneMatch.Success)
        {
            var level = int.Parse(zoneMatch.Groups[1].Value);
            var area = zoneMatch.Groups[2].Value;
            var instanceId = _pendingClientSafeInstanceId;
            _pendingClientSafeInstanceId = 0;

            _logger.LogInformation("Zone change detected: {Area} (level {Level}, instance {InstanceId})", area, level, instanceId);
            ZoneChanged?.Invoke(new ZoneChangeEvent(area, level, DateTimeOffset.UtcNow, instanceId));
            return;
        }

        var deathMatch = PlayerSlainPattern().Match(line);
        if (deathMatch.Success)
        {
            var name = deathMatch.Groups[1].Value;
            _logger.LogInformation("Player slain detected: {Name}", name);
            PlayerSlain?.Invoke(name);
        }
    }

    public static string? DetectLogPath()
    {
        string[] candidates =
        [
            @"C:\Program Files (x86)\Grinding Gear Games\Path of Exile 2\logs\Client.txt",
            @"C:\Program Files\Grinding Gear Games\Path of Exile 2\logs\Client.txt",
            @"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\logs\Client.txt",
            @"C:\Program Files\Steam\steamapps\common\Path of Exile 2\logs\Client.txt",
        ];

        return candidates.FirstOrDefault(File.Exists);
    }

    public void Dispose()
    {
        Stop();
    }
}
