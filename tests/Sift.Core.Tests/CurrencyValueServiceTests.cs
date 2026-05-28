using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CurrencyValueServiceTests
{
    [Fact]
    public async Task GetChaosValuesAsync_RefreshesPricingAndBuildsAllCategoryLookup()
    {
        var pricing = new FakePricingDataService();
        var cache = new FakePricingCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry { Name = "Exalted Orb", ChaosValue = 7.5 }
            ],
            [PricingCategory.Fragments] =
            [
                new CachedPriceEntry { Name = "Chance Shard", ChaosValue = 0.2 }
            ]
        });
        var service = new CurrencyValueService(pricing, cache);

        var values = await service.GetChaosValuesAsync("Dawn of the Hunt");

        Assert.Equal(1, pricing.InitializeCalls);
        Assert.Equal(7.5, values["Exalted Orb"]);
        Assert.Equal(0.2, values["Chance Shard"]);
        Assert.Equal(1.0, values["Chaos Orb"]);
    }

    [Fact]
    public async Task GetChaosValuesAsync_ReusesFreshLookup()
    {
        var pricing = new FakePricingDataService();
        var cache = new FakePricingCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry { Name = "Divine Orb", ChaosValue = 33 }
            ]
        });
        var service = new CurrencyValueService(pricing, cache);

        await service.GetChaosValuesAsync("Dawn of the Hunt");
        await service.GetChaosValuesAsync("Dawn of the Hunt");

        Assert.Equal(1, pricing.InitializeCalls);
    }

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
        private readonly IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> _entries;

        public FakePricingCache(IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> entries)
        {
            _entries = entries;
        }

        public Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(
            string league,
            PricingCategory category,
            CancellationToken ct = default) =>
            Task.FromResult(_entries.GetValueOrDefault(category) ?? []);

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
