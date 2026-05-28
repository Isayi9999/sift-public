using System.Reflection;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Sift.Core.Tests;

public class XpTrackingServiceTests
{
    private class MockCharacterApiClient : ICharacterApiClient
    {
        public CharacterDetail NextResponse { get; set; } = new("TestChar", "Witch", 85, 1_000_000, "Standard", false);
        public bool ShouldThrow { get; set; }

        public Task<IReadOnlyList<CharacterSummary>> GetCharactersAsync(CancellationToken ct = default)
        {
            return Task.FromResult<IReadOnlyList<CharacterSummary>>(
                [new CharacterSummary(NextResponse.Name, NextResponse.Class, NextResponse.Level, NextResponse.Experience, NextResponse.League)]);
        }

        public Task<CharacterDetail> GetCharacterAsync(string name, CancellationToken ct = default)
        {
            if (ShouldThrow) throw new HttpRequestException("API unavailable");
            return Task.FromResult(NextResponse);
        }
    }

    private class MockGameLogWatcher : IGameLogWatcher
    {
        public bool IsWatching => false;
        public string? LogFilePath => null;
        public event Action<ZoneChangeEvent>? ZoneChanged;
        public event Action<string>? PlayerSlain;
        public void Start(string logFilePath) { }
        public void Stop() { }
        public void Dispose() { }
        public void SimulateZoneChange(string area, int level, long instanceId = 0) =>
            ZoneChanged?.Invoke(new ZoneChangeEvent(area, level, DateTimeOffset.UtcNow, instanceId));
        public void SimulatePlayerSlain(string name) =>
            PlayerSlain?.Invoke(name);
    }

    private class MockGameMemoryReader : IGameMemoryReader
    {
        public bool IsConnected { get; set; }
        public GameXpReading? NextReading { get; set; }
        public GameAreaData? NextAreaData { get; set; }
        public GameMapCompletionReading? NextMapCompletion { get; set; }
        public IReadOnlyList<GameMapMod>? NextMapMods { get; set; }
        public IReadOnlyList<GameInventoryItem>? NextInventoryItems { get; set; }
        public Queue<IReadOnlyList<GameInventoryItem>?> InventoryReadResults { get; } = [];
        public bool ConnectResult { get; set; }
        public int InventoryReadCount { get; private set; }

        public GameXpReading? ReadXpData() => NextReading;
        public GameAreaData? ReadAreaData() => NextAreaData;
        public GameMapCompletionReading? ReadMapCompletion() => NextMapCompletion;
        public IReadOnlyList<GameMapMod>? ReadMapMods() => NextMapMods;
        public IReadOnlyList<GameInventoryItem>? ReadCachedInventoryItems() => NextInventoryItems;
        public IReadOnlyList<GameInventoryItem>? ReadInventoryItems()
        {
            InventoryReadCount++;
            return InventoryReadResults.Count > 0
                ? InventoryReadResults.Dequeue()
                : NextInventoryItems;
        }
        public Task<bool> TryConnectAsync()
        {
            IsConnected = ConnectResult;
            return Task.FromResult(ConnectResult);
        }
        public void Disconnect() => IsConnected = false;
        public void InvalidatePlayerCache() { }
        public void Dispose() { }
    }

    private class MockXpRepository : IXpTrackingRepository
    {
        public int SessionsCreated { get; private set; }
        public int SessionsClosed { get; private set; }
        public List<string?> SessionLabels { get; } = [];
        public List<(int SessionId, string? Label)> UpdatedSessionLabels { get; } = [];
        public List<(int SessionId, long Xp, int Level, string? Zone)> Snapshots { get; } = [];
        public List<(int SessionId, int Level)> LevelUps { get; } = [];
        public List<(int SessionId, string ZoneName, int AreaLevel, long EntryXp)> ZoneVisitsOpened { get; } = [];
        public List<long> ZoneVisitInstanceIds { get; } = [];
        public List<(int ZoneVisitId, long ExitXp, int Deaths)> ZoneVisitsClosed { get; } = [];
        public List<(int ZoneVisitId, DateTimeOffset CompletedAt)> ZoneVisitsCompleted { get; } = [];
        private int _nextZoneVisitId;

        public Task<int> CreateSessionAsync(string characterName, string league, int startLevel, long startXp, DateTimeOffset startedAt, string? label = null, CancellationToken ct = default)
        {
            SessionsCreated++;
            SessionLabels.Add(label);
            return Task.FromResult(SessionsCreated);
        }

        public Task UpdateSessionLabelAsync(int sessionId, string? label, CancellationToken ct = default)
        {
            UpdatedSessionLabels.Add((sessionId, label));
            return Task.CompletedTask;
        }

        public Task CloseSessionAsync(int sessionId, int endLevel, long endXp, int deaths, DateTimeOffset endedAt, CancellationToken ct = default)
        {
            SessionsClosed++;
            return Task.CompletedTask;
        }

        public Task AddSnapshotAsync(int sessionId, long experience, int level, string? zone, DateTimeOffset timestamp, CancellationToken ct = default)
        {
            Snapshots.Add((sessionId, experience, level, zone));
            return Task.CompletedTask;
        }

        public Task AddLevelUpAsync(int sessionId, int level, long experience, DateTimeOffset timestamp, CancellationToken ct = default)
        {
            LevelUps.Add((sessionId, level));
            return Task.CompletedTask;
        }

        public Task<int> OpenZoneVisitAsync(int sessionId, string zoneName, int areaLevel, int playerLevel, long entryXp, long instanceId, DateTimeOffset enteredAt, CancellationToken ct = default)
        {
            _nextZoneVisitId++;
            ZoneVisitsOpened.Add((sessionId, zoneName, areaLevel, entryXp));
            ZoneVisitInstanceIds.Add(instanceId);
            return Task.FromResult(_nextZoneVisitId);
        }

        public Task CloseZoneVisitAsync(int zoneVisitId, long exitXp, int deaths, DateTimeOffset exitedAt, CancellationToken ct = default)
        {
            ZoneVisitsClosed.Add((zoneVisitId, exitXp, deaths));
            return Task.CompletedTask;
        }

        public Task MarkZoneVisitCompletedAsync(int zoneVisitId, DateTimeOffset completedAt, CancellationToken ct = default)
        {
            ZoneVisitsCompleted.Add((zoneVisitId, completedAt));
            return Task.CompletedTask;
        }

        public Task UpdateZoneVisitInstanceIdAsync(int zoneVisitId, long instanceId, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task DeleteZoneVisitsByInstanceAsync(string characterName, long instanceId, DateTimeOffset firstEnteredAt, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<ZoneXpSummary>> GetTopZonesByXpRateAsync(int sessionId, int limit = 10, CancellationToken ct = default)
        {
            return Task.FromResult<IReadOnlyList<ZoneXpSummary>>([]);
        }

        public Task<IReadOnlyList<SessionSummary>> GetSessionHistoryAsync(string characterName, int limit = 20, CancellationToken ct = default)
        {
            return Task.FromResult<IReadOnlyList<SessionSummary>>([]);
        }

        public Task<IReadOnlyList<ZoneXpSummary>> GetAllTimeZoneStatsAsync(string characterName, int limit = 15, CancellationToken ct = default)
        {
            return Task.FromResult<IReadOnlyList<ZoneXpSummary>>([]);
        }

        public List<(int ZoneVisitId, IReadOnlyList<GameMapMod> Mods)> StoredMapMods { get; } = [];
        public List<(int ZoneVisitId, IReadOnlyList<GameInventoryDelta> Deltas)> StoredCurrencyDeltas { get; } = [];
        public List<UnknownInventoryItemHit> UnknownInventoryHits { get; } = [];
        public IReadOnlyList<UnknownInventoryItemObservation> UnknownInventoryResults { get; set; } = [];

        public Task AddZoneMapModsAsync(int zoneVisitId, IReadOnlyList<GameMapMod> mods, CancellationToken ct = default)
        {
            StoredMapMods.Add((zoneVisitId, mods));
            return Task.CompletedTask;
        }

        public Task AddZoneCurrencyDeltasAsync(int zoneVisitId, IReadOnlyList<GameInventoryDelta> deltas, CancellationToken ct = default)
        {
            StoredCurrencyDeltas.Add((zoneVisitId, deltas));
            return Task.CompletedTask;
        }

        public Task AddUnknownInventoryItemsAsync(IReadOnlyList<UnknownInventoryItemHit> hits, CancellationToken ct = default)
        {
            UnknownInventoryHits.AddRange(hits);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ModEffectiveness>> GetModEffectivenessAsync(string characterName, int limit = 20, CancellationToken ct = default)
        {
            return Task.FromResult<IReadOnlyList<ModEffectiveness>>([]);
        }

        public Task<IReadOnlyList<MapTierEntry>> GetMapTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<MapTierEntry>>([]);

        public Task<IReadOnlyList<LevelTierEntry>> GetLevelTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<LevelTierEntry>>([]);

        public Task<IReadOnlyList<ModTierEntry>> GetModTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<ModTierEntry>>([]);

        public Task<IReadOnlyList<int>> GetAvailableDeltasAsync(string characterName, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<int>>([]);

        public Task<Dictionary<string, IReadOnlyList<ZoneVisitMods>>> GetZoneVisitModsAsync(string characterName, CancellationToken ct = default)
            => Task.FromResult(new Dictionary<string, IReadOnlyList<ZoneVisitMods>>());

        public Task<IReadOnlyList<MapRunSummary>> GetMapRunsAsync(string characterName, int limit = 50, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<MapRunSummary>>([]);

        public Task<IReadOnlyList<SessionLootSummary>> GetSessionLootAsync(string characterName, int limit = 30, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<SessionLootSummary>>([]);

        public Task<IReadOnlyList<UnknownInventoryItemObservation>> GetUnknownInventoryItemsAsync(string? characterName = null, int limit = 100, CancellationToken ct = default)
            => Task.FromResult(UnknownInventoryResults);

        public Task ClearUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private static XpTrackingService CreateService(
        MockCharacterApiClient? api = null,
        MockXpRepository? repo = null,
        MockGameLogWatcher? logWatcher = null,
        MockGameMemoryReader? memReader = null)
    {
        return new XpTrackingService(
            api ?? new MockCharacterApiClient(),
            repo ?? new MockXpRepository(),
            logWatcher ?? new MockGameLogWatcher(),
            memReader ?? new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) },
            NullLogger<XpTrackingService>.Instance);
    }

    [Fact]
    public async Task GetUnknownInventoryItems_FiltersIdsThatAreNowMapped()
    {
        var now = DateTimeOffset.UtcNow;
        var repo = new MockXpRepository
        {
            UnknownInventoryResults =
            [
                new UnknownInventoryItemObservation(1, "TestChar", "Standard", "P3_4", 55, "RuneColdGreater", "RuneColdGreater", 1, -1, -1, 3, now, now),
                new UnknownInventoryItemObservation(2, "TestChar", "Standard", "P3_4", 55, "CurrencySeasonStartThing", "CurrencySeasonStartThing", 1, -1, -1, 3, now, now)
            ]
        };
        var svc = CreateService(repo: repo);

        var items = await svc.GetUnknownInventoryItemsAsync("TestChar");

        var item = Assert.Single(items);
        Assert.Equal("CurrencySeasonStartThing", item.ItemId);
    }

    [Fact]
    public async Task StartTracking_SetsInitialState()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_291_270_350, "Standard", false)
        };
        var repo = new MockXpRepository();
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_291_270_350, 85) };
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");

