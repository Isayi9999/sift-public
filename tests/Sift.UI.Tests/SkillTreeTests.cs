using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Sift.UI.Layout;
using Sift.UI.Pages;
using Xunit;

namespace Sift.UI.Tests;

public class SkillTreeTests : BunitContext
{
    [Fact]
    public void RendersViewerShell()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var characterApi = RegisterSkillTreeServices();

        var cut = Render<SkillTree>();

        Assert.Contains("Skill Tree", cut.Markup);
        Assert.Contains("Equipment", cut.Markup);
        Assert.Contains("Load Tree", cut.Markup);
        Assert.Contains("Search nodes or stats", cut.Markup);
        Assert.Contains("Witch / Sorceress", cut.Markup);
        Assert.Contains("Anointable", cut.Markup);
        Assert.Contains("skill-tree-canvas", cut.Markup);
        Assert.DoesNotContain("Siege Crossbow", cut.Markup);
        Assert.Equal(0, characterApi.CharacterListCalls);
        Assert.Equal(0, characterApi.CharacterDetailCalls);
    }

    [Fact]
    public void LoadsEquipmentOnlyAfterExplicitCharacterLoad()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var characterApi = RegisterSkillTreeServices();

        var cut = Render<SkillTree>();

        cut.Find(".skill-tree-character-head button").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Tester - Lv 82 Mercenary", cut.Markup);
            Assert.DoesNotContain("Siege Crossbow", cut.Markup);
            Assert.Equal(1, characterApi.CharacterListCalls);
            Assert.Equal(0, characterApi.CharacterDetailCalls);
        });

        cut.Find(".skill-tree-character-controls button").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Siege Crossbow", cut.Markup);
            Assert.Equal(1, characterApi.CharacterDetailCalls);
        });
    }

    [Fact]
    public void MainNavigationHidesSkillTreeNode()
    {
        RegisterLayoutServices();

        var cut = Render<MainLayout>(parameters => parameters.Add(
            layout => layout.Body,
            builder => builder.AddContent(0, "Body")));

        Assert.DoesNotContain("Skill Tree", cut.Markup);
        Assert.DoesNotContain("href=\"skill-tree\"", cut.Markup);
        Assert.DoesNotContain("href=\"/skill-tree\"", cut.Markup);
    }

    private void RegisterLayoutServices()
    {
        Services.AddSingleton<IUpdateNotificationService>(new StubUpdateNotificationService());
        Services.AddSingleton<ISettingsWindowService>(new StubSettingsWindowService());
        Services.AddSingleton<IGameMemoryReader>(new NullGameMemoryReader());
        Services.AddSingleton<IMemoryReaderSettingsService>(new StubMemoryReaderSettingsService(false));
        Services.AddSingleton<IGggRateLimiter>(new StubRateLimiter());
    }

    private StubCharacterApiClient RegisterSkillTreeServices()
    {
        var characterApi = new StubCharacterApiClient();
        Services.AddSingleton<ICharacterApiClient>(characterApi);
        Services.AddSingleton<IOAuthService>(new StubOAuthService());
        return characterApi;
    }

    private sealed class StubUpdateNotificationService : IUpdateNotificationService
    {
        public string CurrentVersion => "test";
        public string? PendingVersion => null;
        public bool IsUpdateReady => false;
        public void RestartToUpdate() { }
    }

    private sealed class StubSettingsWindowService : ISettingsWindowService
    {
        public event Action<string>? NavigationRequested;
        public void RequestClose() { }
    }

    private sealed class StubRateLimiter : IGggRateLimiter
    {
        public Task AcquireAsync(RequestPriority priority = RequestPriority.Normal, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public RateLimitStatus CurrentStatus { get; } = new(0, 0, 0, false);
        public event Action<RateLimitStatus>? StatusChanged;
        public IReadOnlyDictionary<string, RuleRateLimitStatus> RuleStatuses { get; } =
            new Dictionary<string, RuleRateLimitStatus>();
        public event Action<RuleRateLimitStatus>? RuleStatusChanged;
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

    private sealed class StubCharacterApiClient : ICharacterApiClient
    {
        public int CharacterListCalls { get; private set; }
        public int CharacterDetailCalls { get; private set; }

        public Task<IReadOnlyList<CharacterSummary>> GetCharactersAsync(CancellationToken ct = default)
        {
            CharacterListCalls++;
            return Task.FromResult<IReadOnlyList<CharacterSummary>>(
                [new CharacterSummary("Tester", "Mercenary", 82, 1_000_000, "Dawn of the Hunt")]);
        }

        public Task<CharacterDetail> GetCharacterAsync(string name, CancellationToken ct = default)
        {
            CharacterDetailCalls++;
            return Task.FromResult(new CharacterDetail(
                name,
                "Mercenary",
                82,
                1_000_000,
                "Dawn of the Hunt",
                false,
                [
                    new CharacterItem
                    {
                        Id = "weapon-1",
                        Name = "Foe Needle",
                        TypeLine = "Siege Crossbow",
                        InventoryId = "Weapon",
                        Rarity = "Rare",
                        ItemLevel = 82,
                        ExplicitMods = ["Adds 1 to 10 Lightning Damage"]
                    }
                ],
                [],
                []));
        }
    }

    private sealed class StubOAuthService : IOAuthService
    {
        public bool IsAuthorizedForStash => true;
        public bool IsAuthorizedForCharacters => true;
        public Task<bool> StartAuthorizationAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> RefreshTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
