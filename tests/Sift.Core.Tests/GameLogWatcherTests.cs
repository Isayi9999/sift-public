using Microsoft.Extensions.Logging.Abstractions;
using Sift.Core.Interfaces;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class GameLogWatcherTests
{
    [Fact]
    public void ProcessLine_PairsClientSafeInstanceIdWithGeneratedArea()
    {
        var watcher = new GameLogWatcher(NullLogger<GameLogWatcher>.Instance);
        ZoneChangeEvent? zone = null;
        watcher.ZoneChanged += evt => zone = evt;

        ProcessLine(watcher, "2025/12/26 10:21:28 174177265 2caa1e50 [DEBUG Client 10872] Client-Safe Instance ID = 2597723785");
        ProcessLine(watcher, "2025/12/26 10:21:28 174177265 2caa22d9 [DEBUG Client 10872] Generating level 80 area \"MapSandspit\" with seed 912519648");

        Assert.NotNull(zone);
        Assert.Equal("MapSandspit", zone.AreaName);
        Assert.Equal(80, zone.AreaLevel);
        Assert.Equal(2_597_723_785, zone.InstanceId);
    }

    [Fact]
    public void ProcessLine_DetectsPlayerSlain()
    {
        var watcher = new GameLogWatcher(NullLogger<GameLogWatcher>.Instance);
        string? slainCharacter = null;
        watcher.PlayerSlain += name => slainCharacter = name;

        ProcessLine(watcher, "2026/05/21 22:09:43 485597968 3ef232c2 [INFO Client 37312] : DetlefvonKusen has been slain.");

        Assert.Equal("DetlefvonKusen", slainCharacter);
    }

    private static void ProcessLine(GameLogWatcher watcher, string line)
    {
        typeof(GameLogWatcher)
            .GetMethod("ProcessLine", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(watcher, [line]);
    }
}