        Assert.True(svc.IsTracking);
        Assert.Equal("TestChar", svc.ActiveCharacter);
        Assert.NotNull(svc.CurrentSession);
        Assert.Equal(85, svc.CurrentSession!.Level);
        Assert.Equal(1_291_270_350, svc.CurrentSession.CurrentXp);
        Assert.Equal(0, svc.CurrentSession.Deaths);
        Assert.Equal(1, repo.SessionsCreated);
        Assert.Single(repo.Snapshots);
    }

    [Fact]
    public async Task StartTracking_StoresSessionLabel()
    {
        var repo = new MockXpRepository();
        var svc = CreateService(repo: repo);

        await svc.StartTrackingAsync("TestChar", "item rarity tests");

        Assert.Equal("item rarity tests", svc.CurrentSessionLabel);
        Assert.Equal("item rarity tests", svc.CurrentSession!.SessionLabel);
        Assert.Equal("item rarity tests", Assert.Single(repo.SessionLabels));
    }

    [Fact]
    public async Task SetCurrentSessionLabel_UpdatesActiveSession()
    {
        var repo = new MockXpRepository();
        var svc = CreateService(repo: repo);
        await svc.StartTrackingAsync("TestChar");

        await svc.SetCurrentSessionLabelAsync("  item rarity tests  ");

        Assert.Equal("item rarity tests", svc.CurrentSessionLabel);
        Assert.Equal("item rarity tests", svc.CurrentSession!.SessionLabel);
        var update = Assert.Single(repo.UpdatedSessionLabels);
        Assert.Equal(1, update.SessionId);
        Assert.Equal("item rarity tests", update.Label);
    }

    [Fact]
    public async Task RenameSession_UpdatesRequestedSession()
    {
        var repo = new MockXpRepository();
        var svc = CreateService(repo: repo);
        await svc.StartTrackingAsync("TestChar");

        await svc.RenameSessionAsync(99, "history rename");

        var update = Assert.Single(repo.UpdatedSessionLabels);
        Assert.Equal(99, update.SessionId);
        Assert.Equal("history rename", update.Label);
        Assert.Null(svc.CurrentSession!.SessionLabel);
    }

    [Fact]
    public async Task StartNewSession_ClosesCurrentAndStartsNamedSession()
    {
        var repo = new MockXpRepository();
        var svc = CreateService(repo: repo);
        await svc.StartTrackingAsync("TestChar", "baseline");

        await svc.StartNewSessionAsync("item rarity tests");

        Assert.True(svc.IsTracking);
        Assert.Equal("TestChar", svc.ActiveCharacter);
        Assert.Equal(2, repo.SessionsCreated);
        Assert.Equal(1, repo.SessionsClosed);
        Assert.Equal("baseline", repo.SessionLabels[0]);
        Assert.Equal("item rarity tests", repo.SessionLabels[1]);
        Assert.Equal("item rarity tests", svc.CurrentSession!.SessionLabel);
    }

    [Fact]
    public async Task StopTracking_ClosesSession()
    {
        var repo = new MockXpRepository();
        var svc = CreateService(repo: repo);

        await svc.StartTrackingAsync("TestChar");
        svc.StopTracking();

        Assert.False(svc.IsTracking);
        Assert.Null(svc.ActiveCharacter);
        Assert.Equal(1, repo.SessionsClosed);
    }

