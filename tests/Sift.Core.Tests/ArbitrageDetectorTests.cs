using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class ArbitrageDetectorTests
{

    private static ExchangeRateMatrix BuildConsistentMatrix()
    {

        var chaosValues = new Dictionary<string, double>
        {
            ["Chaos"] = 1.0,
            ["Exalted"] = 45.0,
            ["Divine"] = 180.0,
            ["Alchemy"] = 0.5
        };

        var matrix = new ExchangeRateMatrix();
        var currencies = chaosValues.Keys.ToList();

        for (var i = 0; i < currencies.Count; i++)
        for (var j = 0; j < currencies.Count; j++)
        {
            if (i == j) continue;
            matrix.Add(new ExchangeRate
            {
                Have = currencies[i],
                Want = currencies[j],
                Rate = chaosValues[currencies[i]] / chaosValues[currencies[j]],
                Source = "test"
            });
        }

        return matrix;
    }

    private static ExchangeRateMatrix BuildArbitrageMatrix()
    {
        var matrix = new ExchangeRateMatrix();

        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "source1" });

        matrix.Add(new ExchangeRate { Have = "B", Want = "A", Rate = 0.1, Source = "source1" });

        matrix.Add(new ExchangeRate { Have = "B", Want = "C", Rate = 5.0, Source = "source1" });

        matrix.Add(new ExchangeRate { Have = "C", Want = "B", Rate = 0.2, Source = "source1" });

        matrix.Add(new ExchangeRate { Have = "C", Want = "A", Rate = 0.025, Source = "source2", Volume = 50 });

        matrix.Add(new ExchangeRate { Have = "A", Want = "C", Rate = 40.0, Source = "source1" });

        return matrix;
    }

    [Fact]
    public void FindArbitrageLoops_ConsistentRates_ReturnsEmpty()
    {
        var matrix = BuildConsistentMatrix();
        var detector = new ArbitrageDetector(new FakePricingCache());

        var results = detector.FindArbitrageLoops(matrix, maxHops: 4, minProfitPercent: 0.1);

        Assert.Empty(results);
    }

    [Fact]
    public void FindArbitrageLoops_WithArbitrage_FindsCycle()
    {
        var matrix = BuildArbitrageMatrix();
        var detector = new ArbitrageDetector(new FakePricingCache());

        var results = detector.FindArbitrageLoops(matrix, maxHops: 4, minProfitPercent: 1.0);

        Assert.NotEmpty(results);
        var best = results[0];
        Assert.True(best.ProfitPercent > 20.0, $"Expected >20% profit, got {best.ProfitPercent:F1}%");
        Assert.True(best.ProductOfRates > 1.0);
        Assert.Equal(best.Path[0], best.Path[^1]);
    }

    [Fact]
    public void FindArbitrageLoops_RespectsMaxHops()
    {
        var matrix = BuildArbitrageMatrix();
        var detector = new ArbitrageDetector(new FakePricingCache());

        var results = detector.FindArbitrageLoops(matrix, maxHops: 2, minProfitPercent: 0.1);

        Assert.Empty(results);
    }

    [Fact]
    public void FindArbitrageLoops_RespectsMinProfit()
    {
        var matrix = BuildArbitrageMatrix();
        var detector = new ArbitrageDetector(new FakePricingCache());

        var results = detector.FindArbitrageLoops(matrix, maxHops: 4, minProfitPercent: 30.0);

        Assert.Empty(results);
    }

    [Fact]
    public void FindArbitrageLoops_EmptyMatrix_ReturnsEmpty()
    {
        var matrix = new ExchangeRateMatrix();
        var detector = new ArbitrageDetector(new FakePricingCache());

        var results = detector.FindArbitrageLoops(matrix);

        Assert.Empty(results);
    }

    [Fact]
    public void FindArbitrageLoops_TwoCurrencies_NoCycle()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "test" });
        matrix.Add(new ExchangeRate { Have = "B", Want = "A", Rate = 0.1, Source = "test" });

        var detector = new ArbitrageDetector(new FakePricingCache());

        var results = detector.FindArbitrageLoops(matrix, maxHops: 4, minProfitPercent: 0.1);

        Assert.Empty(results);
    }

    [Fact]
    public void ArbitrageOpportunity_ProfitPercent_CalculatedCorrectly()
    {
        var opp = new ArbitrageOpportunity
        {
            Path = ["A", "B", "C", "A"],
            Rates = [10.0, 5.0, 0.025],
            ProductOfRates = 1.25,
            Source = "test"
        };

        Assert.Equal(25.0, opp.ProfitPercent, precision: 1);
        Assert.Equal(3, opp.HopCount);
    }

    [Fact]
    public async Task GetMomentumRanking_SortsByAbsoluteChange()
    {
        var cache = new FakePricingCache(
        [
            new CachedPriceEntry { Name = "Stable", ChaosValue = 10, TotalChange = 0.5 },
            new CachedPriceEntry { Name = "Rising", ChaosValue = 50, TotalChange = 12.0 },
            new CachedPriceEntry { Name = "Falling", ChaosValue = 30, TotalChange = -8.0 },
            new CachedPriceEntry { Name = "Cheap", ChaosValue = 0.01, TotalChange = 50.0 }
        ]);

        var detector = new ArbitrageDetector(cache);
        var ranking = await detector.GetMomentumRankingAsync("test");

        Assert.Equal(3, ranking.Count);
        Assert.Equal("Rising", ranking[0].CurrencyName);
        Assert.Equal("Falling", ranking[1].CurrencyName);
        Assert.Equal("Stable", ranking[2].CurrencyName);
    }

    private class FakePricingCache : IPricingCacheRepository
    {
        private readonly IReadOnlyList<CachedPriceEntry> _entries;

        public FakePricingCache(IReadOnlyList<CachedPriceEntry>? entries = null)
        {
            _entries = entries ?? [];
        }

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
