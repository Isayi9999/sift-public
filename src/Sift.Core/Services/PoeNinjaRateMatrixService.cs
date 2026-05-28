using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class PoeNinjaRateMatrixService : IRateMatrixService
{
    private readonly IPricingCacheRepository _cache;

    private const double MinChaosValue = 0.1;
    private const string Source = "poe.ninja";
    private const string ChaosId = "Chaos Orb";

    public PoeNinjaRateMatrixService(IPricingCacheRepository cache)
    {
        _cache = cache;
    }

    public async Task<ExchangeRateMatrix> BuildMatrixAsync(string league, CancellationToken ct = default)
    {
        var entries = await _cache.GetEntriesAsync(league, PricingCategory.Currency, ct);
        var matrix = new ExchangeRateMatrix();
        var now = DateTimeOffset.UtcNow;

        var chaosValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (entry.ChaosValue >= MinChaosValue)
                chaosValues[entry.Name] = entry.ChaosValue;
        }

        chaosValues.TryAdd(ChaosId, 1.0);

        var currencies = chaosValues.Keys.ToList();

        for (var i = 0; i < currencies.Count; i++)
        {
            var have = currencies[i];
            var haveChaos = chaosValues[have];

            for (var j = 0; j < currencies.Count; j++)
            {
                if (i == j) continue;

                var want = currencies[j];
                var wantChaos = chaosValues[want];

                matrix.Add(new ExchangeRate
                {
                    Have = have,
                    Want = want,
                    Rate = haveChaos / wantChaos,
                    Source = Source,
                    Timestamp = now
                });
            }
        }

        return matrix;
    }
}