    [Fact]
    public async Task PollOnce_XpGain_UpdatesSession()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_291_270_350, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_291_270_350, 85) };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        mem.NextReading = new GameXpReading(1_291_370_350, 85);

        XpSessionState? updatedState = null;
        svc.SessionUpdated += s => updatedState = s;

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.NotNull(updatedState);
        Assert.Equal(1_291_370_350, updatedState!.CurrentXp);
        Assert.Equal(100_000, updatedState.XpGainedThisSession);
        Assert.Equal(0, updatedState.Deaths);
    }

    [Fact]
    public async Task PollOnce_XpLoss_DetectsDeath()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_291_270_350, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_291_270_350, 85) };
        var logWatcher = new MockGameLogWatcher();
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase
        logWatcher.SimulateZoneChange("Dried Lake", 68);

        var xpLost = (long)(Poe2XpTable.GetXpToNextLevel(85) * 0.10);
        mem.NextReading = new GameXpReading(1_291_270_350 - xpLost, 85);

        ActivityEvent? deathEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.Death) deathEvent = e; };

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.NotNull(deathEvent);
        Assert.IsType<ActivityEvent.Death>(deathEvent);
        Assert.Equal(xpLost, ((ActivityEvent.Death)deathEvent!).XpLost);
        Assert.Equal(1, svc.CurrentSession!.Deaths);
    }

    [Fact]
    public async Task PollOnce_XpLossInTown_DoesNotDetectDeath()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 15, 200_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(200_000, 15) };
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, logWatcher: logWatcher, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);

        logWatcher.SimulateZoneChange("G1_town", 15);

        ActivityEvent? deathEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.Death) deathEvent = e; };

        mem.NextReading = new GameXpReading(73_900, 15);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Null(deathEvent);
        Assert.Equal(0, svc.CurrentSession!.Deaths);
        Assert.Equal(0, svc.CurrentSession.XpGainedThisSession);
    }

    [Fact]
    public async Task PollOnce_XpLossWithLowerLevel_DoesNotDetectDeath()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_291_270_350, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_291_270_350, 85) };
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, logWatcher: logWatcher, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);

        logWatcher.SimulateZoneChange("Dried Lake", 68);

        ActivityEvent? deathEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.Death) deathEvent = e; };

        mem.NextReading = new GameXpReading(200_000, 15);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Null(deathEvent);
        Assert.Equal(0, svc.CurrentSession!.Deaths);
        Assert.Equal(0, svc.CurrentSession.XpGainedThisSession);
        Assert.Equal(85, svc.CurrentSession.Level);
        Assert.Equal(1_291_270_350, svc.CurrentSession.CurrentXp);
    }

    [Fact]
    public async Task PollOnce_LevelUp_DetectsLevelChange()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_291_270_350, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_291_270_350, 85) };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        mem.NextReading = new GameXpReading(1_400_795_257, 86);

        ActivityEvent? levelEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.LevelUp) levelEvent = e; };

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.NotNull(levelEvent);
        var lu = Assert.IsType<ActivityEvent.LevelUp>(levelEvent);
        Assert.Equal(86, lu.NewLevel);
        Assert.Single(repo.LevelUps);
        Assert.Equal(86, repo.LevelUps[0].Level);
    }

    [Fact]
    public async Task PollOnce_LevelJumpInTown_DoesNotEmitLevelUp()
    {
        var level35Xp = Poe2XpTable.GetXpForLevel(35);
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 35, level35Xp, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(level35Xp, 35) };
        var logWatcher = new MockGameLogWatcher();
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        logWatcher.SimulateZoneChange("G1_town", 15);

        ActivityEvent? levelEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.LevelUp) levelEvent = e; };

        mem.NextReading = new GameXpReading(Poe2XpTable.GetXpForLevel(40), 40);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Null(levelEvent);
        Assert.Empty(repo.LevelUps);
        Assert.Equal(35, svc.CurrentSession!.Level);
        Assert.Equal(level35Xp, svc.CurrentSession.CurrentXp);
    }

    [Fact]
    public async Task PollOnce_MultiLevelJump_DoesNotEmitLevelUp()
    {
        var level35Xp = Poe2XpTable.GetXpForLevel(35);
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 35, level35Xp, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(level35Xp, 35) };
        var logWatcher = new MockGameLogWatcher();
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        logWatcher.SimulateZoneChange("G3_7", 35);

        ActivityEvent? levelEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.LevelUp) levelEvent = e; };

        mem.NextReading = new GameXpReading(Poe2XpTable.GetXpForLevel(40), 40);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Null(levelEvent);
        Assert.Empty(repo.LevelUps);
        Assert.Equal(35, svc.CurrentSession!.Level);
        Assert.Equal(level35Xp, svc.CurrentSession.CurrentXp);
    }

    [Fact]
    public async Task StartTracking_EmitsSessionStartEvent()
    {
        var svc = CreateService();

        ActivityEvent? startEvent = null;
        svc.ActivityOccurred += e => startEvent = e;

        await svc.StartTrackingAsync("TestChar");

        Assert.NotNull(startEvent);
        var ss = Assert.IsType<ActivityEvent.SessionStart>(startEvent);
        Assert.Equal("TestChar", ss.CharacterName);
    }

    [Fact]
    public async Task StopTracking_EmitsSessionEndEvent()
    {
        var svc = CreateService();

        await svc.StartTrackingAsync("TestChar");

        ActivityEvent? endEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.SessionEnd) endEvent = e; };

        svc.StopTracking();

        Assert.NotNull(endEvent);
        Assert.IsType<ActivityEvent.SessionEnd>(endEvent);
    }

    [Fact]
    public async Task Events_AccumulatesAllEvents()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_291_270_350, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_291_270_350, 85) };
        var svc = CreateService(api, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        Assert.Single(svc.Events);

        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase
        Assert.Single(svc.Events); // rebase poll doesn't create events

        mem.NextReading = new GameXpReading(1_400_795_257, 86);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Equal(2, svc.Events.Count);
        Assert.IsType<ActivityEvent.SessionStart>(svc.Events[0]);
        Assert.IsType<ActivityEvent.LevelUp>(svc.Events[1]);
    }

    [Fact]
    public async Task PercentToNextLevel_CalculatedCorrectly()
    {
        var levelXp = Poe2XpTable.GetXpForLevel(85);
        var nextLevelXp = Poe2XpTable.GetXpForLevel(86);
        var midpoint = levelXp + (nextLevelXp - levelXp) / 2;

        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, midpoint, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(midpoint, 85) };
        var svc = CreateService(api, memReader: mem);

        await svc.StartTrackingAsync("TestChar");

        Assert.InRange(svc.CurrentSession!.PercentToNextLevel, 49.0, 51.0);
    }

    [Fact]
    public async Task StartTracking_Twice_StopsFirst()
    {
        var repo = new MockXpRepository();
        var svc = CreateService(repo: repo);

        await svc.StartTrackingAsync("Char1");
        await svc.StartTrackingAsync("Char2");

        Assert.Equal("Char2", svc.ActiveCharacter);
        Assert.Equal(1, repo.SessionsClosed);
        Assert.Equal(2, repo.SessionsCreated);
    }

    [Fact]
    public async Task XpPerHour_CalculatedFromMultiplePolls()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");

        mem.NextReading = new GameXpReading(1_100_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        mem.NextReading = new GameXpReading(1_200_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentSession!.XpPerHour > 0, "XP/hr should be positive after gaining XP");
    }

    [Fact]
    public async Task XpPerHour_ExcludesDeathXpLoss()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        mem.NextReading = new GameXpReading(1_100_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        mem.NextReading = new GameXpReading(1_000_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        mem.NextReading = new GameXpReading(1_050_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentSession!.XpPerHour > 0,
            "XP/hr should still be positive after death recovery");
        Assert.Equal(50_000, svc.CurrentSession.XpGainedThisSession);
    }

    [Fact]
    public async Task SessionXpGained_PersistsAcrossPruning()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        for (var i = 1; i <= 20; i++)
        {
            mem.NextReading = new GameXpReading(1_000_000 + i * 50_000, 85);
            await svc.PollOnceAsync(CancellationToken.None);
        }

        Assert.Equal(1_000_000, svc.CurrentSession!.XpGainedThisSession);
    }

    [Fact]
    public async Task XpPerHour_ExcludesZeroDeltaPeriods()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");

        mem.NextReading = new GameXpReading(1_100_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);
        var xpHrAfterGain = svc.CurrentSession!.XpPerHour;

        mem.NextReading = new GameXpReading(1_100_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);
        var xpHrAfterIdle = svc.CurrentSession!.XpPerHour;

        Assert.Equal(xpHrAfterGain, xpHrAfterIdle);
    }

    // --- New tests for memory reader integration ---

    [Fact]
    public async Task PollOnce_MemoryReaderReturnsNull_SkipsUpdate()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var svc = CreateService(api, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        var initialSession = svc.CurrentSession;

        mem.NextReading = null;
        var updated = false;
        svc.SessionUpdated += _ => updated = true;

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.False(updated);
        Assert.Equal(initialSession!.CurrentXp, svc.CurrentSession!.CurrentXp);
    }

    [Fact]
    public async Task PollOnce_XpZeroWhenPreviousPositive_NoFalseDeath()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var svc = CreateService(api, memReader: mem);

        await svc.StartTrackingAsync("TestChar");

        mem.NextReading = new GameXpReading(0, 85);

        var deathFired = false;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.Death) deathFired = true; };

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.False(deathFired);
        Assert.Equal(0, svc.CurrentSession!.Deaths);
    }

    [Fact]
    public async Task PollOnce_HighXpValue_HandledCorrectly()
    {
        var highXp = 3_111_280_300L;
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 96, highXp, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(highXp, 96) };
        var svc = CreateService(api, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        Assert.Equal(highXp, svc.CurrentSession!.CurrentXp);

        mem.NextReading = new GameXpReading(highXp + 500_000, 96);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Equal(highXp + 500_000, svc.CurrentSession!.CurrentXp);
        Assert.Equal(500_000, svc.CurrentSession.XpGainedThisSession);
    }

    [Fact]
    public async Task StartTracking_ApiFailure_FallsBackToMemoryReader()
    {
        var api = new MockCharacterApiClient { ShouldThrow = true };
        var mem = new MockGameMemoryReader
        {
            IsConnected = false,
            ConnectResult = true,
            NextReading = new GameXpReading(2_500_000_000, 97)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");

        Assert.True(svc.IsTracking);
        Assert.Equal("TestChar", svc.ActiveCharacter);
        Assert.Equal(2_500_000_000, svc.CurrentSession!.CurrentXp);
        Assert.Equal(97, svc.CurrentSession.Level);
    }

    [Fact]
    public async Task PollOnce_SnapshotThrottling_OnlyWritesOnXpChangeOrInterval()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        var snapshotsAfterStart = repo.Snapshots.Count;

        // Same XP — should NOT write snapshot (within 60s)
        mem.NextReading = new GameXpReading(1_000_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);
        Assert.Equal(snapshotsAfterStart, repo.Snapshots.Count);

        // XP changed — should write snapshot
        mem.NextReading = new GameXpReading(1_050_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);
        Assert.Equal(snapshotsAfterStart + 1, repo.Snapshots.Count);
    }

    [Fact]
    public async Task IsGameConnected_ReflectsMemoryReaderState()
    {
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var svc = CreateService(memReader: mem);

        Assert.True(svc.IsGameConnected);

        mem.IsConnected = false;
        Assert.False(svc.IsGameConnected);
    }

    // --- Zone tracking tests ---

    [Fact]
    public async Task ZoneChange_OpensZoneVisitInRepository()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        logWatcher.SimulateZoneChange("Dried Lake", 68);



        Assert.Single(repo.ZoneVisitsOpened);
        Assert.Equal("Dried Lake", repo.ZoneVisitsOpened[0].ZoneName);
        Assert.Equal(68, repo.ZoneVisitsOpened[0].AreaLevel);
        Assert.Equal("Dried Lake", svc.CurrentZone);
    }

    [Fact]
    public async Task ZoneChange_ClosesPreviousZoneVisit()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        logWatcher.SimulateZoneChange("Dried Lake", 68);


        // Gain XP in Dried Lake
        mem.NextReading = new GameXpReading(1_100_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        logWatcher.SimulateZoneChange("The Ravaged Square", 72);


        Assert.Equal(2, repo.ZoneVisitsOpened.Count);
        Assert.Single(repo.ZoneVisitsClosed);
        Assert.Equal(1_100_000, repo.ZoneVisitsClosed[0].ExitXp);
    }

    [Fact]
    public async Task ZoneChange_EventCarriesXpGainedInPreviousZone()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        logWatcher.SimulateZoneChange("Dried Lake", 68);


        mem.NextReading = new GameXpReading(1_200_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        ActivityEvent? zoneEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.ZoneChange) zoneEvent = e; };

        logWatcher.SimulateZoneChange("The Ravaged Square", 72);


        Assert.NotNull(zoneEvent);
        var zc = Assert.IsType<ActivityEvent.ZoneChange>(zoneEvent);
        Assert.Equal("The Ravaged Square", zc.ZoneName);
        Assert.Equal("Dried Lake", zc.PreviousZone);
        Assert.Equal(200_000, zc.XpGainedInPreviousZone);
    }

    [Fact]
    public async Task Death_IncrementsZoneDeaths()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        logWatcher.SimulateZoneChange("Dried Lake", 68);


        // Die in zone
        mem.NextReading = new GameXpReading(900_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        // Leave zone
        logWatcher.SimulateZoneChange("Town", 1);


        Assert.Single(repo.ZoneVisitsClosed);
        Assert.Equal(1, repo.ZoneVisitsClosed[0].Deaths);
    }

    [Fact]
    public async Task Snapshot_TaggedWithCurrentZone()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        logWatcher.SimulateZoneChange("Dried Lake", 68);


        mem.NextReading = new GameXpReading(1_050_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        var zoneSnapshots = repo.Snapshots.Where(s => s.Zone == "Dried Lake").ToList();
        Assert.NotEmpty(zoneSnapshots);
    }

    [Fact]
    public async Task StopTracking_ClosesCurrentZoneVisit()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var repo = new MockXpRepository();
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        logWatcher.SimulateZoneChange("Dried Lake", 68);


        svc.StopTracking();


        Assert.Single(repo.ZoneVisitsClosed);
    }

    [Fact]
    public async Task Death_EventTaggedWithCurrentZone()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, logWatcher: logWatcher, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // consume first-reading rebase

        logWatcher.SimulateZoneChange("Dried Lake", 68);


        mem.NextReading = new GameXpReading(900_000, 85);

        ActivityEvent? deathEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.Death) deathEvent = e; };

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.NotNull(deathEvent);
        var death = Assert.IsType<ActivityEvent.Death>(deathEvent);
        Assert.Equal("Dried Lake", death.Zone);
    }

    [Fact]
    public async Task LogDeath_UpdatesCurrentSessionImmediately()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(1_000_000, 85) };
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, logWatcher: logWatcher, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        logWatcher.SimulateZoneChange("Dried Lake", 68, 1001);

        logWatcher.SimulatePlayerSlain("TestChar");

        Assert.Equal(1, svc.CurrentSession!.Deaths);
    }

    [Fact]
    public async Task SameZoneNewInstanceBeforeCompletion_DetectsDeath()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 3, 10_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(10_000, 3) };
        var logWatcher = new MockGameLogWatcher();
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);

        ActivityEvent? deathEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.Death) deathEvent = e; };

        logWatcher.SimulateZoneChange("G1_3", 3, 1001);
        logWatcher.SimulateZoneChange("G1_3", 3, 1002);

        Assert.Equal(1, svc.CurrentSession!.Deaths);
        var death = Assert.IsType<ActivityEvent.Death>(deathEvent);
        Assert.Equal("G1_3", death.Zone);
        Assert.Equal(0, death.XpLost);
        Assert.Equal(2, repo.ZoneVisitsOpened.Count);
        Assert.Contains(repo.ZoneVisitsClosed, z => z.Deaths == 1);
    }

    [Fact]
    public async Task SameZoneNewInstanceAfterLogDeath_DoesNotDoubleCount()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 3, 10_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader { IsConnected = true, NextReading = new GameXpReading(10_000, 3) };
        var logWatcher = new MockGameLogWatcher();
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);

        logWatcher.SimulateZoneChange("G1_3", 3, 1001);
        logWatcher.SimulatePlayerSlain("TestChar");
        logWatcher.SimulateZoneChange("G1_3", 3, 1002);

        Assert.Equal(1, svc.CurrentSession!.Deaths);
        Assert.Contains(repo.ZoneVisitsClosed, z => z.Deaths == 1);
    }

    [Fact]
    public async Task MemoryAreaData_DetectsZoneChangeOnPoll()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // first-reading rebase + zone detect

        Assert.Equal("Crypt", svc.CurrentZone);
        Assert.Single(repo.ZoneVisitsOpened);
        Assert.Equal("Crypt", repo.ZoneVisitsOpened[0].ZoneName);
        Assert.Equal(79, repo.ZoneVisitsOpened[0].AreaLevel);
    }

    [Fact]
    public async Task MemoryAreaData_ZoneChangeOnSubsequentPoll()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        Assert.Equal("Crypt", svc.CurrentZone);

        // Change zone in memory
        mem.NextAreaData = new GameAreaData("The Ziggurat", 80, 55, 0x2000);
        mem.NextReading = new GameXpReading(1_100_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Equal("The Ziggurat", svc.CurrentZone);
        Assert.Equal(2, repo.ZoneVisitsOpened.Count);
        Assert.Single(repo.ZoneVisitsClosed);
    }

    [Fact]
    public async Task MemoryAreaData_NullDoesNotCrash()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = null
        };
        var svc = CreateService(api, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Null(svc.CurrentZone);
    }

    [Fact]
    public async Task MemoryAreaData_SameZoneDoesNotDuplicate()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await svc.PollOnceAsync(CancellationToken.None);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.Single(repo.ZoneVisitsOpened);
    }

    [Fact]
    public async Task MapCompletion_MarksCurrentZoneVisitAndRaisesEvent()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000),
            NextMapCompletion = new GameMapCompletionReading(0x1000, 2, 2)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        ActivityEvent? completedEvent = null;
        svc.ActivityOccurred += e => { if (e is ActivityEvent.MapCompleted) completedEvent = e; };
        mem.NextMapCompletion = new GameMapCompletionReading(0x1000, 1, 2);

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);
        Assert.Equal(1, repo.ZoneVisitsCompleted[0].ZoneVisitId);
        var mapCompleted = Assert.IsType<ActivityEvent.MapCompleted>(completedEvent);
        Assert.Equal("Crypt", mapCompleted.ZoneName);
    }

    [Fact]
    public async Task MapCompletion_MarksCompletedWhenObjectiveVectorShrinksToTwoOfThree()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Wetlands", 79, 53, 0x2000),
            NextMapCompletion = new GameMapCompletionReading(0x2000, 3, 3)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        mem.NextMapCompletion = new GameMapCompletionReading(0x2000, 2, 3);

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_IgnoresObjectiveShrinkWhenSideContentObjectivesArePresent()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Deserted", 79, 53, 0x2500),
            NextMapCompletion = new GameMapCompletionReading(0x2500, 3, 3),
            NextMapMods =
            [
                new("PackSize", "MapMod", 1028, 40, ModXpRelevance.XpDirect),
                new("MagicMonsters", "MapMod", 1029, 55, ModXpRelevance.XpDirect),
                new("AdditionalAbyss", "ContentFlag", 20232, 3, ModXpRelevance.XpDirect),
            ]
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        mem.NextMapCompletion = new GameMapCompletionReading(0x2500, 2, 3);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.False(svc.CurrentMapCompleted);
        Assert.Empty(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_MarksCompletedWhenObjectiveVectorShrinksByMultipleObjectives()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Rustbowl", 79, 53, 0x3000),
            NextMapCompletion = new GameMapCompletionReading(0x3000, 3, 3)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        mem.NextMapCompletion = new GameMapCompletionReading(0x3000, 1, 3);

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_IgnoresIncompleteObjectiveVector()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000),
            NextMapCompletion = new GameMapCompletionReading(0x1000, 2, 2)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.False(svc.CurrentMapCompleted);
        Assert.Empty(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_UsesEntryBaselineWhenObjectiveCapacityExceedsCount()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Forge", 80, 53, 0x5000),
            NextMapCompletion = new GameMapCompletionReading(0x5000, 3, 4)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.False(svc.CurrentMapCompleted);
        Assert.Empty(repo.ZoneVisitsCompleted);

        mem.NextMapCompletion = new GameMapCompletionReading(0x5000, 2, 4);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_RawInstanceChangeResetsBaselineInsteadOfCompleting()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Overgrown", 79, 53, 0x1000),
            NextMapCompletion = new GameMapCompletionReading(0x1000, 3, 3)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);

        mem.NextAreaData = new GameAreaData("Overgrown", 79, 53, 0x2000);
        mem.NextMapCompletion = new GameMapCompletionReading(0x2000, 2, 2);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.False(svc.CurrentMapCompleted);
        Assert.Empty(repo.ZoneVisitsCompleted);

        mem.NextMapCompletion = new GameMapCompletionReading(0x2000, 1, 2);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_MarksCompletedWhenObjectiveVectorShrinksToThreeOfFour()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Razed Fields", 80, 53, 0x4000),
            NextMapCompletion = new GameMapCompletionReading(0x4000, 4, 4)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);
        mem.NextMapCompletion = new GameMapCompletionReading(0x4000, 3, 4);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_SameNamedNewAreaInstanceDoesNotInheritCompletion()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000),
            NextMapCompletion = new GameMapCompletionReading(0x1000, 2, 2)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        mem.NextMapCompletion = new GameMapCompletionReading(0x1000, 1, 2);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);

        mem.NextAreaData = new GameAreaData("Crypt", 79, 53, 0x2000);
        mem.NextMapCompletion = new GameMapCompletionReading(0x2000, 2, 2);

        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        Assert.False(svc.CurrentMapCompleted);
        Assert.Equal(2, repo.ZoneVisitsOpened.Count);
        Assert.Single(repo.ZoneVisitsClosed);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_LogBasedSameNameEntryDoesNotShowCompletedBeforeMemoryConfirmsInstance()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var logWatcher = new MockGameLogWatcher();
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000),
            NextMapCompletion = new GameMapCompletionReading(0x1000, 2, 2)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        mem.NextMapCompletion = new GameMapCompletionReading(0x1000, 1, 2);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);

        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1);
        await Task.Delay(50);
        logWatcher.SimulateZoneChange("Crypt", 79);
        await Task.Delay(50);

        Assert.False(svc.CurrentMapCompleted);

        mem.NextAreaData = new GameAreaData("Crypt", 79, 53, 0x2000);
        mem.NextMapCompletion = new GameMapCompletionReading(0x2000, 2, 2);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.False(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task MapCompletion_ReconnectToSameCompletedZoneKeepsExistingRun()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000),
            NextMapCompletion = new GameMapCompletionReading(0x1000, 2, 2)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        mem.NextMapCompletion = new GameMapCompletionReading(0x1000, 1, 2);
        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsOpened);
        Assert.Single(repo.ZoneVisitsCompleted);

        typeof(XpTrackingService)
            .GetField("_areaDataAfterReconnect", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(svc, true);
        mem.NextAreaData = new GameAreaData("Crypt", 79, 53, 0x2000);
        mem.NextMapCompletion = new GameMapCompletionReading(0x2000, 1, 2);

        await svc.PollOnceAsync(CancellationToken.None);

        Assert.True(svc.CurrentMapCompleted);
        Assert.Single(repo.ZoneVisitsOpened);
        Assert.Single(repo.ZoneVisitsCompleted);
    }

    [Fact]
    public async Task ZoneChange_ClientSafeInstanceIdGroupsSamePortalAfterTownAndSeparatesNewSameNameMap()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var logWatcher = new MockGameLogWatcher();
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000),
            NextMapCompletion = new GameMapCompletionReading(0x1000, 2, 2)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        logWatcher.SimulateZoneChange("Crypt", 79, 111);
        await svc.PollOnceAsync(CancellationToken.None);

        mem.NextMapCompletion = new GameMapCompletionReading(0x1000, 1, 2);
        await svc.PollOnceAsync(CancellationToken.None);

        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1, 222);
        logWatcher.SimulateZoneChange("Crypt", 79, 111);
        mem.NextAreaData = new GameAreaData("Crypt", 79, 53, 0x2000);
        await svc.PollOnceAsync(CancellationToken.None);

        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1, 333);
        mem.NextAreaData = new GameAreaData("The Clearfell Encampment", 1, 1, 0x3000);
        logWatcher.SimulateZoneChange("Crypt", 79, 444);
        mem.NextAreaData = new GameAreaData("Crypt", 79, 53, 0x4000);
        await svc.PollOnceAsync(CancellationToken.None);
        svc.StopTracking();

        var cryptVisits = repo.ZoneVisitsOpened
            .Select((v, i) => new { v.ZoneName, InstanceId = repo.ZoneVisitInstanceIds[i] })
            .Where(v => v.ZoneName == "Crypt")
            .ToList();

        Assert.Equal(new long[] { 111, 111, 444 }, cryptVisits.Select(v => v.InstanceId));
    }

    [Fact]
    public async Task InventoryDelta_LogBasedEntryKeepsSnapshotAfterInstanceBackfill()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var logWatcher = new MockGameLogWatcher();
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextInventoryItems =
            [
                new GameInventoryItem("CurrencyAddModToRare", "Exalted Orb", 1)
            ]
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        logWatcher.SimulateZoneChange("Crypt", 79);

        mem.NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000);
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(400);

        mem.NextInventoryItems =
        [
            new GameInventoryItem("CurrencyAddModToRare", "Exalted Orb", 2)
        ];
        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1);
        await Task.Delay(100);

        var stored = Assert.Single(repo.StoredCurrencyDeltas);
        var delta = Assert.Single(stored.Deltas);
        Assert.Equal("CurrencyAddModToRare", delta.ItemId);
        Assert.Equal(1, delta.QuantityDelta);
    }

    [Fact]
    public async Task InventoryDelta_EmptyEntryInventoryStillTracksLoot()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var logWatcher = new MockGameLogWatcher();
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextInventoryItems = []
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        logWatcher.SimulateZoneChange("Crypt", 79);
        await Task.Delay(400);

        mem.NextInventoryItems =
        [
            new GameInventoryItem("CurrencyAddModToRare", "Exalted Orb", 1)
        ];
        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1);
        await Task.Delay(100);

        var stored = Assert.Single(repo.StoredCurrencyDeltas);
        var delta = Assert.Single(stored.Deltas);
        Assert.Equal("CurrencyAddModToRare", delta.ItemId);
        Assert.Equal(1, delta.QuantityDelta);
    }

    [Fact]
    public async Task InventoryDelta_MissingEntrySnapshotUsesEmptyWhenExitHasCurrency()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var logWatcher = new MockGameLogWatcher();
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextInventoryItems = null
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        logWatcher.SimulateZoneChange("Crypt", 79);
        await Task.Delay(400);

        mem.NextInventoryItems =
        [
            new GameInventoryItem("CurrencyAddModToRare", "Exalted Orb", 1)
        ];
        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1);
        await Task.Delay(100);

        var stored = Assert.Single(repo.StoredCurrencyDeltas);
        var delta = Assert.Single(stored.Deltas);
        Assert.Equal("CurrencyAddModToRare", delta.ItemId);
        Assert.Equal(1, delta.QuantityDelta);
    }

    [Fact]
    public async Task InventoryDelta_RetriesExitSnapshotWhenInitialReadMisses()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var logWatcher = new MockGameLogWatcher();
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextInventoryItems =
            [
                new GameInventoryItem("CurrencyAddModToRare", "Exalted Orb", 1)
            ]
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        logWatcher.SimulateZoneChange("Crypt", 79);
        await Task.Delay(400);

        mem.NextInventoryItems =
        [
            new GameInventoryItem("CurrencyAddModToRare", "Exalted Orb", 2)
        ];
        mem.InventoryReadResults.Enqueue(null);
        mem.InventoryReadResults.Enqueue(mem.NextInventoryItems);
        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1);
        await Task.Delay(1_500);

        var stored = Assert.Single(repo.StoredCurrencyDeltas);
        var delta = Assert.Single(stored.Deltas);
        Assert.Equal("CurrencyAddModToRare", delta.ItemId);
        Assert.Equal(1, delta.QuantityDelta);
        Assert.True(mem.InventoryReadCount >= 3);
    }

    [Fact]
    public async Task InventoryDelta_ExitPrefersFreshReadOverCachedSnapshot()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var logWatcher = new MockGameLogWatcher();
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextInventoryItems =
            [
                new GameInventoryItem("CurrencyIdentification", "Scroll of Wisdom", 1)
            ]
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        logWatcher.SimulateZoneChange("Crypt", 79);
        await Task.Delay(400);

        SetLastInventorySnapshot(
            svc,
            [
                new GameInventoryItem("CurrencyIdentification", "Scroll of Wisdom", 0)
            ],
            DateTimeOffset.UtcNow.AddMinutes(1));

        mem.NextInventoryItems =
        [
            new GameInventoryItem("CurrencyIdentification", "Scroll of Wisdom", 0),
            new GameInventoryItem("CurrencyAddModToRare", "Exalted Orb", 1)
        ];
        logWatcher.SimulateZoneChange("The Clearfell Encampment", 1);
        await Task.Delay(100);

        var stored = Assert.Single(repo.StoredCurrencyDeltas);
        Assert.Contains(stored.Deltas, delta =>
            delta.ItemId == "CurrencyAddModToRare" && delta.QuantityDelta == 1);
        Assert.Contains(stored.Deltas, delta =>
            delta.ItemId == "CurrencyIdentification" && delta.QuantityDelta == -1);
    }

    private static void SetLastInventorySnapshot(
        XpTrackingService service,
        IReadOnlyList<GameInventoryItem> snapshot,
        DateTimeOffset capturedAt)
    {
        typeof(XpTrackingService)
            .GetField("_lastInventorySnapshot", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(service, snapshot);
        typeof(XpTrackingService)
            .GetField("_lastInventorySnapshotAt", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(service, capturedAt);
    }

    [Fact]
    public async Task MemoryAreaData_DedupesWithLogWatcher()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53)
        };
        var repo = new MockXpRepository();
        var logWatcher = new MockGameLogWatcher();
        var svc = CreateService(api, repo, logWatcher, mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // memory detects "Crypt"

        // Log watcher fires for the same zone — should be deduped
        logWatcher.SimulateZoneChange("Crypt", 79);

        Assert.Single(repo.ZoneVisitsOpened);
    }

    [Fact]
    public async Task MapMods_StoredOnZoneEntry()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mods = new List<GameMapMod>
        {
            new("MapModMonsterLife", "MonsterLife"),
            new("MapModPlayerResist", "PlayerResistances"),
            new("MapModExtraProjectiles", "Projectiles")
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53),
            NextMapMods = mods
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);

        // Wait briefly for the async OpenZoneVisitAsync to complete
        await Task.Delay(50);

        Assert.Single(repo.StoredMapMods);
        Assert.Equal(3, repo.StoredMapMods[0].Mods.Count);
        Assert.Equal("MapModMonsterLife", repo.StoredMapMods[0].Mods[0].ModName);
    }

    [Fact]
    public async Task MapMods_NotStoredForTowns()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mods = new List<GameMapMod> { new("SomeMod", "SomeGroup") };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Keth", 1, 1),
            NextMapMods = mods
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        Assert.Empty(repo.StoredMapMods);
    }

    [Fact]
    public async Task MapMods_NullModsDoesNotCrash()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53),
            NextMapMods = null
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        Assert.Empty(repo.StoredMapMods);
    }

    // --- MinModsForValidMap threshold tests ---

    [Fact]
    public async Task MapMods_SingleModRead_RejectedAsStale()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var staleMods = new List<GameMapMod> { new("PackSize", "MonsterMod") };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53),
            NextMapMods = staleMods
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        // 1 mod is below MinModsForValidMap=3, so it is rejected as stale.
        Assert.Empty(repo.StoredMapMods);
        Assert.Null(svc.CurrentMapMods);
    }

    [Fact]
    public async Task MapMods_TwoModsRead_RejectedAsStale()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var staleMods = new List<GameMapMod>
        {
            new("PackSize", "MonsterMod"),
            new("MonsterLife", "MonsterMod")
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53),
            NextMapMods = staleMods
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        // 2 mods is below MinModsForValidMap=3, so they are rejected as stale.
        Assert.Empty(repo.StoredMapMods);
        Assert.Null(svc.CurrentMapMods);
    }

    [Fact]
    public async Task MapMods_ThreeModsRead_AcceptedAtBoundary()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var validMods = new List<GameMapMod>
        {
            new("PackSize", "MonsterMod"),
            new("MonsterLife", "MonsterMod"),
            new("MonsterDamage", "MonsterMod")
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53),
            NextMapMods = validMods
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        // 3 mods == MinModsForValidMap, so they are accepted.
        Assert.Single(repo.StoredMapMods);
        Assert.Equal(3, repo.StoredMapMods[0].Mods.Count);
        Assert.NotNull(svc.CurrentMapMods);
    }

    [Fact]
    public async Task MapMods_StaleReadThenValidRead_RetriesSuccessfully()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        // Start with stale read (1 mod)
        var staleMods = new List<GameMapMod> { new("PackSize", "MonsterMod") };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53),
            NextMapMods = staleMods
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        // First poll: stale, not stored.
        Assert.Empty(repo.StoredMapMods);

        // Now return valid mods on next poll
        var validMods = new List<GameMapMod>
        {
            new("PackSize", "MonsterMod"),
            new("MonsterLife", "MonsterMod"),
            new("MonsterDamage", "MonsterMod"),
            new("ExperienceGained", "MonsterMod")
        };
        mem.NextMapMods = validMods;
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        // Second poll: valid, stored.
        Assert.Single(repo.StoredMapMods);
        Assert.Equal(4, repo.StoredMapMods[0].Mods.Count);
    }

    [Fact]
    public async Task MapMods_RetryStopsAfterMaxAttempts()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        // Always return stale data
        var staleMods = new List<GameMapMod> { new("PackSize", "MonsterMod") };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53),
            NextMapMods = staleMods
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");

        // Poll 31 times (1 initial + MaxModRetries=30)
        for (var i = 0; i < 31; i++)
            await svc.PollOnceAsync(CancellationToken.None);

        // Should have given up, so stale mods are never stored.
        Assert.Empty(repo.StoredMapMods);

        // Now provide valid mods, but retry should have stopped.
        mem.NextMapMods = new List<GameMapMod>
        {
            new("A", "G"), new("B", "G"), new("C", "G")
        };
        await svc.PollOnceAsync(CancellationToken.None);
        await Task.Delay(50);

        // Should NOT store because retry was abandoned
        Assert.Empty(repo.StoredMapMods);
    }

    // --- Live merge tests for MapRunSummary ---

    [Fact]
    public async Task GetMapRuns_LiveVisit_IncludesPlayerLevel()
    {
        var api = new MockCharacterApiClient
        {
            NextResponse = new("TestChar", "Witch", 85, 1_000_000, "Standard", false)
        };
        var mem = new MockGameMemoryReader
        {
            IsConnected = true,
            NextReading = new GameXpReading(1_000_000, 85),
            NextAreaData = new GameAreaData("Crypt", 79, 53, 0x1000)
        };
        var repo = new MockXpRepository();
        var svc = CreateService(api, repo, memReader: mem);

        await svc.StartTrackingAsync("TestChar");
        await svc.PollOnceAsync(CancellationToken.None); // detects zone + rebase

        // Gain some XP
        mem.NextReading = new GameXpReading(1_100_000, 85);
        await svc.PollOnceAsync(CancellationToken.None);

        var runs = await svc.GetMapRunsAsync();
        Assert.Single(runs);
        Assert.Equal(85, runs[0].PlayerLevel);
        Assert.Equal("Crypt", runs[0].ZoneName);
        Assert.Equal(79, runs[0].AreaLevel);
        Assert.True(runs[0].TotalXpGained > 0);
    }
}

