using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class CurrencyValueService : ICurrencyValueService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);

    private readonly IPricingDataService _pricingData;
    private readonly IPricingCacheRepository _cache;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private string? _loadedLeague;
    private DateTimeOffset _loadedAt;
    private IReadOnlyDictionary<string, double> _values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

    public CurrencyValueService(IPricingDataService pricingData, IPricingCacheRepository cache)
    {
        _pricingData = pricingData;
        _cache = cache;
    }

    public async Task<IReadOnlyDictionary<string, double>> GetChaosValuesAsync(
        string league,
        CancellationToken ct = default)
    {
        if (IsFresh(league))
            return _values;

        await _refreshLock.WaitAsync(ct);
        try
        {
            if (IsFresh(league))
                return _values;

            await _pricingData.InitializeAsync(league, ct);

            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["Chaos Orb"] = 1.0
            };

            foreach (var category in Enum.GetValues<PricingCategory>())
            {
                var entries = await _cache.GetEntriesAsync(league, category, ct);
                foreach (var entry in entries)
                {
                    if (entry.ChaosValue <= 0)
                        continue;

                    values[entry.Name] = entry.ChaosValue;
                }
            }

            _values = values;
            _loadedLeague = league;
            _loadedAt = DateTimeOffset.UtcNow;

            return _values;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private bool IsFresh(string league) =>
        string.Equals(_loadedLeague, league, StringComparison.Ordinal) &&
        DateTimeOffset.UtcNow - _loadedAt <= RefreshInterval;
}
