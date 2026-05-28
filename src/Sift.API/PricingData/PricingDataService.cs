using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.PricingData;

public class PricingDataService : IPricingDataService
{
    private readonly PoeNinjaClient _ninjaClient;
    private readonly IPricingCacheRepository _cacheRepository;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    private static readonly TimeSpan StalenessThreshold = TimeSpan.FromMinutes(10);

    private string? _loadedLeague;
    private string? _leagueSlug;
    private DateTimeOffset _loadedAt;
    private Dictionary<PricingCategory, Dictionary<string, CachedPriceEntry>>? _lookup;

    private static readonly Dictionary<PricingCategory, string> NinjaTypeMap = new()
    {
        [PricingCategory.Currency] = "Currency",
        [PricingCategory.Fragments] = "Fragments",
        [PricingCategory.AbyssalBones] = "Abyss",
        [PricingCategory.UncutGems] = "UncutGems",
        [PricingCategory.LineageSupportGems] = "LineageSupportGems",
        [PricingCategory.Essences] = "Essences",
        [PricingCategory.SoulCores] = "SoulCores",
        [PricingCategory.Idols] = "Idols",
        [PricingCategory.Runes] = "Runes",
        [PricingCategory.Omens] = "Ritual",
        [PricingCategory.Expedition] = "Expedition",
        [PricingCategory.LiquidEmotions] = "Delirium",
        [PricingCategory.Catalysts] = "Breach",
    };

    public PricingDataService(PoeNinjaClient ninjaClient, IPricingCacheRepository cacheRepository)
    {
        _ninjaClient = ninjaClient;
        _cacheRepository = cacheRepository;
    }

    public async Task InitializeAsync(string league, CancellationToken ct = default)
    {
        if (IsLoadedFresh(league))
            return;

        await _initLock.WaitAsync(ct);
        try
        {
            if (IsLoadedFresh(league))
                return;

            if (_leagueSlug is null || _loadedLeague != league)
            {
                try
                {
                    _leagueSlug = await _ninjaClient.ResolveLeagueSlugAsync(league, ct);
                }
                catch
                {
                    _leagueSlug = null;
                }

                if (_leagueSlug is null)
                {
                    _leagueSlug = "unknown";
                }
            }

            var lookup = new Dictionary<PricingCategory, Dictionary<string, CachedPriceEntry>>();

            foreach (var category in Enum.GetValues<PricingCategory>())
            {
                var entries = await LoadCategoryAsync(league, category, ct);
                var dict = new Dictionary<string, CachedPriceEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in entries)
                    dict.TryAdd(entry.Name, entry);
                lookup[category] = dict;
            }

            _lookup = lookup;
            _loadedLeague = league;
            _loadedAt = DateTimeOffset.UtcNow;
        }
        finally
        {
            _initLock.Release();
        }
    }

    private bool IsLoadedFresh(string league) =>
        string.Equals(_loadedLeague, league, StringComparison.Ordinal) &&
        _lookup is not null &&
        DateTimeOffset.UtcNow - _loadedAt <= StalenessThreshold;

    public async Task<PriceEstimate?> GetEstimateAsync(ParsedItem item, string league, CancellationToken ct = default)
    {
        await InitializeAsync(league, ct);
        if (_lookup is null)
            return null;

        var name = item.Name;
        foreach (var (category, dict) in _lookup)
        {
            if (dict.TryGetValue(name, out var entry))
                return MakeEstimate(entry);
        }

        if (name != item.TypeLine)
        {
            foreach (var (category, dict) in _lookup)
            {
                if (dict.TryGetValue(item.TypeLine, out var entry))
                    return MakeEstimate(entry);
            }
        }

        return null;
    }

    private static PriceEstimate MakeEstimate(CachedPriceEntry entry) => new()
    {
        Source = "poe.ninja",
        ChaosValue = entry.ChaosValue,
        DivineValue = entry.DivineValue,
        ListingCount = entry.ListingCount,
        DetailsUrl = entry.DetailsId is not null
            ? $"https://poe.ninja/poe2/economy/currency?detailsId={Uri.EscapeDataString(entry.DetailsId)}"
            : null,
        FetchedAt = DateTimeOffset.UtcNow,
        SparklineData = entry.SparklineData,
        TotalChange = entry.TotalChange
    };

    private async Task<IReadOnlyList<CachedPriceEntry>> LoadCategoryAsync(
        string league, PricingCategory category, CancellationToken ct)
    {
        var lastFetch = await _cacheRepository.GetLastFetchTimeAsync(league, category, ct);
        var isStale = lastFetch is null || DateTimeOffset.UtcNow - lastFetch.Value > StalenessThreshold;

        if (!isStale)
            return await _cacheRepository.GetEntriesAsync(league, category, ct);

        try
        {
            var ninjaType = NinjaTypeMap.GetValueOrDefault(category, category.ToString());
            var entries = await _ninjaClient.FetchOverviewAsync(_leagueSlug!, league, ninjaType, ct);

            if (entries.Count > 0)
            {
                await _cacheRepository.SaveEntriesAsync(league, category, entries, ct);
                return entries;
            }
        }
        catch
        {
        }

        return await _cacheRepository.GetEntriesAsync(league, category, ct);
    }
}