public class ZoneClassifierTests
{
    [Theory]
    [InlineData("HideoutTwisted", true)]
    [InlineData("Hideout", true)]
    [InlineData("HideoutCustomName", true)]
    [InlineData("The Clearfell Encampment", true)]
    [InlineData("Keth", true)]
    [InlineData("Ngakanu", true)]
    [InlineData("Incursion Hub", true)]
    [InlineData("IncursionHub", true)]
    [InlineData("G1 town", true)]
    [InlineData("G1_town", true)]
    [InlineData("G2 town", true)]
    [InlineData("G2_town", true)]
    [InlineData("G3 town", true)]
    [InlineData("G3_town", true)]
    [InlineData("G4 town", true)]
    [InlineData("G4_town", true)]
    [InlineData("MapCrypt", false)]
    [InlineData("Dried Lake", false)]
    [InlineData("The Ravaged Square", false)]
    public void IsTownOrHideout_ClassifiesCorrectly(string zone, bool expected)
    {
        Assert.Equal(expected, ZoneClassifier.IsTownOrHideout(zone));
    }

    [Theory]
    [InlineData("G3 2 1", "Infested Barrens")]
    [InlineData("G3_2_1", "Infested Barrens")]
    [InlineData("G2 4 3", "Buried Shrines")]
    [InlineData("G4_11_1a", "Ngakanu")]
    [InlineData("P3 7", "The Cuachic Vault")]
    public void ToDisplayName_MapsGeneratedAreaIds(string zone, string expected)
    {
        Assert.Equal(expected, ZoneClassifier.ToDisplayName(zone));
    }

