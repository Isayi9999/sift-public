using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data;
using Sift.Data.Entities;
using Sift.UI.Pages;
using Xunit;

namespace Sift.UI.Tests;

public class LevelingPageTests : BunitContext
{
    public LevelingPageTests()
    {
        Services.AddSingleton<IMemoryReaderSettingsService>(new StubMemoryReaderSettingsService(true));
    }

    [Fact]
    public void CompletingFilteredReward_DoesNotLeaveNextVisibleRewardChecked()
    {
        Services.AddSingleton<IXpTrackingService>(new StubXpTrackingService { ActiveCharacter = "Tester" });
        Services.AddSingleton<ICharacterApiClient>(new StubCharacterApiClient());
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"LevelingPage_{Guid.NewGuid()}"));

        var cut = Render<Leveling>();

        cut.FindAll("button.leveling-chip")
            .Single(button => button.TextContent.Trim() == "Support Gems")
            .Click();

        var initialRows = cut.FindAll("article.leveling-reward-row").Count;
        Assert.True(initialRows > 1);

        cut.Find("article.leveling-reward-row input[type=checkbox]").Change(true);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(initialRows - 1, cut.FindAll("article.leveling-reward-row").Count);
            Assert.Empty(cut.FindAll("article.leveling-reward-row input[checked]"));
        });
    }

    [Fact]
    public void AutoZoneToggle_FiltersRewardsToCurrentZone()
    {
        Services.AddSingleton<IXpTrackingService>(new StubXpTrackingService
        {
            ActiveCharacter = "Tester",
            CurrentZone = "G2 4 3",
            CurrentSession = new XpSessionState
            {
                CharacterName = "Tester",
                Level = 22,
                CurrentXp = 100_000,
                SessionStart = DateTimeOffset.UtcNow
            }
        });
        Services.AddSingleton<ICharacterApiClient>(new StubCharacterApiClient());
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"LevelingPage_{Guid.NewGuid()}"));

        var cut = Render<Leveling>();

        Assert.Contains("Current zone", cut.Markup);
        Assert.Contains("Buried Shrines", cut.Markup);

        cut.Find(".leveling-auto-zone-toggle input[type=checkbox]").Change(true);

        cut.WaitForAssertion(() =>
        {
            var headings = cut.FindAll("button.leveling-zone-heading");
            var heading = Assert.Single(headings);
            Assert.Contains("Buried Shrines", heading.TextContent);
            Assert.DoesNotContain("Clearfell", cut.Markup);
        });
    }

    [Fact]
    public void PersistedAutoZoneSetting_FiltersRewardsToCurrentZone()
    {
        var dbName = $"LevelingPage_{Guid.NewGuid()}";
        var dbRoot = new InMemoryDatabaseRoot();
        SeedSetting(dbName, dbRoot, "Leveling.AutoZone", "true");

        Services.AddSingleton<IXpTrackingService>(new StubXpTrackingService
        {
            ActiveCharacter = "Tester",
            CurrentZone = "G2 4 3",
            CurrentSession = new XpSessionState
            {
                CharacterName = "Tester",
                Level = 22,
                CurrentXp = 100_000,
                SessionStart = DateTimeOffset.UtcNow
            }
        });
        Services.AddSingleton<ICharacterApiClient>(new StubCharacterApiClient());
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase(dbName, dbRoot));

        var cut = Render<Leveling>();

        cut.WaitForAssertion(() =>
        {
            var heading = Assert.Single(cut.FindAll("button.leveling-zone-heading"));
            Assert.Contains("Buried Shrines", heading.TextContent);
            Assert.DoesNotContain("Clearfell", cut.Markup);
            Assert.True(cut.Find(".leveling-auto-zone-toggle input[type=checkbox]").HasAttribute("checked"));
        });
    }

    [Fact]
    public void CurrentZoneRow_RemainsVisibleWhenZoneIsNotDetected()
    {
        Services.AddSingleton<IXpTrackingService>(new StubXpTrackingService
        {
            ActiveCharacter = "Tester",
            CurrentSession = new XpSessionState
            {
                CharacterName = "Tester",
                Level = 22,
                CurrentXp = 100_000,
                SessionStart = DateTimeOffset.UtcNow
            }
        });
        Services.AddSingleton<ICharacterApiClient>(new StubCharacterApiClient());
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"LevelingPage_{Guid.NewGuid()}"));

        var cut = Render<Leveling>();

        Assert.Contains("Current zone", cut.Markup);
        Assert.Contains("Not detected", cut.Markup);
        Assert.True(cut.Find(".leveling-auto-zone-toggle input[type=checkbox]").HasAttribute("disabled"));
    }

    [Fact]
    public void GemRewardRows_ShowLevelOnlyInLevelBadge()
    {
        Services.AddSingleton<IXpTrackingService>(new StubXpTrackingService { ActiveCharacter = "Tester" });
        Services.AddSingleton<ICharacterApiClient>(new StubCharacterApiClient());
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"LevelingPage_{Guid.NewGuid()}"));

        var cut = Render<Leveling>();

        Assert.Contains(cut.FindAll(".leveling-gem-level"), badge => badge.TextContent.Trim() == "Lvl 1");
        Assert.DoesNotContain(cut.FindAll(".leveling-reward-title"), title => title.TextContent.Contains("(Level", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SelectedCharacter_StartsLiveTracking()
    {
        var tracking = new StubXpTrackingService { ActiveCharacter = "Tester" };
        Services.AddSingleton<IXpTrackingService>(tracking);
        Services.AddSingleton<ICharacterApiClient>(new StubCharacterApiClient());
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"LevelingPage_{Guid.NewGuid()}"));

        Render<Leveling>();

        Assert.Equal(1, tracking.StartTrackingCalls);
        Assert.Equal("Tester", tracking.LastStartedCharacter);
    }

    [Fact]
    public void AlreadyTrackingSelectedCharacter_DoesNotRestartTracking()
    {
        var tracking = new StubXpTrackingService
        {
            ActiveCharacter = "Tester",
            IsTrackingValue = true
        };
        Services.AddSingleton<IXpTrackingService>(tracking);
        Services.AddSingleton<ICharacterApiClient>(new StubCharacterApiClient());
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"LevelingPage_{Guid.NewGuid()}"));

        Render<Leveling>();

        Assert.Equal(0, tracking.StartTrackingCalls);
    }

    private sealed class StubOAuthService : IOAuthService
    {
        public bool IsAuthorizedForStash => false;
        public bool IsAuthorizedForCharacters => false;
        public Task<bool> StartAuthorizationAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> RefreshTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class StubCharacterApiClient : ICharacterApiClient
    {
        public Task<IReadOnlyList<CharacterSummary>> GetCharactersAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CharacterSummary>>([]);

        public Task<CharacterDetail> GetCharacterAsync(string name, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubXpTrackingService : IXpTrackingService
    {
        public bool IsTracking => IsTrackingValue;
        public bool IsTrackingValue { get; init; }
        public bool IsGameConnected => false;
        public string? ActiveCharacter { get; init; }
        public string? CurrentZone { get; init; }
        public int CurrentAreaLevel => 0;
        public bool CurrentMapCompleted => false;
        public IReadOnlyList<GameMapMod>? CurrentMapMods => null;
        public XpSessionState? CurrentSession { get; init; }
        public string? CurrentSessionLabel => null;
        public IReadOnlyList<ActivityEvent> Events => [];
        public int CurrentLevelDelta => 0;
        public int StartTrackingCalls { get; private set; }
        public string? LastStartedCharacter { get; private set; }

        public Task StartTrackingAsync(string characterName, string? sessionLabel = null, CancellationToken ct = default)
        {
            StartTrackingCalls++;
            LastStartedCharacter = characterName;
            return Task.CompletedTask;
        }
        public Task StartNewSessionAsync(string? sessionLabel = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task SetCurrentSessionLabelAsync(string? sessionLabel, CancellationToken ct = default) => Task.CompletedTask;
        public Task RenameSessionAsync(int sessionId, string? sessionLabel, CancellationToken ct = default) => Task.CompletedTask;
        public void StopTracking() { }
        public Task<IReadOnlyList<ZoneXpSummary>> GetZoneStatsAsync(CancellationToken ct = default) => Empty<ZoneXpSummary>();
        public Task<IReadOnlyList<SessionSummary>> GetSessionHistoryAsync(string characterName, CancellationToken ct = default) => Empty<SessionSummary>();
        public Task<IReadOnlyList<ZoneXpSummary>> GetAllTimeZoneStatsAsync(string characterName, CancellationToken ct = default) => Empty<ZoneXpSummary>();
        public Task<IReadOnlyList<ModEffectiveness>> GetModEffectivenessAsync(string characterName, CancellationToken ct = default) => Empty<ModEffectiveness>();
        public Task<IReadOnlyList<MapTierEntry>> GetMapTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default) => Empty<MapTierEntry>();
        public Task<IReadOnlyList<LevelTierEntry>> GetLevelTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default) => Empty<LevelTierEntry>();
        public Task<IReadOnlyList<ModTierEntry>> GetModTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default) => Empty<ModTierEntry>();
        public Task<IReadOnlyList<int>> GetAvailableDeltasAsync(string characterName, CancellationToken ct = default) => Empty<int>();
        public Task<Dictionary<string, IReadOnlyList<ZoneVisitMods>>> GetZoneModsAsync(CancellationToken ct = default) => Task.FromResult(new Dictionary<string, IReadOnlyList<ZoneVisitMods>>());
        public Task<IReadOnlyList<MapRunSummary>> GetMapRunsAsync(CancellationToken ct = default) => Empty<MapRunSummary>();
        public Task<IReadOnlyList<SessionLootSummary>> GetSessionLootAsync(string characterName, CancellationToken ct = default) => Empty<SessionLootSummary>();
        public Task<IReadOnlyList<UnknownInventoryItemObservation>> GetUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default) => Empty<UnknownInventoryItemObservation>();
        public Task ClearUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteMapRunAsync(MapRunSummary run, CancellationToken ct = default) => Task.CompletedTask;

        public event Action<XpSessionState>? SessionUpdated;
        public event Action<ActivityEvent>? ActivityOccurred;

        private static Task<IReadOnlyList<T>> Empty<T>() => Task.FromResult<IReadOnlyList<T>>([]);
    }

    private sealed class StubMemoryReaderSettingsService : IMemoryReaderSettingsService
    {
        public StubMemoryReaderSettingsService(bool enabled)
        {
            Current = new MemoryReaderSettings(enabled, enabled ? DateTimeOffset.UtcNow : null);
        }

        public MemoryReaderSettings Current { get; private set; }
        public bool IsMemoryReadingEnabled => Current.CanReadMemory;
        public event Action<MemoryReaderSettings>? Changed;

        public Task<MemoryReaderSettings> LoadAsync(CancellationToken ct = default) => Task.FromResult(Current);

        public Task<MemoryReaderSettings> SetMemoryReadingEnabledAsync(bool enabled, CancellationToken ct = default)
        {
            Current = new MemoryReaderSettings(enabled, enabled ? DateTimeOffset.UtcNow : Current.RiskAcknowledgedAt);
            Changed?.Invoke(Current);
            return Task.FromResult(Current);
        }
    }

    private static void SeedSetting(string dbName, InMemoryDatabaseRoot dbRoot, string key, string value)
    {
        var options = new DbContextOptionsBuilder<SiftDbContext>()
            .UseInMemoryDatabase(dbName, dbRoot)
            .Options;

        using var db = new SiftDbContext(options);
        db.Database.EnsureCreated();
        db.Settings.Add(new SettingEntity { Key = key, Value = value });
        db.SaveChanges();
    }
}
