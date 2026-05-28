using System.Globalization;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class CurrencyExchangeStrategyService : ICurrencyExchangeStrategyService
{
    private const string ChaosOrb = "Chaos Orb";

    private readonly IPricingCacheRepository _cache;

    public CurrencyExchangeStrategyService(IPricingCacheRepository cache)
    {
        _cache = cache;
    }

    public async Task<IReadOnlyList<CurrencyExchangePlan>> GetPlansAsync(
        string league,
        CurrencyExchangeStrategyOptions? options = null,
        CancellationToken ct = default)
    {
        options ??= new CurrencyExchangeStrategyOptions();

        var entries = await _cache.GetEntriesAsync(league, PricingCategory.Currency, ct);
        var priceMap = BuildPriceMap(entries, options.MinimumChaosValue);
        if (priceMap.Count == 0)
            return [];

        priceMap.TryAdd(ChaosOrb, new CachedPriceEntry
        {
            Name = ChaosOrb,
            ChaosValue = 1.0
        });

        var haveCurrency = ResolveHaveCurrency(options.HaveCurrency, priceMap);
        if (haveCurrency is null || !priceMap.TryGetValue(haveCurrency, out var have))
            return [];

        var trendMap = BuildTrendMap(priceMap.Values);
        var edge = Math.Clamp(options.EdgeBufferPercent, 0.0, 95.0) / 100.0;
        var now = DateTimeOffset.UtcNow;

        return priceMap.Values
            .Where(e => !e.Name.Equals(have.Name, StringComparison.OrdinalIgnoreCase))
            .Select(want => BuildPlan(want, have, trendMap, edge, now))
            .OrderByDescending(p => SignalRank(p.Signal))
            .ThenByDescending(p => p.TrendScore)
            .ThenByDescending(p => p.WantChaosValue)
            .Take(Math.Max(1, options.MaxResults))
            .ToList();
    }

    private static Dictionary<string, CachedPriceEntry> BuildPriceMap(
        IReadOnlyList<CachedPriceEntry> entries,
        double minimumChaosValue)
    {
        var map = new Dictionary<string, CachedPriceEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (entry.ChaosValue < minimumChaosValue)
                continue;

            if (!map.TryGetValue(entry.Name, out var existing) || entry.ChaosValue > existing.ChaosValue)
                map[entry.Name] = entry;
        }

        return map;
    }

    private static string? ResolveHaveCurrency(
        string configured,
        IReadOnlyDictionary<string, CachedPriceEntry> priceMap)
    {
        if (priceMap.ContainsKey(configured))
            return configured;

        if (priceMap.ContainsKey("Divine Orb"))
            return "Divine Orb";

        if (priceMap.ContainsKey(ChaosOrb))
            return ChaosOrb;

        return priceMap.Values
            .OrderByDescending(e => e.ChaosValue)
            .FirstOrDefault()
            ?.Name;
    }

    private static Dictionary<string, ScoredCurrency> BuildTrendMap(IEnumerable<CachedPriceEntry> entries)
    {
        var trends = new Dictionary<string, ScoredCurrency>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (entry.SparklineData is not { Length: >= 2 })
                continue;

            var trend = TrendAdvisor.AnalyzeTrend(entry);
            var (score, signal, reasoning) = TrendAdvisor.ScoreCurrency(trend);
            trends[entry.Name] = new ScoredCurrency
            {
                Trend = trend,
                CompositeScore = score,
                Signal = signal,
                Reasoning = reasoning
            };
        }

        return trends;
    }

    private static CurrencyExchangePlan BuildPlan(
        CachedPriceEntry want,
        CachedPriceEntry have,
        IReadOnlyDictionary<string, ScoredCurrency> trendMap,
        double edge,
        DateTimeOffset pricedAt)
    {
        var fairHavePerWant = want.ChaosValue / have.ChaosValue;
        var buyBelow = fairHavePerWant * (1.0 - edge);
        var sellAbove = fairHavePerWant * (1.0 + edge);

        trendMap.TryGetValue(want.Name, out var scored);

        var displayAsCost = fairHavePerWant >= 1.0;
        return new CurrencyExchangePlan
        {
            WantCurrency = want.Name,
            HaveCurrency = have.Name,
            WantChaosValue = want.ChaosValue,
            HaveChaosValue = have.ChaosValue,
            FairHavePerWant = fairHavePerWant,
            FairRatio = FormatMarketRatio(fairHavePerWant),
            BuyThresholdOperator = displayAsCost ? "<=" : ">=",
            BuyThresholdRatio = FormatMarketRatio(buyBelow),
            SellThresholdOperator = displayAsCost ? ">=" : "<=",
            SellThresholdRatio = FormatMarketRatio(sellAbove),
            Signal = scored?.Signal ?? TrendSignal.Hold,
            TrendScore = scored?.CompositeScore ?? 0.0,
            SevenDayChangePercent = scored?.Trend.RocPercent ?? 0.0,
            WantIcon = want.Icon,
            HaveIcon = have.Icon,
            PricedAt = pricedAt
        };
    }

    public static string FormatMarketRatio(double havePerWant)
    {
        if (!double.IsFinite(havePerWant) || havePerWant <= 0)
            return "";

        return havePerWant >= 1.0
            ? $"1 : {FormatRatioNumber(havePerWant)}"
            : $"{FormatRatioNumber(1.0 / havePerWant)} : 1";
    }

    private static string FormatRatioNumber(double value)
    {
        var format = value switch
        {
            >= 100 => "N0",
            >= 10 => "N1",
            >= 2 => "N2",
            >= 1 => "N2",
            >= 0.1 => "N3",
            _ => "N4"
        };

        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    private static int SignalRank(TrendSignal signal) => signal switch
    {
        TrendSignal.StrongBuy => 5,
        TrendSignal.Buy => 4,
        TrendSignal.Hold => 3,
        TrendSignal.Sell => 2,
        TrendSignal.StrongSell => 1,
        _ => 0
    };
}