    [Theory]
    [InlineData("G3 2 1", "Infested Barrens")]
    [InlineData("G3_2_1", "The Infested Barrens")]
    [InlineData("G2 4 3", "Buried Shrines")]
    public void NamesMatch_MatchesGeneratedIdsToDisplayNames(string first, string second)
    {
        Assert.True(ZoneClassifier.NamesMatch(first, second));
    }
}

public class Poe2XpTableTests
{
    [Fact]
    public void GetXpForLevel_Level1_Returns0()
    {
        Assert.Equal(0, Poe2XpTable.GetXpForLevel(1));
    }

    [Fact]
    public void GetXpForLevel_Level2_Returns525()
    {
        Assert.Equal(525, Poe2XpTable.GetXpForLevel(2));
    }

    [Fact]
    public void GetXpForLevel_Level100_ReturnsMaxXp()
    {
        Assert.Equal(4_250_334_444, Poe2XpTable.GetXpForLevel(100));
    }

    [Fact]
    public void GetXpForLevel_BelowRange_Returns0()
    {
        Assert.Equal(0, Poe2XpTable.GetXpForLevel(0));
        Assert.Equal(0, Poe2XpTable.GetXpForLevel(-1));
    }

    [Fact]
    public void GetXpForLevel_AboveRange_Returns0()
    {
        Assert.Equal(0, Poe2XpTable.GetXpForLevel(101));
    }

