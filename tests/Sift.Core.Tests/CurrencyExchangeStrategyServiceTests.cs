using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CurrencyExchangeStrategyServiceTests
{
    [Fact]
    public async Task GetPlansAsync_BuildsOneToManyRatioWhenWantIsMoreValuable()
    {
        var service = new CurrencyExchangeStrategyService(new FakeCache(
            Entry("Divine Orb", 100),
            Entry("Hinekora's Lock", 229_800)));

        var plans = await service.GetPlansAsync("test", new CurrencyExchangeStrategyOptions
        {
            HaveCurrency = "Divine Orb",
            EdgeBufferPercent = 3
        });

        var plan = Assert.Single(plans, p => p.WantCurrency == "Hinekora's Lock");
        Assert.Equal("Hinekora's Lock", plan.WantCurrency);
        Assert.Equal(2298.0, plan.FairHavePerWant, precision: 6);
        Assert.Equal("1 : 2,298", plan.FairRatio);
        Assert.Equal("<=", plan.BuyThresholdOperator);
        Assert.Equal("1 : 2,229", plan.BuyThresholdRatio);
        Assert.Equal(">=", plan.SellThresholdOperator);
        Assert.Equal("1 : 2,367", plan.SellThresholdRatio);
    }

    [Fact]
    public async Task GetPlansAsync_BuildsManyToOneRatioWhenHaveIsMoreValuable()
    {
        var service = new CurrencyExchangeStrategyService(new FakeCache(
            Entry("Divine Orb", 100),
            Entry("Oisin's Oath", 100.0 / 1.5)));

        var plans = await service.GetPlansAsync("test", new CurrencyExchangeStrategyOptions
        {
            HaveCurrency = "Divine Orb",
            EdgeBufferPercent = 3
        });

        var plan = Assert.Single(plans, p => p.WantCurrency == "Oisin's Oath");
        Assert.Equal("Oisin's Oath", plan.WantCurrency);
        Assert.Equal(2.0 / 3.0, plan.FairHavePerWant, precision: 6);
        Assert.Equal("1.50 : 1", plan.FairRatio);
        Assert.Equal(">=", plan.BuyThresholdOperator);
        Assert.Equal("1.55 : 1", plan.BuyThresholdRatio);
        Assert.Equal("<=", plan.SellThresholdOperator);
        Assert.Equal("1.46 : 1", plan.SellThresholdRatio);
    }

    [Fact]
    public async Task GetPlansAsync_SortsBuySignalsFirst()
    {
        var service = new CurrencyExchangeStrategyService(new FakeCache(
            Entry("Divine Orb", 100),
            Entry("Rising", 10, [10, 12, 15]),
            Entry("Falling", 20, [20, 17, 14])));

        var plans = await service.GetPlansAsync("test", new CurrencyExchangeStrategyOptions
        {
            HaveCurrency = "Divine Orb"
        });

        Assert.Equal("Rising", plans[0].WantCurrency);
        Assert.True(plans[0].Signal is TrendSignal.Buy or TrendSignal.StrongBuy);
    }

    [Fact]
    public async Task GetPlansAsync_AddsChaosOrbWhenCacheDoesNotContainIt()
    {
        var service = new CurrencyExchangeStrategyService(new FakeCache(
            Entry("Divine Orb", 100)));

        var plans = await service.GetPlansAsync("test", new CurrencyExchangeStrategyOptions
        {
            HaveCurrency = "Divine Orb"
        });

        Assert.Contains(plans, p => p.WantCurrency == "Chaos Orb" && p.FairRatio == "100 : 1");
    }

    [Fact]
    public void TryParseMarketRatio_ParsesExchangeRatio()
    {
        Assert.True(CurrencyExchangeOfferEvaluator.TryParseMarketRatio("1 : 3.33", out var oneToMany));
        Assert.Equal(3.33, oneToMany, precision: 6);

        Assert.True(CurrencyExchangeOfferEvaluator.TryParseMarketRatio("1.50 : 1", out var manyToOne));
        Assert.Equal(2.0 / 3.0, manyToOne, precision: 6);
    }

    [Fact]
    public void EvaluateOffer_SkipsWhenMarketIsAboveFair()
    {
        var plan = new CurrencyExchangePlan
        {
            WantCurrency = "Perfect Chaos Orb",
            HaveCurrency = "Divine Orb",
            WantChaosValue = 299,
            HaveChaosValue = 100,
            FairHavePerWant = 2.99,
            FairRatio = "1 : 2.99",
            BuyThresholdOperator = "<=",
            BuyThresholdRatio = "1 : 2.90",
            SellThresholdOperator = ">=",
            SellThresholdRatio = "1 : 3.08"
        };

        var result = CurrencyExchangeOfferEvaluator.Evaluate(plan, "1 : 3.33", stock: 6, edgeBufferPercent: 3);

        Assert.False(result.ShouldBuy);
        Assert.Equal(11.371, result.EdgePercent, precision: 3);
        Assert.Equal(6, result.Stock);
    }

    [Fact]
    public void EvaluateOffer_BuysWhenMarketIsBelowFairBuffer()
    {
        var plan = new CurrencyExchangePlan
        {
            WantCurrency = "Perfect Chaos Orb",
            HaveCurrency = "Divine Orb",
            WantChaosValue = 299,
            HaveChaosValue = 100,
            FairHavePerWant = 2.99,
            FairRatio = "1 : 2.99",
            BuyThresholdOperator = "<=",
            BuyThresholdRatio = "1 : 2.90",
            SellThresholdOperator = ">=",
            SellThresholdRatio = "1 : 3.08"
        };

        var result = CurrencyExchangeOfferEvaluator.Evaluate(plan, "1 : 2.80", stock: null, edgeBufferPercent: 3);

        Assert.True(result.ShouldBuy);
        Assert.Equal(-6.355, result.EdgePercent, precision: 3);
    }

    private static CachedPriceEntry Entry(string name, double chaos, double[]? sparkline = null) => new()
    {
        Name = name,
        ChaosValue = chaos,
        SparklineData = sparkline
    };

    private sealed class FakeCache : IPricingCacheRepository
    {
        private readonly IReadOnlyList<CachedPriceEntry> _entries;

        public FakeCache(params CachedPriceEntry[] entries)
        {
            _entries = entries;
        }

        public Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(
            string league,
            PricingCategory category,
            CancellationToken ct = default) =>
            Task.FromResult(_entries);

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
            Task.FromResult<DateTimeOffset?>(null);
    }
}
