using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CurrencyMarketPulseServiceTests
{
    [Fact]
    public async Task GetPulseAsync_InitializesPricingAndIncludesRequestedLeagueBasket()
    {
        var pricing = new FakePricingDataService();
        var cache = new FakePricingCache(
        [
            Entry("Divine Orb", 170, [150, 155, 160, 165, 170]),
            Entry("Exalted Orb", 7.5, [6, 6.5, 7, 7.2, 7.5]),
            Entry("Orb of Alchemy", 0.08, [0.05, 0.06, 0.07, 0.08, 0.08]),
            Entry("Armourer's Scrap", 0.02, [0.01, 0.012, 0.015, 0.018, 0.02]),
            Entry("Blacksmith's Whetstone", 0.03, [0.02, 0.022, 0.025, 0.03, 0.03]),
            Entry("Gemcutter's Prism", 1.2, [0.7, 0.8, 1.0, 1.1, 1.2]),
            Entry("Vaal Orb", 0.9, [0.7, 0.75, 0.8, 0.85, 0.9]),
            Entry("Orb of Annulment", 3.5, [2.5, 2.7, 3.0, 3.3, 3.5]),
            Entry("Orb of Chance", 0.15, [0.11, 0.12, 0.13, 0.14, 0.15]),
        ]);

        var service = new CurrencyMarketPulseService(pricing, cache);
        var snapshot = await service.GetPulseAsync("Test League");

        Assert.Equal(1, pricing.InitializeCalls);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Orb of Alchemy" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Armourer's Scrap" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Blacksmith's Whetstone" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Gemcutter's Prism" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Vaal Orb" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Orb of Annulment" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Orb of Chance" && i.HasData);
    }

    [Fact]
    public async Task GetPulseAsync_IncludesAllJewellerOrbVariantsFoundInCache()
    {
        var service = new CurrencyMarketPulseService(
            new FakePricingDataService(),
            new FakePricingCache(
            [
                Entry("Exalted Orb", 8, [8, 8]),
                Entry("Lesser Jeweller's Orb", 0.6, [0.5, 0.6]),
                Entry("Greater Jeweller's Orb", 3, [2.5, 3]),
                Entry("Perfect Jeweller's Orb", 12, [10, 12]),
                Entry("Experimental Jeweller's Orb", 20, [18, 20]),
            ]));

        var snapshot = await service.GetPulseAsync("Test League");

        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Lesser Jeweller's Orb" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Greater Jeweller's Orb" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Perfect Jeweller's Orb" && i.HasData);
        Assert.Contains(snapshot.Items, i => i.CurrencyName == "Experimental Jeweller's Orb" && i.HasData);
    }

    [Fact]
    public async Task GetPulseAsync_ComputesAnchorRelationships()
    {
        var service = new CurrencyMarketPulseService(
            new FakePricingDataService(),
            new FakePricingCache(
            [
                Entry("Divine Orb", 160, [150, 160]),
                Entry("Exalted Orb", 8, [7, 8]),
                Entry("Orb of Alchemy", 0.25, [0.2, 0.25]),
            ]));

        var snapshot = await service.GetPulseAsync("Test League");
        var alchemy = snapshot.Items.Single(i => i.CurrencyName == "Orb of Alchemy");

        Assert.Equal(8, snapshot.ChaosPerExalted);
        Assert.Equal(160, snapshot.ChaosPerDivine);
        Assert.Equal(20, snapshot.ExaltedPerDivine);
        Assert.Equal(0.03125, alchemy.ExaltedValue);
        Assert.Equal(0.0015625, alchemy.DivineValue);
    }

    [Fact]
    public async Task GetPulseAsync_KeepsMissingTrackedCurrenciesVisible()
    {
        var service = new CurrencyMarketPulseService(
            new FakePricingDataService(),
            new FakePricingCache([Entry("Exalted Orb", 8, [8, 8])]));

        var snapshot = await service.GetPulseAsync("Test League");
        var chance = snapshot.Items.Single(i => i.CurrencyName == "Orb of Chance");

        Assert.False(chance.HasData);
        Assert.Equal("No poe.ninja data cached for this currency yet.", chance.Reasoning);
    }

    private static CachedPriceEntry Entry(string name, double chaos, double[] sparkline) =>
        new()
        {
            Name = name,
            ChaosValue = chaos,
            SparklineData = sparkline,
            TotalChange = sparkline[^1] - sparkline[0]
        };

    private sealed class FakePricingDataService : IPricingDataService
    {
        public int InitializeCalls { get; private set; }

        public Task InitializeAsync(string league, CancellationToken ct = default)
        {
            InitializeCalls++;
            return Task.CompletedTask;
        }

        public Task<PriceEstimate?> GetEstimateAsync(ParsedItem item, string league, CancellationToken ct = default) =>
            Task.FromResult<PriceEstimate?>(null);
    }

    private sealed class FakePricingCache : IPricingCacheRepository
    {
        private readonly IReadOnlyList<CachedPriceEntry> _entries;

        public FakePricingCache(IReadOnlyList<CachedPriceEntry> entries)
        {
            _entries = entries;
        }

        public Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(
            string league,
            PricingCategory category,
            CancellationToken ct = default) =>
            Task.FromResult(category == PricingCategory.Currency ? _entries : []);

        public Task SaveEntriesAsync(
            string league,
            PricingCategory category,
            IReadOnlyList<CachedPriceEntry> entries,
            CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<DateTimeOffset?> GetLastFetchTimeAsync(
            string league,
            PricingCategory category,
            CancellationToken ct = default) =>
            Task.FromResult<DateTimeOffset?>(DateTimeOffset.UtcNow);
    }
}