    [Fact]
    public void GetXpToNextLevel_Level1_ReturnsXpNeeded()
    {
        var xpToNext = Poe2XpTable.GetXpToNextLevel(1);
        Assert.Equal(525, xpToNext);
    }

    [Fact]
    public void GetXpToNextLevel_Level100_Returns0()
    {
        Assert.Equal(0, Poe2XpTable.GetXpToNextLevel(100));
    }

    [Fact]
    public void GetXpToNextLevel_BelowRange_Returns0()
    {
        Assert.Equal(0, Poe2XpTable.GetXpToNextLevel(0));
    }

    [Fact]
    public void GetXpToNextLevel_ConsecutiveLevels_Match()
    {
        for (var level = 1; level < 100; level++)
        {
            var xpToNext = Poe2XpTable.GetXpToNextLevel(level);
            var diff = Poe2XpTable.GetXpForLevel(level + 1) - Poe2XpTable.GetXpForLevel(level);
            Assert.Equal(diff, xpToNext);
        }
    }

    [Fact]
    public void GetXpToNextLevel_AllPositive()
    {
        for (var level = 1; level < 100; level++)
            Assert.True(Poe2XpTable.GetXpToNextLevel(level) > 0, $"XP to next level should be positive at level {level}");
    }

    [Fact]
    public void GetPercentToNextLevel_AtLevelStart_Returns0()
    {
        var levelXp = Poe2XpTable.GetXpForLevel(50);
        var percent = Poe2XpTable.GetPercentToNextLevel(50, levelXp);
        Assert.Equal(0, percent);
    }

    [Fact]
    public void GetPercentToNextLevel_Midway_Returns50()
    {
        var levelXp = Poe2XpTable.GetXpForLevel(50);
        var nextLevelXp = Poe2XpTable.GetXpForLevel(51);
        var midpoint = levelXp + (nextLevelXp - levelXp) / 2;
        var percent = Poe2XpTable.GetPercentToNextLevel(50, midpoint);
        Assert.InRange(percent, 49.0, 51.0);
    }

    [Fact]
    public void GetPercentToNextLevel_Level100_Returns0()
    {
        var percent = Poe2XpTable.GetPercentToNextLevel(100, 4_250_334_444);
        Assert.Equal(0, percent);
    }

    [Fact]
    public void GetPercentToNextLevel_AtEnd_Returns100()
    {
        var nextXp = Poe2XpTable.GetXpForLevel(51);
        var percent = Poe2XpTable.GetPercentToNextLevel(50, nextXp);
        Assert.Equal(100.0, percent);
    }

    [Fact]
    public void GetPercentToNextLevel_BeyondLevel_ClampedTo100()
    {
        var beyondXp = Poe2XpTable.GetXpForLevel(51) + 1_000_000;
        var percent = Poe2XpTable.GetPercentToNextLevel(50, beyondXp);
        Assert.Equal(100.0, percent);
    }

    [Fact]
    public void GetPercentToNextLevel_BelowLevel_ClampedTo0()
    {
        var belowXp = Poe2XpTable.GetXpForLevel(50) - 1;
        var percent = Poe2XpTable.GetPercentToNextLevel(50, belowXp);
        Assert.Equal(0.0, percent);
    }

    // --- XP Penalty Multiplier ---

    [Fact]
    public void GetXpPenaltyMultiplier_SameLevel_NoPenalty()
    {
        Assert.Equal(1.0, Poe2XpTable.GetXpPenaltyMultiplier(85, 85));
    }

    [Fact]
    public void GetXpPenaltyMultiplier_WithinSafeZone_NoPenalty()
    {
        // level 85: safeZone = 85/16 + 3 = 5+3 = 8
        Assert.Equal(1.0, Poe2XpTable.GetXpPenaltyMultiplier(85, 77)); // delta=8 == safeZone
        Assert.Equal(1.0, Poe2XpTable.GetXpPenaltyMultiplier(85, 93)); // delta=8 upward
    }

    [Fact]
    public void GetXpPenaltyMultiplier_JustOutsideSafeZone_HasPenalty()
    {
        // level 85: safeZone = 8, areaLevel 76 gives delta = 9 > 8.
        var mult = Poe2XpTable.GetXpPenaltyMultiplier(85, 76);
        Assert.True(mult < 1.0, "Should have penalty just outside safe zone");
        Assert.True(mult > 0.5, "Penalty should be mild just outside safe zone");
    }

    [Fact]
    public void GetXpPenaltyMultiplier_FarOutsideSafeZone_SeverePenalty()
    {
        var mult = Poe2XpTable.GetXpPenaltyMultiplier(85, 30);
        Assert.True(mult < 0.05, $"Very far outside safe zone should have severe penalty, got {mult}");
    }

    [Fact]
    public void GetXpPenaltyMultiplier_NeverExceedsBounds()
    {
        for (var playerLevel = 1; playerLevel <= 100; playerLevel++)
        for (var areaLevel = 1; areaLevel <= 100; areaLevel++)
        {
            var mult = Poe2XpTable.GetXpPenaltyMultiplier(playerLevel, areaLevel);
            Assert.InRange(mult, 0.01, 1.0);
        }
    }

