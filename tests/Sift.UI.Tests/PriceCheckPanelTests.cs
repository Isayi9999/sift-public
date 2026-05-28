using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Sift.Data;
using Sift.UI.Components;
using Xunit;

namespace Sift.UI.Tests;

public class PriceCheckPanelTests : BunitContext
{
    [Fact]
    public void AutoSearch_DisplaysResultsAfterClearingPreviousResult()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var overlayState = new OverlayStateService();
        var priceCheck = new DelayedPriceCheckService();
        RegisterServices(overlayState, priceCheck);

        var cut = Render<PriceCheckPanel>();

        overlayState.ShowFilters(new PriceCheckContext
        {
            League = "Standard",
            Item = new ParsedItem
            {
                Name = "Rift Shelter",
                TypeLine = "Votive Raiment",
                Rarity = ItemRarity.Rare
            },
            ModFilters =
            [
                new ModFilterEntry
                {
                    StatId = "explicit.stat_123",
                    ModText = "+50 to maximum Life",
                    Value = 50
                }
            ]
        });

        cut.WaitForAssertion(() => Assert.Contains("(1 found)", cut.Markup));
        Assert.Equal(1, priceCheck.SearchCalls);
    }

    [Fact]
    public void OperatorButtons_CycleThroughMinMaxAndExact()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var overlayState = new OverlayStateService();
        RegisterServices(overlayState, new DelayedPriceCheckService(delayMs: 0));

        var cut = Render<PriceCheckPanel>();

        overlayState.ShowFilters(new PriceCheckContext
        {
            League = "Standard",
            Item = new ParsedItem
            {
                Name = "Rift Shelter",
                TypeLine = "Votive Raiment",
                Rarity = ItemRarity.Rare,
                ItemLevel = 75,
                Armour = 100,
                Evasion = 90,
                EnergyShield = 80,
                Sockets = 2
            },
            ItemLevelEnabled = true,
            ItemLevelMin = 75,
            ArmourEnabled = true,
            ArmourMin = 100,
            EvasionEnabled = true,
            EvasionMin = 90,
            EnergyShieldEnabled = true,
            EnergyShieldMin = 80,
            SocketsEnabled = true,
            SocketsMin = 2,
            ModFilters =
            [
                new ModFilterEntry
                {
                    StatId = "explicit.stat_123",
                    ModText = "+50 to maximum Life",
                    Value = 50
                }
            ]
        });

        cut.WaitForAssertion(() =>
        {
            var buttons = cut.FindAll("button.mod-filter-operator");
            Assert.Equal(6, buttons.Count);
            Assert.All(buttons, b => Assert.Equal(">=", b.TextContent.Trim()));
        });

        ClickAllOperatorButtons(cut);

        Assert.All(cut.FindAll("button.mod-filter-operator"), b => Assert.Equal("<=", b.TextContent.Trim()));

        ClickAllOperatorButtons(cut);

        Assert.All(cut.FindAll("button.mod-filter-operator"), b => Assert.Equal("=", b.TextContent.Trim()));

        ClickAllOperatorButtons(cut);

        Assert.All(cut.FindAll("button.mod-filter-operator"), b => Assert.Equal(">=", b.TextContent.Trim()));
    }

    private static void ClickAllOperatorButtons(IRenderedComponent<PriceCheckPanel> cut)
    {
        var count = cut.FindAll("button.mod-filter-operator").Count;
        for (var i = 0; i < count; i++)
            cut.FindAll("button.mod-filter-operator")[i].Click();
    }

    private void RegisterServices(IOverlayStateService overlayState, IPriceCheckService priceCheck)
    {
        Services.AddSingleton(overlayState);
        Services.AddSingleton(priceCheck);
        Services.AddSingleton<IStatDataService>(new StubStatDataService());
        Services.AddSingleton<IOverlayWindowService>(new StubOverlayWindowService());
        Services.AddSingleton<ITrendAdvisor>(new StubTrendAdvisor());
        Services.AddSingleton<ICurrencyDisplayService>(new StubCurrencyDisplayService());
        Services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"PriceCheckPanel_{Guid.NewGuid()}"));
    }

    private sealed class DelayedPriceCheckService : IPriceCheckService
    {
        private readonly int _delayMs;
        public int SearchCalls { get; private set; }

        public DelayedPriceCheckService(int delayMs = 50)
        {
            _delayMs = delayMs;
        }

        public Task<PriceCheckContext?> PrepareAsync(
            string clipboardText,
            string league,
            double statThreshold = 0.9,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<PriceCheckContext?>(null);

        public async Task<PriceCheckResult> SearchAsync(
            PriceCheckContext context,
            RequestPriority priority = RequestPriority.High,
            CancellationToken cancellationToken = default)
        {
            SearchCalls++;
            if (_delayMs > 0)
                await Task.Delay(_delayMs, cancellationToken);
            return new PriceCheckResult
            {
                TotalResultCount = 1,
                Confidence = PriceConfidence.Low,
                Groups = [new TradeListingGroup(new PriceAmount(10, "chaos"), 1)]
            };
        }
    }

    private sealed class StubStatDataService : IStatDataService
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ResolvedMod? ResolveModText(string modText) => null;
        public string? GetCurrencyImageUrl(string currencyId) => null;
        public string? ResolveModTemplate(string modTemplateText) => null;
        public IReadOnlyList<(string StatId, string Text)> SearchStats(string searchText, int maxResults = 20) => [];
    }

    private sealed class StubOverlayWindowService : IOverlayWindowService
    {
        public int ToastDurationSeconds { get; set; }
        public bool SoundEnabled { get; set; }
        public void ResizeHeight(double height) { }
        public void ResizeWidth(double width) { }
        public void ShowCentered() { }
        public void ShowValueAlert(string itemName, ItemRarity rarity, double amount, string currency) { }
    }

    private sealed class StubTrendAdvisor : ITrendAdvisor
    {
        public Task<IReadOnlyList<ScoredCurrency>> GetScoredCurrenciesAsync(
            string league,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScoredCurrency>>([]);
    }

    private sealed class StubCurrencyDisplayService : ICurrencyDisplayService
    {
        public bool IsDivinePrimary => false;
        public decimal DivinePrice => 0;
        public string PrimaryCurrency => "Chaos Orb";
        public string PrimaryAlt => "c";
        public void Toggle() { }
        public void UpdateDivinePrice(decimal chaosPerDivine) { }
        public void UpdateCurrencyIcons(IDictionary<string, string> icons) { }
        public string DisplayCost(decimal chaosCost) => chaosCost.ToString("F0");
        public string? CurrencyIcon(string currencyName) => null;
        public event Action? OnChanged;
    }
}
