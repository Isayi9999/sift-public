using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class TrendAdvisorTests
{
    [Fact]
    public void AnalyzeTrend_RisingSparkline_PositiveRoc()
    {
        var entry = MakeEntry("Rising", 100, [80, 85, 90, 95, 100, 105, 110]);
        var trend = TrendAdvisor.AnalyzeTrend(entry);

        Assert.True(trend.RocPercent > 0);
        Assert.Equal("Rising", trend.CurrencyName);
        Assert.Equal(100, trend.CurrentChaosValue);
    }

    [Fact]
    public void AnalyzeTrend_FallingSparkline_NegativeRoc()
    {
        var entry = MakeEntry("Falling", 50, [100, 90, 80, 70, 60, 55, 50]);
        var trend = TrendAdvisor.AnalyzeTrend(entry);

        Assert.True(trend.RocPercent < 0);
    }

    [Fact]
    public void AnalyzeTrend_FlatSparkline_NearZeroRoc()
    {
        var entry = MakeEntry("Flat", 10, [10, 10, 10, 10, 10, 10, 10]);
        var trend = TrendAdvisor.AnalyzeTrend(entry);

        Assert.Equal(0, trend.RocPercent);
        Assert.Equal(0, trend.VolatilityPercent);
    }

    [Fact]
    public void AnalyzeTrend_AcceleratingUp_DetectsAcceleration()
    {

        var entry = MakeEntry("Accel", 100, [80, 81, 82, 83, 85, 90, 100]);
        var trend = TrendAdvisor.AnalyzeTrend(entry);

        Assert.True(trend.IsAccelerating);
    }

    [Fact]
    public void AnalyzeTrend_DeceleratingUp_NotAccelerating()
    {

        var entry = MakeEntry("Decel", 100, [60, 75, 85, 90, 93, 96, 98]);
        var trend = TrendAdvisor.AnalyzeTrend(entry);

        Assert.False(trend.IsAccelerating);
    }

    [Fact]
    public void ComputeVolatility_ConstantData_Zero()
    {
        Assert.Equal(0, TrendAdvisor.ComputeVolatility([10, 10, 10, 10]));
    }

    [Fact]
    public void ComputeVolatility_VariableData_Positive()
    {
        var vol = TrendAdvisor.ComputeVolatility([10, 15, 8, 20, 12]);
        Assert.True(vol > 0);
    }

    [Fact]
    public void ScoreCurrency_StrongUptrend_BuyOrStrongBuySignal()
    {
        var trend = new CurrencyTrend
        {
            CurrencyName = "Divine",
            CurrentChaosValue = 180,
            RocPercent = 40.0,
            Roc24hPercent = 15.0,
            VolatilityPercent = 1.0,
            IsAccelerating = true
        };

        var (score, signal, _) = TrendAdvisor.ScoreCurrency(trend);
        Assert.True(score > 0.3, $"Expected score > 0.3 but got {score:F3}");
        Assert.True(signal is TrendSignal.StrongBuy or TrendSignal.Buy,
            $"Expected Buy or StrongBuy but got {signal}");
    }

    [Fact]
    public void ScoreCurrency_StrongDowntrend_SellOrStrongSellSignal()
    {
        var trend = new CurrencyTrend
        {
            CurrencyName = "Alchemy",
            CurrentChaosValue = 0.5,
            RocPercent = -40.0,
            Roc24hPercent = -15.0,
            VolatilityPercent = 1.0,
            IsAccelerating = true
        };

        var (score, signal, _) = TrendAdvisor.ScoreCurrency(trend);
        Assert.True(score < -0.3, $"Expected score < -0.3 but got {score:F3}");
        Assert.True(signal is TrendSignal.StrongSell or TrendSignal.Sell,
            $"Expected Sell or StrongSell but got {signal}");
    }

    [Fact]
    public void ScoreCurrency_FlatTrend_HoldSignal()
    {
        var trend = new CurrencyTrend
        {
            CurrencyName = "Chaos",
            CurrentChaosValue = 1.0,
            RocPercent = 0.5,
            Roc24hPercent = 0.1,
            VolatilityPercent = 1.0,
            IsAccelerating = false
        };

        var (_, signal, _) = TrendAdvisor.ScoreCurrency(trend);
        Assert.Equal(TrendSignal.Hold, signal);
    }

    [Fact]
    public void ScoreCurrency_HighVolatility_ReducesScore()
    {
        var lowVol = new CurrencyTrend
        {
            CurrencyName = "A", CurrentChaosValue = 10,
            RocPercent = 15, Roc24hPercent = 5, VolatilityPercent = 1.0, IsAccelerating = false
        };
        var highVol = new CurrencyTrend
        {
            CurrencyName = "B", CurrentChaosValue = 10,
            RocPercent = 15, Roc24hPercent = 5, VolatilityPercent = 15.0, IsAccelerating = false
        };

        var (scoreLow, _, _) = TrendAdvisor.ScoreCurrency(lowVol);
        var (scoreHigh, _, _) = TrendAdvisor.ScoreCurrency(highVol);

        Assert.True(scoreLow > scoreHigh, $"Low vol score {scoreLow} should exceed high vol {scoreHigh}");
    }

    [Fact]
    public void ScoreCurrency_ReasoningIncludesCurrencyName()
    {
        var trend = new CurrencyTrend
        {
            CurrencyName = "Exalted Orb", CurrentChaosValue = 45,
            RocPercent = 8, Roc24hPercent = 3, VolatilityPercent = 2, IsAccelerating = false
        };

        var (_, _, reasoning) = TrendAdvisor.ScoreCurrency(trend);
        Assert.Contains("Exalted Orb", reasoning);
    }

    [Fact]
    public async Task GetScoredCurrencies_FiltersBelowMinChaos()
    {
        var cache = new FakeCache(
        [
            MakeEntry("Good", 10, [8, 9, 10, 11, 12, 13, 14]),
            MakeEntry("Cheap", 0.01, [0.008, 0.009, 0.01, 0.011, 0.01, 0.009, 0.01])
        ]);

        var advisor = new TrendAdvisor(cache);
        var scored = await advisor.GetScoredCurrenciesAsync("test");

        Assert.Single(scored);
        Assert.Equal("Good", scored[0].Trend.CurrencyName);
    }

    [Fact]
    public async Task GetScoredCurrencies_SkipsEntriesWithoutSparkline()
    {
        var cache = new FakeCache(
        [
            MakeEntry("HasData", 10, [8, 9, 10, 11, 12, 13, 14]),
            new CachedPriceEntry { Name = "NoData", ChaosValue = 50, SparklineData = null }
        ]);

        var advisor = new TrendAdvisor(cache);
        var scored = await advisor.GetScoredCurrenciesAsync("test");

        Assert.Single(scored);
    }

    [Fact]
    public async Task GetScoredCurrencies_SortedByScoreDescending()
    {
        var cache = new FakeCache(
        [
            MakeEntry("Rising", 10, [5, 6, 7, 8, 9, 10, 12]),
            MakeEntry("Falling", 10, [15, 14, 13, 12, 11, 10, 9]),
            MakeEntry("Flat", 10, [10, 10, 10, 10, 10, 10, 10])
        ]);

        var advisor = new TrendAdvisor(cache);
        var scored = await advisor.GetScoredCurrenciesAsync("test");

        Assert.Equal(3, scored.Count);
        Assert.True(scored[0].CompositeScore >= scored[1].CompositeScore);
        Assert.True(scored[1].CompositeScore >= scored[2].CompositeScore);
    }

    private static CachedPriceEntry MakeEntry(string name, double chaos, double[] sparkline) =>
        new()
        {
            Name = name,
            ChaosValue = chaos,
            SparklineData = sparkline,
            TotalChange = sparkline[^1] - sparkline[0]
        };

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