    [Fact]
    public void GetXpPenaltyMultiplier_SymmetricPenalty()
    {
        // Being 15 levels above or below should give same penalty
        var above = Poe2XpTable.GetXpPenaltyMultiplier(85, 100);
        var below = Poe2XpTable.GetXpPenaltyMultiplier(85, 70);
        Assert.Equal(above, below, 6);
    }

    [Fact]
    public void GetXpPenaltyMultiplier_Level100_HasReasonableSafeZone()
    {
        // level 100: safeZone = 100/16+3 = 9
        Assert.Equal(1.0, Poe2XpTable.GetXpPenaltyMultiplier(100, 91)); // delta=9
        Assert.True(Poe2XpTable.GetXpPenaltyMultiplier(100, 90) < 1.0); // delta=10
    }

    [Fact]
    public void GetXpPenaltyMultiplier_LowLevelPlayer_SameLevelArea_ShouldBeNoPenalty()
    {
        // A level 30 player in a level 30 area should have no penalty.
        // The delta must use actual playerLevel, not effectiveLevel=max(30,68).
        var mult = Poe2XpTable.GetXpPenaltyMultiplier(30, 30);
        Assert.Equal(1.0, mult);
    }

    [Fact]
    public void GetXpPenaltyMultiplier_LowLevelPlayer_NearbyArea_ShouldBeNoPenalty()
    {
        // Level 50 player in level 48 area is well within any reasonable safe zone.
        var mult = Poe2XpTable.GetXpPenaltyMultiplier(50, 48);
        Assert.Equal(1.0, mult);
    }

    [Fact]
    public void GetXpPenaltyMultiplier_Level68_BoundaryBehavior()
    {
        // At level 68, effectiveLevel equals playerLevel, so this should work correctly.
        Assert.Equal(1.0, Poe2XpTable.GetXpPenaltyMultiplier(68, 68));
        Assert.Equal(1.0, Poe2XpTable.GetXpPenaltyMultiplier(68, 61)); // delta=7 = safeZone
    }

    // --- NormalizeXpPerHour ---

    [Fact]
    public void NormalizeXpPerHour_NoPenalty_ReturnsRawValue()
    {
        var raw = 10_000_000.0;
        var normalized = Poe2XpTable.NormalizeXpPerHour(raw, 85, 85);
        Assert.Equal(raw, normalized);
    }

    [Fact]
    public void NormalizeXpPerHour_WithPenalty_HigherThanRaw()
    {
        var raw = 5_000_000.0;
        // Level 90 in area 75: delta=15 > safeZone=8, so there is a penalty.
        var normalized = Poe2XpTable.NormalizeXpPerHour(raw, 90, 75);
        Assert.True(normalized > raw, "Normalized XP should be higher than raw when penalty applies");
    }

    [Fact]
    public void NormalizeXpPerHour_ZeroRaw_ReturnsZero()
    {
        Assert.Equal(0.0, Poe2XpTable.NormalizeXpPerHour(0.0, 85, 70));
    }

    [Fact]
    public void NormalizeXpPerHour_NegativeRaw_ReturnsNegative()
    {
        // Negative XP/hr (more deaths than gains) should normalize to negative
        var normalized = Poe2XpTable.NormalizeXpPerHour(-1_000_000, 85, 85);
        Assert.Equal(-1_000_000, normalized);
    }

    [Fact]
    public void NormalizeXpPerHour_MaxPenalty_Amplifies100x()
    {
        // Area so far from player that penalty hits minimum clamp (0.01)
        var raw = 100_000.0;
        var normalized = Poe2XpTable.NormalizeXpPerHour(raw, 85, 1);
        Assert.Equal(raw / 0.01, normalized, 0.1);
    }
}

public class ModXpClassificationTests
{
    [Theory]
    [InlineData("PackSize")]
    [InlineData("RareMonsters")]
    [InlineData("MagicMonsters")]
    [InlineData("ExperienceGained")]
    [InlineData("MonsterLevelOfArea")]
    [InlineData("MapBossExperience")]
    [InlineData("TempleMonsterExperience")]
    [InlineData("FaridunMonsterPacks")]
    [InlineData("AdditionalMonsterPacks")]
    [InlineData("CleansedMonsterPacks")]
    [InlineData("TranscendedMonsterPacks")]
    [InlineData("BeastMonsterPacks")]
    [InlineData("MonsterPacks")]
    [InlineData("AbyssCount")]
    [InlineData("AdditionalAbyss")]
    [InlineData("AdditionalAbyssPit")]
    [InlineData("AbyssRareMonsters")]
    [InlineData("AbyssMonsterSpawnAmount")]
    [InlineData("AbyssPitMagicMonsterChance")]
    [InlineData("AbyssCrackMagicMonsterChance")]
    [InlineData("DuplicateRareMonsters")]
    [InlineData("AdditionalStrongbox")]
    [InlineData("DeliriumMirror")]
    [InlineData("DeliriumDifficulty")]
    [InlineData("DeliriumFogNeverDissipates")]
    [InlineData("DeliriumDemonRareMonsterExperience")]
    [InlineData("DeliriumFracturingMirrors")]
    [InlineData("DeliriumUniqueBossChance")]
    [InlineData("DeliriumMirrorTimerPauseSeconds")]
    [InlineData("SimulacrumSplinters")]
    [InlineData("RogueExileChance")]
    [InlineData("StrongboxChance")]
    [InlineData("StrongboxOpenableTwiceChance")]
    [InlineData("StrongboxMagicMonsterPacksChance")]
    [InlineData("StrongboxRareMonsterPacksChance")]
    [InlineData("MagicPackSize")]
    [InlineData("ShrineChance")]
    [InlineData("ShrineMagicPacksChance")]
    [InlineData("EnlighteningShrineChance")]
    [InlineData("EnlighteningShrineEffect")]
    [InlineData("EssenceChance")]
    [InlineData("EssenceMinionMagicChance")]
    [InlineData("RandomExtraContentChance")]
    [InlineData("EcologicalShiftMonsterPacks")]
    [InlineData("BreachMonsterDensity")]
    [InlineData("BreachMagicMonsters")]
    [InlineData("BreachPresence")]
    [InlineData("SummoningCircleChance")]
    [InlineData("RitualAltars")]
    [InlineData("RitualMonstersMagicChance")]
    [InlineData("RitualMonstersRareChance")]
    [InlineData("RitualWildwoodPacks")]
    [InlineData("ExpeditionRunicMonsterMarkers")]
    [InlineData("ExpeditionRareMonsters")]
    [InlineData("AdditionalUnchainedBeast")]
    [InlineData("MonsterEffectiveness")]
    [InlineData("AreaCorrupted")]
    [InlineData("Irradiated")]
    public void Classify_XpDirectMods_ReturnsXpDirect(string modName)
    {
        Assert.Equal(ModXpRelevance.XpDirect, ModXpClassification.Classify(modName));
    }

    [Theory]
    [InlineData("MonsterLife")]
    [InlineData("MonsterDamage")]
    [InlineData("MonstersMoreLife")]
    [InlineData("MonstersMoreDamage")]
    [InlineData("MaxPlayerResistances")]
    [InlineData("MonsterElementalResistances")]
    [InlineData("MonsterSpeed")]
    [InlineData("ExtraColdDamage")]
    [InlineData("ExtraLightningDamage")]
    [InlineData("ExtraFireDamage")]
    [InlineData("ExtraChaosDamage")]
    [InlineData("MonsterPoisonOnHit")]
    [InlineData("MonstersEvasive")]
    [InlineData("MonstersArmoured")]
    [InlineData("MonsterAdditionalProjectiles")]
    [InlineData("CooldownRecoveryRate")]
    [InlineData("ChargesStealing")]
    [InlineData("FlaskCharges")]
    [InlineData("MonsterExtraEnergyShield")]
    [InlineData("MonsterCritChance")]
    [InlineData("MonsterCritDamage")]
    [InlineData("MonsterAccuracy")]
    [InlineData("MonsterCurseEffectReduction")]
    [InlineData("MonsterFreezeBuildup")]
    [InlineData("MonsterFlammability")]
    [InlineData("MonsterShockChance")]
    [InlineData("MonsterStunBuildup")]
    [InlineData("MonsterBleedingOnHit")]
    [InlineData("MonsterReducedCritDamage")]
    [InlineData("PlayerLessRecovery")]
    [InlineData("MonsterElementalPenetration")]
    [InlineData("MonsterBreakArmour")]
    [InlineData("MonsterStunThreshold")]
    [InlineData("MonsterAilmentThreshold")]
    [InlineData("MapBossAdditionalModifier")]
    [InlineData("ShockedGround")]
    [InlineData("ChilledGround")]
    [InlineData("CurseEnfeeble")]
    [InlineData("CurseElementalWeakness")]
    [InlineData("CurseTemporalChains")]
    [InlineData("CorruptionAmalgamationsStrongVarieties")]
    [InlineData("DeliriumMirrorDifficultyScalingDoubled")]
    [InlineData("DeliriumMagicMonsterAdditionalModifierChance")]
    [InlineData("DeliriumBossLife")]
    public void Classify_DangerMods_ReturnsDanger(string modName)
    {
        Assert.Equal(ModXpRelevance.Danger, ModXpClassification.Classify(modName));
    }

    [Theory]
    [InlineData("SomeUnknownMod")]
    [InlineData("Quantity")]
    [InlineData("Rarity")]
    [InlineData("ContentFlag")]
    [InlineData("WaystonesFound")]
    [InlineData("MonstersLessDamage")]
    [InlineData("")]
    public void Classify_UnknownMods_ReturnsNeutral(string modName)
    {
        Assert.Equal(ModXpRelevance.Neutral, ModXpClassification.Classify(modName));
    }

    [Fact]
    public void Classify_IsCaseSensitive()
    {
        // Uses StringComparer.Ordinal, so case must match exactly.
        Assert.Equal(ModXpRelevance.Neutral, ModXpClassification.Classify("packsize"));
        Assert.Equal(ModXpRelevance.Neutral, ModXpClassification.Classify("PACKSIZE"));
        Assert.Equal(ModXpRelevance.Neutral, ModXpClassification.Classify("monsterlife"));
        Assert.Equal(ModXpRelevance.Neutral, ModXpClassification.Classify("MONSTERLIFE"));
    }

