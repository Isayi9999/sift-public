using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class TrendAdvisor : ITrendAdvisor
{
    private readonly IPricingCacheRepository _cache;

    private const double MinChaosValue = 0.1;

    private const double MomentumWeight = 0.40;
    private const double AccelerationWeight = 0.25;
    private const double ConsistencyWeight = 0.20;
    private const double VolatilityPenaltyWeight = 0.15;

    public TrendAdvisor(IPricingCacheRepository cache)
    {
        _cache = cache;
    }

    public async Task<IReadOnlyList<ScoredCurrency>> GetScoredCurrenciesAsync(
        string league, CancellationToken ct = default)
    {
        var entries = await _cache.GetEntriesAsync(league, PricingCategory.Currency, ct);

        var scored = new List<ScoredCurrency>();

        foreach (var entry in entries)
        {
            if (entry.ChaosValue < MinChaosValue) continue;
            if (entry.SparklineData is not { Length: >= 2 }) continue;

            var trend = AnalyzeTrend(entry);
            var (score, signal, reasoning) = ScoreCurrency(trend);

            scored.Add(new ScoredCurrency
            {
                Trend = trend,
                CompositeScore = score,
                Signal = signal,
                Reasoning = reasoning
            });
        }

        return scored
            .OrderByDescending(s => s.CompositeScore)
            .ToList();
    }

    internal static CurrencyTrend AnalyzeTrend(CachedPriceEntry entry)
    {
        var data = entry.SparklineData!;
        var n = data.Length;

        var first = data[0];
        var last = data[^1];
        var rocPercent = first != 0 ? ((last - first) / Math.Abs(first)) * 100.0 : 0.0;

        var recentIdx = Math.Max(0, n - Math.Max(1, n / 7));
        var recentStart = data[recentIdx];
        var roc24h = recentStart != 0 ? ((last - recentStart) / Math.Abs(recentStart)) * 100.0 : 0.0;

        var volatility = ComputeVolatility(data);

        var mid = n / 2;
        var firstHalfChange = mid > 0 && data[0] != 0
            ? (data[mid] - data[0]) / Math.Abs(data[0])
            : 0.0;
        var secondHalfChange = data[mid] != 0
            ? (data[^1] - data[mid]) / Math.Abs(data[mid])
            : 0.0;
        var isAccelerating = Math.Sign(secondHalfChange) == Math.Sign(firstHalfChange)
                             && Math.Abs(secondHalfChange) > Math.Abs(firstHalfChange);

        return new CurrencyTrend
        {
            CurrencyName = entry.Name,
            CurrentChaosValue = entry.ChaosValue,
            Icon = entry.Icon,
            RocPercent = rocPercent,
            Roc24hPercent = roc24h,
            VolatilityPercent = volatility,
            IsAccelerating = isAccelerating,
            SparklineData = entry.SparklineData
        };
    }

    internal static double ComputeVolatility(double[] data)
    {
        if (data.Length < 3) return 0;

        var changes = new double[data.Length - 1];
        for (var i = 0; i < changes.Length; i++)
        {
            changes[i] = data[i] != 0
                ? ((data[i + 1] - data[i]) / Math.Abs(data[i])) * 100.0
                : 0.0;
        }

        var mean = changes.Average();
        var variance = changes.Sum(c => (c - mean) * (c - mean)) / changes.Length;
        return Math.Sqrt(variance);
    }

    internal static (double Score, TrendSignal Signal, string Reasoning) ScoreCurrency(CurrencyTrend trend)
    {
        var momentum = Math.Clamp(trend.RocPercent / 50.0, -1.0, 1.0);

        var acceleration = trend.IsAccelerating ? Math.Sign(momentum) * 0.5 : 0.0;

        var consistency = Math.Sign(trend.RocPercent) == Math.Sign(trend.Roc24hPercent)
            ? Math.Min(1.0, Math.Abs(trend.Roc24hPercent / (Math.Abs(trend.RocPercent) + 0.01)))
            : -0.5;

        var volPenalty = Math.Clamp(trend.VolatilityPercent / 10.0, 0.0, 1.0);

        var score = (momentum * MomentumWeight)
                  + (acceleration * AccelerationWeight)
                  + (consistency * ConsistencyWeight)
                  - (volPenalty * VolatilityPenaltyWeight);

        score = Math.Clamp(score, -1.0, 1.0);

        var signal = score switch
        {
            >= 0.5 => TrendSignal.StrongBuy,
            >= 0.15 => TrendSignal.Buy,
            > -0.15 => TrendSignal.Hold,
            > -0.5 => TrendSignal.Sell,
            _ => TrendSignal.StrongSell
        };

        var reasoning = BuildReasoning(trend, signal);

        return (score, signal, reasoning);
    }

    private static string BuildReasoning(CurrencyTrend trend, TrendSignal signal)
    {
        var direction = trend.RocPercent >= 0 ? "up" : "down";
        var accel = trend.IsAccelerating ? ", accelerating" : "";
        var vol = trend.VolatilityPercent > 5 ? " High volatility." : "";

        return signal switch
        {
            TrendSignal.StrongBuy =>
                $"{trend.CurrencyName} is {direction} {Math.Abs(trend.RocPercent):F1}% over 7d{accel}. Strong upward trend.{vol}",
            TrendSignal.Buy =>
                $"{trend.CurrencyName} is trending {direction} {Math.Abs(trend.RocPercent):F1}%.{vol}",
            TrendSignal.Hold =>
                $"{trend.CurrencyName} is relatively flat ({trend.RocPercent:+0.0;-0.0}%).{vol}",
            TrendSignal.Sell =>
                $"{trend.CurrencyName} is declining {Math.Abs(trend.RocPercent):F1}%.{vol}",
            TrendSignal.StrongSell =>
                $"{trend.CurrencyName} is {direction} {Math.Abs(trend.RocPercent):F1}% over 7d{accel}. Strong downward trend.{vol}",
            _ => ""
        };
    }
}
