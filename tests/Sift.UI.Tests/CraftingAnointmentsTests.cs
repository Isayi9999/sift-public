using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data;
using Sift.UI.Pages;
using Xunit;

namespace Sift.UI.Tests;

public class CraftingAnointmentsTests : BunitContext
{
    [Fact]
    public void Renders_SearchableAnointmentsAsCraftingSubpage()
    {
        RegisterServices([
            new AnointmentDefinition
            {
                Id = "Infused_Flesh",
                Name = "Infused Flesh",
                Stats = ["+20 to maximum Life", "8% of Damage taken Recouped as Life"],
                Emotions =
                [
                    new AnointmentEmotion { Name = "Greed", ItemName = "Diluted Liquid Greed" },
                    new AnointmentEmotion { Name = "Envy", ItemName = "Liquid Envy" },
                    new AnointmentEmotion { Name = "Envy", ItemName = "Liquid Envy" },
                ],
            },
            new AnointmentDefinition
            {
                Id = "Projectile_Work",
                Name = "Projectile Work",
                Stats = ["20% increased Projectile Damage"],
                Emotions =
                [
                    new AnointmentEmotion { Name = "Ire", ItemName = "Diluted Liquid Ire" },
                    new AnointmentEmotion { Name = "Ire", ItemName = "Diluted Liquid Ire" },
                    new AnointmentEmotion { Name = "Ire", ItemName = "Diluted Liquid Ire" },
                ],
            },
        ]);

        var cut = Render<CraftingAnointments>();
        cut.WaitForState(() => cut.Markup.Contains("craft-anoint-search"));

        cut.Find(".craft-anoint-search").Input("recoup");

        Assert.Contains("Anointment Checker", cut.Markup);
        Assert.Contains("Infused Flesh", cut.Markup);
        Assert.Contains("Diluted Greed", cut.Markup);
        Assert.Contains("Envy", cut.Markup);
        Assert.Contains("~3", cut.Markup);
        Assert.DoesNotContain("Projectile Work", cut.Markup);

        cut.Find(".craft-anoint-clear").Click();

        Assert.Contains("Projectile Work", cut.Markup);
        Assert.Contains("2 shown", cut.Markup);
    }

    private void RegisterServices(List<AnointmentDefinition> anointments)
    {
        Services.AddSingleton<ICraftingDataService>(new StubCraftingDataService
        {
            IsInit = true,
            Anointments = anointments,
        });
        Services.AddSingleton<IPricingCacheRepository>(new StubPricingCacheRepository());
        Services.AddSingleton<ICurrencyDisplayService>(new StubCurrencyDisplayService());
        Services.AddDbContext<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"SiftAnointTest_{Guid.NewGuid()}"));
    }

    private class StubCraftingDataService : ICraftingDataService
    {
        public bool IsInit { get; set; }
        public List<AnointmentDefinition> Anointments { get; set; } = [];

        public Task InitializeAsync(CancellationToken ct = default)
        {
            IsInit = true;
            return Task.CompletedTask;
        }

        public List<ModDefinition> GetEligibleMods(CraftableItem item, ModSlotType slotType, int? minModLevel = null) => [];
        public List<ModDefinition> GetModPool(string baseItemId, int itemLevel, ModSlotType? slotType = null, int? minModLevel = null) => [];
        public CurrencyDefinition? GetCurrency(string currencyId) => null;
        public List<CurrencyDefinition> GetCurrencyTiers(CurrencyMechanic mechanic) => [];
        public List<OmenDefinition> GetOmens() => [];
        public List<OmenDefinition> GetOmensForCurrency(string currencyName) => [];
        public OmenDefinition? GetOmenByEffect(OmenEffect effect) => null;
        public List<EssenceDefinition> GetEssences() => [];
        public List<AnointmentDefinition> GetAnointments() => Anointments;
        public List<EssenceDefinition> FindEssenceForMod(string modGroup, string? itemClass = null) => [];
        public List<ModDefinition> GetDesecratableModPool(CraftableItem item, ModSlotType slotType) => [];
        public List<ModDefinition> GetLichModsForItem(CraftableItem item) => [];
        public List<ModDefinition> GetEssenceModsForItem(CraftableItem item) => [];
        public decimal GetMarketPrice(string itemName) => itemName switch
        {
            "Divine Orb" => 150m,
            "Diluted Liquid Greed" => 1m,
            "Liquid Envy" => 1m,
            "Diluted Liquid Ire" => 1m,
            _ => 1m,
        };
        public bool HasMarketPrices => true;
        public Task UpdateMarketPricesAsync(string league, CancellationToken ct = default) => Task.CompletedTask;
        public List<CraftingBaseItem> GetCraftableBases() => [];
        public CraftingBaseItem? GetBaseItem(string baseItemId) => null;
        public CraftingBaseItem? FindBaseItem(string baseName, string itemClass) => null;
        public CraftingBaseItem? FindBaseItemBySubstring(string text, string itemClass) => null;
        public int TotalModCount => 0;
        public DateTime? LastUpdated => DateTime.UtcNow;
        public bool IsInitialized => IsInit;
    }

    private class StubPricingCacheRepository : IPricingCacheRepository
    {
        public Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(string league, PricingCategory category, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CachedPriceEntry>>([]);

        public Task SaveEntriesAsync(string league, PricingCategory category, IReadOnlyList<CachedPriceEntry> entries, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<DateTimeOffset?> GetLastFetchTimeAsync(string league, PricingCategory category, CancellationToken ct = default) =>
            Task.FromResult<DateTimeOffset?>(null);
    }

    private class StubCurrencyDisplayService : ICurrencyDisplayService
    {
        public bool IsDivinePrimary => false;
        public decimal DivinePrice => 150m;
        public string PrimaryCurrency => "Chaos Orb";
        public string PrimaryAlt => "c";
        public void Toggle() { }
        public void UpdateDivinePrice(decimal chaosPerDivine) { }
        public void UpdateCurrencyIcons(IDictionary<string, string> icons) { }
        public string DisplayCost(decimal chaosCost) => chaosCost >= 1000 ? $"{chaosCost / 1000:F1}k" : $"{chaosCost:F0}";
        public string? CurrencyIcon(string currencyName) => null;
        public event Action? OnChanged;
    }
}