    [Fact]
    public void Classify_XpDirectAndDangerSets_AreDisjoint()
    {
        // No mod name should be in both sets
        var allXpDirect = new[]
        {
            "PackSize", "RareMonsters", "MagicMonsters", "ExperienceGained",
            "MonsterLevelOfArea", "MapBossExperience", "TempleMonsterExperience",
            "FaridunMonsterPacks", "AdditionalMonsterPacks", "CleansedMonsterPacks", "TranscendedMonsterPacks", "BeastMonsterPacks", "MonsterPacks", "AbyssCount", "AdditionalAbyss", "AdditionalAbyssPit",
            "AbyssRareMonsters", "AbyssMonsterSpawnAmount", "AbyssPitMagicMonsterChance", "AbyssCrackMagicMonsterChance", "DuplicateRareMonsters", "AdditionalStrongbox",
            "DeliriumMirror", "DeliriumDifficulty", "DeliriumDemonRareMonsterExperience", "DeliriumFracturingMirrors",
            "DeliriumUniqueBossChance", "DeliriumMirrorTimerPauseSeconds", "SimulacrumSplinters",
            "RogueExileChance", "StrongboxChance", "StrongboxOpenableTwiceChance",
            "StrongboxMagicMonsterPacksChance", "StrongboxRareMonsterPacksChance",
            "MagicPackSize", "ShrineChance", "ShrineMagicPacksChance",
            "EnlighteningShrineChance", "EnlighteningShrineEffect", "EssenceChance", "EssenceMinionMagicChance",
            "RandomExtraContentChance", "EcologicalShiftMonsterPacks",
            "BreachMonsterDensity", "BreachMagicMonsters", "BreachPresence",
            "SummoningCircleChance",
            "RitualAltars", "RitualMonstersMagicChance", "RitualMonstersRareChance", "RitualWildwoodPacks",
            "ExpeditionRunicMonsterMarkers", "ExpeditionRareMonsters",
            "AdditionalUnchainedBeast",
            "MonsterEffectiveness",
            "AreaCorrupted", "Irradiated",
        };

        foreach (var mod in allXpDirect)
        {
            Assert.NotEqual(ModXpRelevance.Danger, ModXpClassification.Classify(mod));
        }
    }

    [Fact]
    public void GameMapMod_DefaultXpRelevance_IsNeutral()
    {
        var mod = new GameMapMod("TestMod", "TestGroup");
        Assert.Equal(ModXpRelevance.Neutral, mod.XpRelevance);
    }

    [Fact]
    public void GameMapMod_ExplicitXpRelevance_IsPreserved()
    {
        var mod = new GameMapMod("PackSize", "MonsterMod", 1028, 30, ModXpRelevance.XpDirect);
        Assert.Equal(ModXpRelevance.XpDirect, mod.XpRelevance);
    }
}

public class MapRunSummaryTests
{
    [Fact]
    public void XpPerHour_BasicCalculation()
    {
        var summary = new MapRunSummary("Crypt", 79, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, []);
        Assert.Equal(1_000_000.0, summary.XpPerHour, 0.1);
    }

    [Fact]
    public void XpPerHour_ZeroSeconds_ReturnsZero()
    {
        var summary = new MapRunSummary("Crypt", 79, 1, 1, 1_000_000, 0, 0, DateTimeOffset.UtcNow, []);
        Assert.Equal(0.0, summary.XpPerHour);
    }

    [Fact]
    public void XpPerHour_ZeroXpGained_ReturnsZero()
    {
        var summary = new MapRunSummary("Crypt", 79, 1, 1, 0, 3600.0, 0, DateTimeOffset.UtcNow, []);
        Assert.Equal(0.0, summary.XpPerHour);
    }

    [Fact]
    public void XpPerHour_ShortDuration_HighRate()
    {
        // 1M XP in 60 seconds = 60M XP/hr
        var summary = new MapRunSummary("Crypt", 79, 1, 1, 1_000_000, 60.0, 0, DateTimeOffset.UtcNow, []);
        Assert.Equal(60_000_000.0, summary.XpPerHour, 0.1);
    }

    [Fact]
    public void NormalizedXpPerHour_PlayerLevelZero_FallsBackToRawXpPerHour()
    {
        var summary = new MapRunSummary("Crypt", 79, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, []);
        Assert.Equal(summary.XpPerHour, summary.NormalizedXpPerHour);
    }

    [Fact]
    public void NormalizedXpPerHour_SameLevelAsArea_EqualsRawXpPerHour()
    {
        var summary = new MapRunSummary("Crypt", 85, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, [], 85);
        Assert.Equal(summary.XpPerHour, summary.NormalizedXpPerHour);
    }

    [Fact]
    public void NormalizedXpPerHour_OverleveledPlayer_HigherThanRaw()
    {
        // Level 90 player in area 75 has a penalty, so normalized should be higher.
        var summary = new MapRunSummary("Crypt", 75, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, [], 90);
        Assert.True(summary.NormalizedXpPerHour > summary.XpPerHour,
            $"Normalized ({summary.NormalizedXpPerHour:N0}) should exceed raw ({summary.XpPerHour:N0}) when overleveled");
    }

    [Fact]
    public void NormalizedXpPerHour_UnderleveledPlayer_HigherThanRaw()
    {
        // Level 75 player in area 90 has a penalty, so normalized should be higher.
        var summary = new MapRunSummary("Crypt", 90, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, [], 75);
        Assert.True(summary.NormalizedXpPerHour > summary.XpPerHour,
            $"Normalized ({summary.NormalizedXpPerHour:N0}) should exceed raw ({summary.XpPerHour:N0}) when underleveled");
    }

    [Fact]
    public void NormalizedXpPerHour_WithinSafeZone_EqualsRaw()
    {
        // Level 85, area 80: delta=5, safeZone=8, so there is no penalty.
        var summary = new MapRunSummary("Crypt", 80, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, [], 85);
        Assert.Equal(summary.XpPerHour, summary.NormalizedXpPerHour);
    }

    [Fact]
    public void NormalizedXpPerHour_ZeroXpPerHour_ReturnsZero()
    {
        var summary = new MapRunSummary("Crypt", 79, 1, 1, 0, 3600.0, 0, DateTimeOffset.UtcNow, [], 85);
        Assert.Equal(0.0, summary.NormalizedXpPerHour);
    }
}

public class ZoneDisplayNameTests
{
    [Fact]
    public void Format_KnownInternalMapName_UsesDisplayOverride()
    {
        Assert.Equal("Confluence", ZoneDisplayName.Format("MapSevenWaters"));
    }

    [Fact]
    public void Format_MapInternalName_StripsMapPrefixAndSplitsWords()
    {
        Assert.Equal("Burial Bog", ZoneDisplayName.Format("MapBurialBog"));
    }

    [Fact]
    public void Format_MapInternalName_RemovesTrailingDelimiters()
    {
        Assert.Equal("Spring", ZoneDisplayName.Format("MapSpring_"));
    }

    [Fact]
    public void Format_HideoutName_ReturnsGenericHideout()
    {
        Assert.Equal("Hideout", ZoneDisplayName.Format("HideoutDruid"));
    }

    [Theory]
    [InlineData("G3 2 1", "Infested Barrens")]
    [InlineData("G3 8", "The Drowned City")]
    public void Format_GeneratedCampaignAreaName_UsesDisplayName(string zoneName, string expected)
    {
        Assert.Equal(expected, ZoneDisplayName.Format(zoneName));
    }
}

public class ModTierEntryTests
{
    [Fact]
    public void ModTierEntry_DefaultXpRelevance_IsNeutral()
    {
        var entry = new ModTierEntry("SomeMod", 10, 5_000_000, 6_000_000, 15.0, 2, Tier.A);
        Assert.Equal(ModXpRelevance.Neutral, entry.XpRelevance);
    }

    [Fact]
    public void ModTierEntry_ExplicitXpRelevance_IsPreserved()
    {
        var entry = new ModTierEntry("PackSize", 10, 5_000_000, 6_000_000, 20.0, 0, Tier.S, ModXpRelevance.XpDirect);
        Assert.Equal(ModXpRelevance.XpDirect, entry.XpRelevance);
    }

    [Fact]
    public void ModTierEntry_ClassifyMatchesConstructedRelevance()
    {
        // Verify the classification matches what the repository would produce
        var xpMod = new ModTierEntry("PackSize", 5, 8_000_000, 9_000_000, 10.0, 0, Tier.A, ModXpClassification.Classify("PackSize"));
        Assert.Equal(ModXpRelevance.XpDirect, xpMod.XpRelevance);

        var dangerMod = new ModTierEntry("MonsterLife", 5, 4_000_000, 5_000_000, -5.0, 3, Tier.C, ModXpClassification.Classify("MonsterLife"));
        Assert.Equal(ModXpRelevance.Danger, dangerMod.XpRelevance);

        var neutralMod = new ModTierEntry("Quantity", 5, 6_000_000, 7_000_000, 2.0, 1, Tier.B, ModXpClassification.Classify("Quantity"));
        Assert.Equal(ModXpRelevance.Neutral, neutralMod.XpRelevance);
    }
}

public class ZoneXpSummaryTests
{
    [Fact]
    public void XpPerHour_BasicCalculation()
    {
        var summary = new ZoneXpSummary("Crypt", 79, 5, 5_000_000, 3600.0, 1);
        Assert.Equal(5_000_000.0, summary.XpPerHour, 0.1);
    }

    [Fact]
    public void XpPerHour_ZeroSeconds_ReturnsZero()
    {
        var summary = new ZoneXpSummary("Crypt", 79, 1, 1_000_000, 0, 0);
        Assert.Equal(0.0, summary.XpPerHour);
    }
}
