using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class PoeNinjaRateMatrixServiceTests
{
    private static FakeCache CacheWith(params (string Name, double Chaos)[] items)
    {
        var entries = items.Select(i => new CachedPriceEntry
        {
            Name = i.Name,
            ChaosValue = i.Chaos
        }).ToList();
        return new FakeCache(entries);
    }

    [Fact]
    public async Task BuildMatrix_DerivesAllCrossRates()
    {
        var cache = CacheWith(
            ("Exalted Orb", 45.0),
            ("Divine Orb", 180.0));

        var service = new PoeNinjaRateMatrixService(cache);
        var matrix = await service.BuildMatrixAsync("test");

        Assert.Equal(3, matrix.Currencies.Count);

        var exToChaos = matrix.GetRate("Exalted Orb", "Chaos Orb");
        Assert.NotNull(exToChaos);
        Assert.Equal(45.0, exToChaos.Rate, precision: 6);

        var chaosToEx = matrix.GetRate("Chaos Orb", "Exalted Orb");
        Assert.NotNull(chaosToEx);
        Assert.Equal(1.0 / 45.0, chaosToEx.Rate, precision: 6);

        var exToDiv = matrix.GetRate("Exalted Orb", "Divine Orb");
        Assert.NotNull(exToDiv);
        Assert.Equal(0.25, exToDiv.Rate, precision: 6);

        var divToEx = matrix.GetRate("Divine Orb", "Exalted Orb");
        Assert.NotNull(divToEx);
        Assert.Equal(4.0, divToEx.Rate, precision: 6);
    }

    [Fact]
    public async Task BuildMatrix_CrossRatesAreConsistent()
    {

        var cache = CacheWith(
            ("Exalted Orb", 45.0),
            ("Divine Orb", 180.0),
            ("Alchemy", 0.5));

        var service = new PoeNinjaRateMatrixService(cache);
        var matrix = await service.BuildMatrixAsync("test");

        foreach (var a in matrix.Currencies)
        foreach (var b in matrix.Currencies)
        {
            if (a == b) continue;
            var ab = matrix.GetRate(a, b);
            var ba = matrix.GetRate(b, a);
            Assert.NotNull(ab);
            Assert.NotNull(ba);

            var roundTrip = ab.Rate * ba.Rate;
            Assert.Equal(1.0, roundTrip, precision: 10);
        }
    }

    [Fact]
    public async Task BuildMatrix_TriangularConsistency()
    {

        var cache = CacheWith(
            ("Exalted Orb", 45.0),
            ("Divine Orb", 180.0));

        var service = new PoeNinjaRateMatrixService(cache);
        var matrix = await service.BuildMatrixAsync("test");

        var ab = matrix.GetRate("Chaos Orb", "Exalted Orb")!.Rate;
        var bc = matrix.GetRate("Exalted Orb", "Divine Orb")!.Rate;
        var ca = matrix.GetRate("Divine Orb", "Chaos Orb")!.Rate;

        Assert.Equal(1.0, ab * bc * ca, precision: 10);
    }

    [Fact]
    public async Task BuildMatrix_FiltersLowValueCurrencies()
    {
        var cache = CacheWith(
            ("Exalted Orb", 45.0),
            ("Scroll Fragment", 0.01));

        var service = new PoeNinjaRateMatrixService(cache);
        var matrix = await service.BuildMatrixAsync("test");

        Assert.DoesNotContain("Scroll Fragment", matrix.Currencies);
    }

    [Fact]
    public async Task BuildMatrix_EmptyCache_ReturnsEmptyMatrix()
    {
        var cache = CacheWith();
        var service = new PoeNinjaRateMatrixService(cache);
        var matrix = await service.BuildMatrixAsync("test");

        Assert.Empty(matrix.GetAllPairs());
    }

    [Fact]
    public async Task BuildMatrix_AllRatesSourcedAsPoeNinja()
    {
        var cache = CacheWith(("Exalted Orb", 45.0));
        var service = new PoeNinjaRateMatrixService(cache);
        var matrix = await service.BuildMatrixAsync("test");

        foreach (var rate in matrix.AllRates)
            Assert.Equal("poe.ninja", rate.Source);
    }

    private class FakeCache : IPricingCacheRepository
    {
        private readonly IReadOnlyList<CachedPriceEntry> _entries;

        public FakeCache(IReadOnlyList<CachedPriceEntry> entries) => _entries = entries;

        public Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(
            string league, PricingCategory category, CancellationToken ct = default) =>
            Task.FromResult(_entries);

        public Task SaveEntriesAsync(
            string league, PricingCategory category, IReadOnlyList<CachedPriceEntry> entries, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<DateTimeOffset?> GetLastFetchTimeAsync(
            string league, PricingCategory category, CancellationToken ct = default) =>
            Task.FromResult<DateTimeOffset?>(null);
    }
}
