using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class ArbitrageDetector : IArbitrageDetector
{
    private readonly IPricingCacheRepository _cache;

    public ArbitrageDetector(IPricingCacheRepository cache)
    {
        _cache = cache;
    }

    public List<ArbitrageOpportunity> FindArbitrageLoops(
        ExchangeRateMatrix matrix,
        int maxHops = 4,
        double minProfitPercent = 0.5,
        int maxResults = 50,
        CancellationToken ct = default)
    {
        var currencies = matrix.Currencies.ToList();
        if (currencies.Count < 2) return [];

        var opportunities = new List<ArbitrageOpportunity>();
        var seen = new HashSet<string>();

        foreach (var start in currencies)
        {
            ct.ThrowIfCancellationRequested();
            if (opportunities.Count >= maxResults) break;

            var path = new List<string> { start };
            var product = 1.0;
            DfsSearch(matrix, currencies, start, path, product, maxHops, minProfitPercent, maxResults, opportunities, seen, ct);
        }

        return opportunities
            .OrderByDescending(o => o.ProfitPercent)
            .Take(maxResults)
            .ToList();
    }

    private static void DfsSearch(
        ExchangeRateMatrix matrix,
        IReadOnlyList<string> currencies,
        string start,
        List<string> path,
        double product,
        int maxHops,
        double minProfitPercent,
        int maxResults,
        List<ArbitrageOpportunity> results,
        HashSet<string> seen,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (results.Count >= maxResults) return;

        var current = path[^1];

        foreach (var currency in currencies)
        {
            ct.ThrowIfCancellationRequested();
            if (results.Count >= maxResults) return;

            var rate = matrix.GetRate(current, currency);
            if (rate is null || rate.Rate <= 0) continue;

            var newProduct = product * rate.Rate;

            if (currency == start && path.Count >= 3)
            {
                var profitPct = (newProduct - 1.0) * 100.0;
                if (profitPct >= minProfitPercent)
                {
                    var cyclePath = new List<string>(path) { start };
                    var sig = string.Join("→", cyclePath.Skip(1).Order());
                    if (seen.Add(sig))
                    {
                        var rates = new List<double>();
                        for (var i = 0; i < cyclePath.Count - 1; i++)
                        {
                            var r = matrix.GetRate(cyclePath[i], cyclePath[i + 1]);
                            rates.Add(r!.Rate);
                        }

                        results.Add(new ArbitrageOpportunity
                        {
                            Path = cyclePath,
                            Rates = rates,
                            ProductOfRates = newProduct,
                            Source = rate.Source
                        });
                    }
                }
                continue;
            }

            if (path.Count < maxHops && !path.Contains(currency))
            {
                path.Add(currency);
                DfsSearch(matrix, currencies, start, path, newProduct, maxHops, minProfitPercent, maxResults, results, seen, ct);
                path.RemoveAt(path.Count - 1);
            }
        }
    }

    public async Task<IReadOnlyList<CurrencyMomentum>> GetMomentumRankingAsync(
        string league, CancellationToken ct = default)
    {
        var entries = await _cache.GetEntriesAsync(league, PricingCategory.Currency, ct);

        return entries
            .Where(e => e.TotalChange.HasValue && e.ChaosValue >= 0.1)
            .Select(e => new CurrencyMomentum
            {
                CurrencyName = e.Name,
                ChaosValue = e.ChaosValue,
                TotalChangePercent = e.TotalChange!.Value,
                SparklineData = e.SparklineData,
                Icon = e.Icon
            })
            .OrderByDescending(m => Math.Abs(m.TotalChangePercent))
            .ToList();
    }
}
