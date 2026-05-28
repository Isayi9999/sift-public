using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public sealed class CurrencyMarketPulseService : ICurrencyMarketPulseService
{
    private const string ChaosOrb = "Chaos Orb";
    private const string ExaltedOrb = "Exalted Orb";
    private const string DivineOrb = "Divine Orb";

    private static readonly IReadOnlyList<PulseCurrencyDefinition> BaseDefinitions =
    [
        new(DivineOrb, "Anchor", "wealth storage and high-end trade anchor", 1000),
        new(ExaltedOrb, "Anchor", "day-to-day exchange denominator", 990),
        new(ChaosOrb, "Anchor", "liquid target currency for early trades", 980),
        new("Orb of Alchemy", "Crafting", "early league map and gear crafting demand", 900),
        new("Armourer's Scrap", "Quality", "armour quality and vendor/crafting pressure", 820),
        new("Blacksmith's Whetstone", "Quality", "weapon quality and vendor/crafting pressure", 810),
        new("Gemcutter's Prism", "Quality", "gem quality pressure as builds settle", 800),
        new("Lesser Jeweller's Orb", "Sockets", "early socket-link progression", 740),
        new("Greater Jeweller's Orb", "Sockets", "mid-tier socket-link progression", 730),
        new("Perfect Jeweller's Orb", "Sockets", "premium socket-link progression", 720),
        new("Vaal Orb", "Corruption", "corruption demand and gamble pressure", 660),
        new("Orb of Annulment", "Crafting", "risk-crafting and clean-up demand", 650),
        new("Orb of Chance", "Crafting", "unique-chance and vendor/crafting demand", 640),
    ];

    private readonly IPricingDataService _pricingData;
    private readonly IPricingCacheRepository _cache;

    public CurrencyMarketPulseService(IPricingDataService pricingData, IPricingCacheRepository cache)
    {
        _pricingData = pricingData;
        _cache = cache;
    }

    public async Task<CurrencyMarketPulseSnapshot> GetPulseAsync(string league, CancellationToken ct = default)
    {
        await _pricingData.InitializeAsync(league, ct);

        var entries = await _cache.GetEntriesAsync(league, PricingCategory.Currency, ct);
        var byName = entries
            .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        EnsureCoreCurrencyEntries(byName, entries);

        var chaosPerExalted = TryGetChaosValue(byName, ExaltedOrb);
        var chaosPerDivine = TryGetChaosValue(byName, DivineOrb);
        double? exaltedPerDivine = chaosPerDivine is > 0 && chaosPerExalted is > 0
            ? chaosPerDivine.Value / chaosPerExalted.Value
            : null;

        var definitions = BuildDefinitions(entries);
        var items = new List<CurrencyMarketPulseItem>(definitions.Count);

        foreach (var definition in definitions)
        {
            byName.TryGetValue(definition.Name, out var entry);
            items.Add(BuildPulseItem(definition, entry, chaosPerExalted, chaosPerDivine));
        }

        return new CurrencyMarketPulseSnapshot
        {
            League = league,
            GeneratedAt = DateTimeOffset.UtcNow,
            ChaosPerExalted = chaosPerExalted,
            ChaosPerDivine = chaosPerDivine,
            ExaltedPerDivine = exaltedPerDivine,
            Items = items
                .OrderByDescending(i => i.SortRank)
                .ThenBy(i => i.CurrencyName, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    private static CurrencyMarketPulseItem BuildPulseItem(
        PulseCurrencyDefinition definition,
        CachedPriceEntry? entry,
        double? chaosPerExalted,
        double? chaosPerDivine)
    {
        if (entry is null || entry.ChaosValue <= 0)
        {
            return new CurrencyMarketPulseItem
            {
                CurrencyName = definition.Name,
                Group = definition.Group,
                Note = definition.Note,
                SortRank = definition.SortRank,
                Reasoning = "No poe.ninja data cached for this currency yet."
            };
        }

        CurrencyTrend trend;
        double score = 0;
        TrendSignal? signal = null;
        string? reasoning = null;

        if (entry.SparklineData is { Length: >= 2 })
        {
            trend = TrendAdvisor.AnalyzeTrend(entry);
            var scored = TrendAdvisor.ScoreCurrency(trend);
            score = scored.Score;
            signal = scored.Signal;
            reasoning = scored.Reasoning;
        }
        else
        {
            trend = new CurrencyTrend
            {
                CurrencyName = entry.Name,
                CurrentChaosValue = entry.ChaosValue,
                Icon = entry.Icon,
                RocPercent = entry.TotalChange ?? 0,
                Roc24hPercent = 0,
                VolatilityPercent = 0,
                IsAccelerating = false,
                SparklineData = entry.SparklineData
            };
            reasoning = "Current value available, but no sparkline history is cached yet.";
        }

        return new CurrencyMarketPulseItem
        {
            CurrencyName = definition.Name,
            Group = definition.Group,
            Note = definition.Note,
            SortRank = definition.SortRank,
            ChaosValue = entry.ChaosValue,
            ExaltedValue = chaosPerExalted is > 0 ? entry.ChaosValue / chaosPerExalted.Value : null,
            DivineValue = chaosPerDivine is > 0 ? entry.ChaosValue / chaosPerDivine.Value : null,
            Icon = entry.Icon,
            RocPercent = trend.RocPercent,
            Roc24hPercent = trend.Roc24hPercent,
            VolatilityPercent = trend.VolatilityPercent,
            IsAccelerating = trend.IsAccelerating,
            CompositeScore = score,
            Signal = signal,
            Reasoning = reasoning,
            SparklineData = entry.SparklineData
        };
    }

    private static List<PulseCurrencyDefinition> BuildDefinitions(IReadOnlyList<CachedPriceEntry> entries)
    {
        var definitions = new Dictionary<string, PulseCurrencyDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in BaseDefinitions)
            definitions[definition.Name] = definition;

        foreach (var entry in entries)
        {
            if (!entry.Name.Contains("Jeweller", StringComparison.OrdinalIgnoreCase))
                continue;

            definitions.TryAdd(entry.Name, new PulseCurrencyDefinition(
                entry.Name,
                "Sockets",
                "socket-link progression",
                710));
        }

        return definitions.Values.ToList();
    }

    private static void EnsureCoreCurrencyEntries(
        Dictionary<string, CachedPriceEntry> byName,
        IReadOnlyList<CachedPriceEntry> entries)
    {
        byName.TryAdd(ChaosOrb, new CachedPriceEntry
        {
            Name = ChaosOrb,
            ChaosValue = 1.0
        });

        var anyEntry = entries.FirstOrDefault();
        if (anyEntry?.ChaosPerDivine is > 0)
        {
            byName.TryAdd(DivineOrb, new CachedPriceEntry
            {
                Name = DivineOrb,
                ChaosValue = anyEntry.ChaosPerDivine.Value,
                DivineValue = 1.0
            });
        }

        if (anyEntry?.ChaosPerDivine is > 0 && anyEntry.ExaltedPerDivine is > 0)
        {
            byName.TryAdd(ExaltedOrb, new CachedPriceEntry
            {
                Name = ExaltedOrb,
                ChaosValue = anyEntry.ChaosPerDivine.Value / anyEntry.ExaltedPerDivine.Value
            });
        }
    }

    private static double? TryGetChaosValue(IReadOnlyDictionary<string, CachedPriceEntry> byName, string name) =>
        byName.TryGetValue(name, out var entry) && entry.ChaosValue > 0 ? entry.ChaosValue : null;

    private sealed record PulseCurrencyDefinition(string Name, string Group, string Note, int SortRank);
}
