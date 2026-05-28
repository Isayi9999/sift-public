using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;
using Sift.Data;
using Sift.Data.Repositories;
using Xunit;

namespace Sift.Core.Tests;

public class TierListRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<SiftDbContext> _options;
    private readonly XpTrackingRepository _repo;

    public TierListRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<SiftDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var db = new SiftDbContext(_options);
        db.Database.EnsureCreated();

        var factory = new TestDbContextFactory(_options);
        _repo = new XpTrackingRepository(factory);
    }

    public void Dispose()
    {
        _connection.Close();
        _connection.Dispose();
    }

    private async Task SeedVisitAsync(string zone, int level, long entryXp, long exitXp, int deaths = 0, int sessionId = 1, int playerLevel = 80)
    {
        var enteredAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        var exitedAt = enteredAt.AddMinutes(10); // 10 minute visit
        var visitId = await _repo.OpenZoneVisitAsync(sessionId, zone, level, playerLevel, entryXp, 0, enteredAt);
        await _repo.CloseZoneVisitAsync(visitId, exitXp, deaths, exitedAt);
    }

    private async Task SeedVisitWithModsAsync(string zone, int level, long entryXp, long exitXp, List<GameMapMod> mods, int deaths = 0, int sessionId = 1, int playerLevel = 80)
    {
        var enteredAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        var exitedAt = enteredAt.AddMinutes(10);
        var visitId = await _repo.OpenZoneVisitAsync(sessionId, zone, level, playerLevel, entryXp, 0, enteredAt);
        await _repo.CloseZoneVisitAsync(visitId, exitXp, deaths, exitedAt);
        if (mods.Count > 0)
            await _repo.AddZoneMapModsAsync(visitId, mods);
    }

    private async Task<int> CreateSessionAsync(string character = "TestChar")
    {
        return await _repo.CreateSessionAsync(character, "Standard", 80, 1_000_000, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task SessionHistory_ActiveSessionUsesLatestSnapshot()
    {
        var startedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var sid = await _repo.CreateSessionAsync("TestChar", "Standard", 80, 1_000_000, startedAt);

        await _repo.AddSnapshotAsync(sid, 1_250_000, 81, "Crypt", startedAt.AddMinutes(5));

        var result = await _repo.GetSessionHistoryAsync("TestChar");

        var session = Assert.Single(result);
        Assert.Equal(250_000, session.XpGained);
        Assert.Equal(80, session.StartLevel);
        Assert.Equal(81, session.EndLevel);
        Assert.Equal(startedAt.AddMinutes(5), session.EndedAt);
    }

    [Fact]
    public async Task SessionHistory_IncludesSessionLabel()
    {
        var startedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var sid = await _repo.CreateSessionAsync("TestChar", "Standard", 80, 1_000_000, startedAt, " item rarity tests ");

        await _repo.AddSnapshotAsync(sid, 1_250_000, 80, "Crypt", startedAt.AddMinutes(5));

        var result = await _repo.GetSessionHistoryAsync("TestChar");

        var session = Assert.Single(result);
        Assert.Equal("item rarity tests", session.Label);
    }

    [Fact]
    public async Task UpdateSessionLabel_ChangesSessionHistoryLabel()
    {
        var startedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var sid = await _repo.CreateSessionAsync("TestChar", "Standard", 80, 1_000_000, startedAt);

        await _repo.UpdateSessionLabelAsync(sid, "item rarity tests");

        var result = await _repo.GetSessionHistoryAsync("TestChar");

        var session = Assert.Single(result);
        Assert.Equal("item rarity tests", session.Label);
    }

    [Fact]
    public async Task SessionHistory_ActiveSessionUsesClosedZoneExitXp()
    {
        var startedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var sid = await _repo.CreateSessionAsync("TestChar", "Standard", 80, 1_000_000, startedAt);
        var visitId = await _repo.OpenZoneVisitAsync(
            sid, "Crypt", 80, 98, 1_000_000, 0x1000, startedAt.AddMinutes(1));

        await _repo.CloseZoneVisitAsync(visitId, 1_180_000, 1, startedAt.AddMinutes(6));

        var result = await _repo.GetSessionHistoryAsync("TestChar");

        var session = Assert.Single(result);
        Assert.Equal(180_000, session.XpGained);
        Assert.Equal(1, session.Deaths);
        Assert.Equal(1, session.ZonesVisited);
        Assert.Equal(startedAt.AddMinutes(6), session.EndedAt);
    }

    [Fact]
    public async Task SessionLoot_AggregatesCurrencyDeltasAcrossMaps()
    {
        var startedAt = DateTimeOffset.UtcNow.AddMinutes(-20);
        var sid = await _repo.CreateSessionAsync("TestChar", "Standard", 80, 1_000_000, startedAt);
        var visit1 = await _repo.OpenZoneVisitAsync(
            sid, "Crypt", 80, 98, 1_000_000, 0x1000, startedAt.AddMinutes(1));
        var visit2 = await _repo.OpenZoneVisitAsync(
            sid, "Burial Bog", 80, 98, 1_100_000, 0x2000, startedAt.AddMinutes(8));

        await _repo.CloseZoneVisitAsync(visit1, 1_100_000, 0, startedAt.AddMinutes(6));
        await _repo.CloseZoneVisitAsync(visit2, 1_250_000, 0, startedAt.AddMinutes(14));
        await _repo.AddZoneCurrencyDeltasAsync(visit1, [
            new GameInventoryDelta("CurrencyAddModToRare", "Exalted Orb", 1),
            new GameInventoryDelta("CurrencyUpgradeToRare", "Orb of Alchemy", 2),
        ]);
        await _repo.AddZoneCurrencyDeltasAsync(visit2, [
            new GameInventoryDelta("CurrencyAddModToRare", "Exalted Orb", 2),
            new GameInventoryDelta("CurrencyUpgradeToRare", "Orb of Alchemy", -1),
        ]);

        var result = await _repo.GetSessionLootAsync("TestChar");

        var session = Assert.Single(result);
        Assert.Equal(2, session.Maps);
        Assert.Equal(4, session.TotalPositiveItems);
        Assert.Collection(
            session.Deltas,
            delta =>
            {
                Assert.Equal("Exalted Orb", delta.DisplayName);
                Assert.Equal(3, delta.QuantityDelta);
            },
            delta =>
            {
                Assert.Equal("Orb of Alchemy", delta.DisplayName);
                Assert.Equal(1, delta.QuantityDelta);
            });
    }

    [Fact]
    public async Task UnknownInventoryItems_AggregatesByCharacterLeagueZoneAndItem()
    {
        var firstSeen = DateTimeOffset.UtcNow.AddMinutes(-3);
        await _repo.AddUnknownInventoryItemsAsync([
            new UnknownInventoryItemHit("TestChar", "DawnOfTheHunt", "Mud Burrow", 7, "CurrencySeasonStartThing", "CurrencySeasonStartThing", 2, null, firstSeen),
            new UnknownInventoryItemHit("TestChar", "DawnOfTheHunt", "Mud Burrow", 7, "CurrencySeasonStartThing", "CurrencySeasonStartThing", 4, 2, firstSeen.AddMinutes(1)),
        ]);

        var result = await _repo.GetUnknownInventoryItemsAsync("TestChar");

        var item = Assert.Single(result);
        Assert.Equal("CurrencySeasonStartThing", item.ItemId);
        Assert.Equal("Mud Burrow", item.ZoneName);
        Assert.Equal(6, item.StackSize);
        Assert.Equal(2, item.LastQuantityDelta);
        Assert.Equal(2, item.TotalQuantityDelta);
        Assert.Equal(2, item.ObservationCount);
        Assert.Equal(firstSeen, item.FirstSeenAt);
        Assert.Equal(firstSeen.AddMinutes(1), item.LastSeenAt);
    }

    [Fact]
    public async Task ClearUnknownInventoryItems_CanScopeToCharacter()
    {
        var now = DateTimeOffset.UtcNow;
        await _repo.AddUnknownInventoryItemsAsync([
            new UnknownInventoryItemHit("TestChar", "Standard", "Crypt", 80, "CurrencyUnknownA", "CurrencyUnknownA", 1, null, now),
            new UnknownInventoryItemHit("OtherChar", "Standard", "Crypt", 80, "CurrencyUnknownB", "CurrencyUnknownB", 1, null, now),
        ]);

        await _repo.ClearUnknownInventoryItemsAsync("TestChar");

        Assert.Empty(await _repo.GetUnknownInventoryItemsAsync("TestChar"));
        Assert.Single(await _repo.GetUnknownInventoryItemsAsync("OtherChar"));
    }

    // ===== GetMapTierListAsync =====

    [Fact]
    public async Task MapTier_EmptyData_ReturnsEmpty()
    {
        await CreateSessionAsync();
        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Empty(result);
    }

    [Fact]
    public async Task MapTier_BelowMinVisits_Excluded()
    {
        var sid = await CreateSessionAsync();
        // Only 2 visits — below threshold of 3
        await SeedVisitAsync("Crypt", 80, 1000, 2000, sessionId: sid);
        await SeedVisitAsync("Crypt", 80, 2000, 3000, sessionId: sid);

        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Empty(result);
    }

    [Fact]
    public async Task MapTier_AtMinVisits_Included()
    {
        var sid = await CreateSessionAsync();
        await SeedVisitAsync("Crypt", 80, 1000, 2000, sessionId: sid);
        await SeedVisitAsync("Crypt", 80, 2000, 3000, sessionId: sid);
        await SeedVisitAsync("Crypt", 80, 3000, 4000, sessionId: sid);

        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Single(result);
        Assert.Equal("Crypt", result[0].ZoneName);
    }

    [Fact]
    public async Task MapTier_GroupsByZoneName_NotLevel()
    {
        var sid = await CreateSessionAsync();
        // Same zone at different levels — should group together
        await SeedVisitAsync("Crypt", 79, 1000, 2000, sessionId: sid);
        await SeedVisitAsync("Crypt", 80, 2000, 3000, sessionId: sid);
        await SeedVisitAsync("Crypt", 81, 3000, 4000, sessionId: sid);

        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Single(result);
        Assert.Equal("Crypt", result[0].ZoneName);
        Assert.Equal(3, result[0].VisitCount);
    }

    [Fact]
    public async Task MapTier_RankedByXpPerHour()
    {
        var sid = await CreateSessionAsync();
        // Crypt: 1000 XP per visit
        for (int i = 0; i < 3; i++)
            await SeedVisitAsync("Crypt", 80, i * 1000, (i + 1) * 1000, sessionId: sid);
        // Tomb: 2000 XP per visit
        for (int i = 0; i < 3; i++)
            await SeedVisitAsync("Tomb", 80, 10000 + i * 2000, 10000 + (i + 1) * 2000, sessionId: sid);

        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Equal(2, result.Count);
        Assert.Equal("Tomb", result[0].ZoneName); // Higher XP/hr first
        Assert.Equal("Crypt", result[1].ZoneName);
    }

    [Fact]
    public async Task MapTier_TierAssigned()
    {
        var sid = await CreateSessionAsync();
        for (int i = 0; i < 3; i++)
            await SeedVisitAsync("Crypt", 80, i * 1000, (i + 1) * 1000, sessionId: sid);

        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Single(result);
        Assert.Equal(Tier.SPlus, result[0].Tier); // Single entry = rank 0 = S+
    }

    [Fact]
    public async Task MapTier_DeathsTracked()
    {
        var sid = await CreateSessionAsync();
        await SeedVisitAsync("Crypt", 80, 1000, 2000, deaths: 1, sessionId: sid);
        await SeedVisitAsync("Crypt", 80, 2000, 3000, deaths: 2, sessionId: sid);
        await SeedVisitAsync("Crypt", 80, 3000, 4000, deaths: 0, sessionId: sid);

        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Equal(3, result[0].TotalDeaths);
    }

    [Fact]
    public async Task MapTier_ExcludesTowns()
    {
        var sid = await CreateSessionAsync();
        for (int i = 0; i < 5; i++)
            await SeedVisitAsync("The Clearfell Encampment", 1, i * 100, (i + 1) * 100, sessionId: sid);

        var result = await _repo.GetMapTierListAsync("TestChar");
        Assert.Empty(result); // Towns excluded
    }

    // ===== GetLevelTierListAsync =====

    [Fact]
    public async Task LevelTier_GroupsByLevel()
    {
        var sid = await CreateSessionAsync();
        for (int i = 0; i < 3; i++)
            await SeedVisitAsync("Crypt", 79, i * 1000, (i + 1) * 1000, sessionId: sid);
        for (int i = 0; i < 3; i++)
            await SeedVisitAsync("Tomb", 80, 10000 + i * 2000, 10000 + (i + 1) * 2000, sessionId: sid);

        var result = await _repo.GetLevelTierListAsync("TestChar");
        Assert.Equal(2, result.Count);
        Assert.Equal(80, result[0].AreaLevel); // Higher XP = first
        Assert.Equal(79, result[1].AreaLevel);
    }

    [Fact]
    public async Task LevelTier_BelowMinVisits_Excluded()
    {
        var sid = await CreateSessionAsync();
        await SeedVisitAsync("Crypt", 79, 1000, 2000, sessionId: sid);
        await SeedVisitAsync("Tomb", 79, 2000, 3000, sessionId: sid);

        var result = await _repo.GetLevelTierListAsync("TestChar");
        Assert.Empty(result);
    }

    // ===== GetModTierListAsync =====

    [Fact]
    public async Task ModTier_EmptyData_ReturnsEmpty()
    {
        await CreateSessionAsync();
        var result = await _repo.GetModTierListAsync("TestChar");
        Assert.Empty(result);
    }

    [Fact]
    public async Task ModTier_ExcludesContentFlags()
    {
        var sid = await CreateSessionAsync();
        var contentMods = new List<GameMapMod>
        {
            new("ContentFlag3", "ContentFlag", 7252, 1),
        };
        for (int i = 0; i < 4; i++)
            await SeedVisitWithModsAsync("Crypt", 80, i * 1000, (i + 1) * 1000, contentMods, sessionId: sid);

        var result = await _repo.GetModTierListAsync("TestChar");
        Assert.Empty(result); // ContentFlags excluded
    }

    [Fact]
    public async Task ModTier_ExcludesAtlasPassives()
    {
        var sid = await CreateSessionAsync();
        var passiveMods = new List<GameMapMod>
        {
            new("AbyssMonsterEffectiveness", "AtlasPassive", 24483, 25),
        };
        for (int i = 0; i < 4; i++)
            await SeedVisitWithModsAsync("Crypt", 80, i * 1000, (i + 1) * 1000, passiveMods, sessionId: sid);

        var result = await _repo.GetModTierListAsync("TestChar");
        Assert.Empty(result);
    }

    [Fact]
    public async Task ModTier_DeltaCalculation()
    {
        var sid = await CreateSessionAsync();

        // 3 visits WITHOUT PackSize: 1000 XP each
        for (int i = 0; i < 3; i++)
            await SeedVisitWithModsAsync("Crypt", 80, i * 1000, (i + 1) * 1000, [], sessionId: sid);

        // 3 visits WITH PackSize: 2000 XP each (higher XP/hr)
        var packSizeMods = new List<GameMapMod> { new("PackSize", "MapMod", 1028, 48) };
        for (int i = 0; i < 3; i++)
            await SeedVisitWithModsAsync("Tomb", 80, 10000 + i * 2000, 10000 + (i + 1) * 2000, packSizeMods, sessionId: sid);

        var result = await _repo.GetModTierListAsync("TestChar");
        Assert.Single(result);
        Assert.Equal("PackSize", result[0].ModName);
        Assert.True(result[0].XpDeltaPercent > 0, "PackSize should have positive delta");
    }

    [Fact]
    public async Task ModTier_BelowMinVisits_Excluded()
    {
        var sid = await CreateSessionAsync();
        var mods = new List<GameMapMod> { new("PackSize", "MapMod", 1028, 48) };

        // Only 2 visits with this mod
        await SeedVisitWithModsAsync("Crypt", 80, 1000, 2000, mods, sessionId: sid);
        await SeedVisitWithModsAsync("Crypt", 80, 2000, 3000, mods, sessionId: sid);
        // Need a third without mod to have any global baseline
        await SeedVisitAsync("Tomb", 80, 5000, 6000, sessionId: sid);

        var result = await _repo.GetModTierListAsync("TestChar");
        Assert.Empty(result); // Below threshold
    }

    [Fact]
    public async Task ModTier_RankedByDelta()
    {
        var sid = await CreateSessionAsync();

        // 3 baseline visits: 1000 XP each
        for (int i = 0; i < 3; i++)
            await SeedVisitWithModsAsync("Base", 80, i * 1000, (i + 1) * 1000, [], sessionId: sid);

        // 3 visits with GoodMod: 3000 XP each
        var goodMods = new List<GameMapMod> { new("GoodMod", "MapMod", 9999, 50) };
        for (int i = 0; i < 3; i++)
            await SeedVisitWithModsAsync("Good", 80, 20000 + i * 3000, 20000 + (i + 1) * 3000, goodMods, sessionId: sid);

        // 3 visits with BadMod: 500 XP each
        var badMods = new List<GameMapMod> { new("BadMod", "MonsterMod", 8888, 50) };
        for (int i = 0; i < 3; i++)
            await SeedVisitWithModsAsync("Bad", 80, 40000 + i * 500, 40000 + (i + 1) * 500, badMods, sessionId: sid);

        var result = await _repo.GetModTierListAsync("TestChar");
        Assert.Equal(2, result.Count);
        Assert.Equal("GoodMod", result[0].ModName); // Highest delta first
        Assert.Equal("BadMod", result[1].ModName);
        Assert.True(result[0].XpDeltaPercent > 0);
        Assert.True(result[1].XpDeltaPercent < 0);
    }

    [Fact]
    public async Task ModTier_WrongCharacter_ReturnsEmpty()
    {
        var sid = await CreateSessionAsync("OtherChar");
        var mods = new List<GameMapMod> { new("PackSize", "MapMod", 1028, 48) };
        for (int i = 0; i < 4; i++)
            await SeedVisitWithModsAsync("Crypt", 80, i * 1000, (i + 1) * 1000, mods, sessionId: sid);

        var result = await _repo.GetModTierListAsync("TestChar");
        Assert.Empty(result);
    }

    // ===== Helper: TestDbContextFactory =====

    private class TestDbContextFactory : IDbContextFactory<SiftDbContext>
    {
        private readonly DbContextOptions<SiftDbContext> _options;
        public TestDbContextFactory(DbContextOptions<SiftDbContext> options) => _options = options;
        public SiftDbContext CreateDbContext() => new SiftDbContext(_options);
        public Task<SiftDbContext> CreateDbContextAsync(CancellationToken ct = default)
            => Task.FromResult(new SiftDbContext(_options));
    }
}
