using System.Collections.Concurrent;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.PricingData;

public sealed class PoeNinjaCurrencyArbitrageQuoteProvider : ICurrencyArbitrageQuoteProvider
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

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

    private readonly PoeNinjaClient _client;
    private readonly ConcurrentDictionary<string, CachedQuote> _cache = new();

    public PoeNinjaCurrencyArbitrageQuoteProvider(PoeNinjaClient client)
    {
        _client = client;
    }

    public async Task<CurrencyArbitrageQuote?> GetQuoteAsync(
        string league,
        PricingCategory category,
        CachedPriceEntry entry,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(entry.DetailsId))
            return null;

        var type = NinjaTypeMap.GetValueOrDefault(category, category.ToString());
        var key = $"{league}|{type}|{entry.DetailsId}";
        if (_cache.TryGetValue(key, out var cached) &&
            DateTimeOffset.UtcNow - cached.FetchedAt <= Ttl)
        {
            return cached.Quote;
        }

        try
        {
            var details = await _client.FetchDetailsAsync(league, type, entry.DetailsId, ct);
            if (details?.Pairs is not { Count: > 0 })
                return null;

            var divine = Find(details.Pairs, "divine");
            var exalted = Find(details.Pairs, "exalted");
            var chaos = Find(details.Pairs, "chaos");

            var quote = new CurrencyArbitrageQuote
            {
                DivinePerItem = divine?.Rate,
                ExaltedPerItem = exalted?.Rate,
                ChaosPerItem = chaos?.Rate,
                DivineVolume = divine?.VolumePrimaryValue ?? 0.0,
                ExaltedVolume = exalted?.VolumePrimaryValue ?? 0.0,
                ChaosVolume = chaos?.VolumePrimaryValue ?? 0.0,
                DivineChangePercent = CalculateChangePercent(divine),
                ExaltedChangePercent = CalculateChangePercent(exalted),
                ChaosChangePercent = CalculateChangePercent(chaos),
                Source = "poe.ninja details"
            };

            _cache[key] = new CachedQuote(DateTimeOffset.UtcNow, quote);
            return quote;
        }
        catch
        {
            return null;
        }
    }

    private static PoeNinjaExchangePair? Find(
        IEnumerable<PoeNinjaExchangePair> pairs,
        string id) =>
        pairs.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static double CalculateChangePercent(PoeNinjaExchangePair? pair)
    {
        if (pair?.Rate is not > 0 || pair.History is not { Count: > 1 })
            return 0.0;

        var previous = pair.History
            .OrderByDescending(h => h.Timestamp)
            .Skip(1)
            .FirstOrDefault(h => h.Rate is > 0)
            ?.Rate;

        return previous is > 0
            ? (pair.Rate.Value / previous.Value - 1.0) * 100.0
            : 0.0;
    }

    private sealed record CachedQuote(DateTimeOffset FetchedAt, CurrencyArbitrageQuote Quote);
}
