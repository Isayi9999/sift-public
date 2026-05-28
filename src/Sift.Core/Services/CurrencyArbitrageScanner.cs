using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public sealed class CurrencyArbitrageScanner : ICurrencyArbitrageScanner
{
    private const string DivineOrb = "Divine Orb";
    private const string ExaltedOrb = "Exalted Orb";
    private const string ChaosOrb = "Chaos Orb";

    private static readonly Dictionary<string, double> ExchangeGoldCosts = new(StringComparer.OrdinalIgnoreCase)
    {
        [DivineOrb] = 800,
        [ExaltedOrb] = 120,
        [ChaosOrb] = 160,
        ["Vaal Orb"] = 160,
        ["Orb of Annulment"] = 1000,
        ["Perfect Exalted Orb"] = 1000,
        ["Perfect Jeweller's Orb"] = 1000,
        ["Architect's Orb"] = 250,
        ["Omen of Corruption"] = 450,
        ["Uncut Support Gem (Level 5)"] = 500
    };

    private readonly IPricingCacheRepository _cache;
    private readonly ICurrencyArbitrageQuoteProvider _quoteProvider;

    public CurrencyArbitrageScanner(
        IPricingCacheRepository cache,
        ICurrencyArbitrageQuoteProvider quoteProvider)
    {
        _cache = cache;
        _quoteProvider = quoteProvider;
    }

    public async Task<CurrencyArbitrageSnapshot> ScanAsync(
        string league,
        CurrencyArbitrageOptions? options = null,
        CancellationToken ct = default)
    {
        options ??= new CurrencyArbitrageOptions();
        var byCategory = await LoadEntriesAsync(league, ct);
        var (exaltedPerDivine, chaosPerDivine) = ResolveBaselines(byCategory);
        var currencyValues = BuildCurrencyValues(byCategory, exaltedPerDivine, chaosPerDivine);
        var startingCurrency = ResolveCurrency(options.StartingCurrency, currencyValues) ?? DivineOrb;
        var targetCurrency = ResolveCurrency(options.TargetCurrency, currencyValues) ?? DivineOrb;
        var startValue = currencyValues[startingCurrency];
        var targetValue = currencyValues[targetCurrency];
        var inspected = 0;

        var quoteCandidates = byCategory
            .SelectMany(kvp => kvp.Value.Select(entry => new Candidate(kvp.Key, entry)))
            .Where(c => HasQuoteCandidate(c.Entry))
            .OrderByDescending(c => c.Entry.VolumePrimaryValue ?? 0.0)
            .ThenByDescending(c => c.Entry.PrimaryValue ?? c.Entry.DivineValue ?? 0.0)
            .ToList();
        var candidates = SelectCandidates(quoteCandidates, options.MaxItemsToInspect);

        var opportunities = new List<CurrencyArbitrageOpportunity>();
        var gate = new SemaphoreSlim(Math.Max(1, options.MaxConcurrentQuoteRequests));
        var now = DateTimeOffset.UtcNow;

        var tasks = candidates.Select(async candidate =>
        {
            await gate.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                var quote = MergeQuotes(
                    await _quoteProvider.GetQuoteAsync(league, candidate.Category, candidate.Entry, ct),
                    BuildOverviewQuote(candidate.Entry));
                if (quote is null)
                    return;

                Interlocked.Increment(ref inspected);
                var found = BuildOpportunities(
                    candidate.Category,
                    candidate.Entry,
                    quote,
                    exaltedPerDivine,
                    chaosPerDivine,
                    currencyValues,
                    startValue,
                    targetValue,
                    options,
                    now);

                if (found.Count == 0)
                    return;

                lock (opportunities)
                    opportunities.AddRange(found);
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);

        var minProfit = Math.Clamp(options.MinProfitPercent, 0.0, 1000.0);
        var recipes = BuildRecipes(byCategory, chaosPerDivine, minProfit, options)
            .Take(Math.Max(1, options.MaxResults))
            .ToList();

        return new CurrencyArbitrageSnapshot
        {
            League = league,
            StartingCurrency = startingCurrency,
            TargetCurrency = targetCurrency,
            ScannedAt = now,
            ExaltedPerDivine = exaltedPerDivine,
            ChaosPerDivine = chaosPerDivine,
            ItemsAvailable = quoteCandidates.Count,
            ItemsInspected = inspected,
            AvailableCurrencies = currencyValues.Values
                .OrderByDescending(c => c.ChaosValue)
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .Select(c => c.Name)
                .ToList(),
            Opportunities = opportunities
                .OrderByDescending(o => o.Overall)
                .ThenByDescending(o => o.ProfitPercent)
                .Take(Math.Max(1, options.MaxResults))
                .ToList(),
            Recipes = recipes
        };
    }

    private async Task<Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>> LoadEntriesAsync(
        string league,
        CancellationToken ct)
    {
        var result = new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>();
        foreach (var category in Enum.GetValues<PricingCategory>())
        {
            result[category] = await _cache.GetEntriesAsync(league, category, ct);
        }

        return result;
    }

    private static IReadOnlyList<Candidate> SelectCandidates(
        IReadOnlyList<Candidate> candidates,
        int maxItemsToInspect)
    {
        var limit = Math.Max(1, maxItemsToInspect);
        var perCategory = Math.Max(2, limit / Math.Max(1, Enum.GetValues<PricingCategory>().Length));
        var selected = new List<Candidate>(limit);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in candidates.GroupBy(c => c.Category))
        {
            foreach (var candidate in group
                         .OrderByDescending(c => c.Entry.VolumePrimaryValue ?? 0.0)
                         .ThenByDescending(c => c.Entry.PrimaryValue ?? c.Entry.DivineValue ?? 0.0)
                         .Take(perCategory))
            {
                AddCandidate(candidate);
            }
        }

        foreach (var candidate in candidates
                     .OrderByDescending(c => c.Entry.VolumePrimaryValue ?? 0.0)
                     .ThenByDescending(c => c.Entry.PrimaryValue ?? c.Entry.DivineValue ?? 0.0))
        {
            AddCandidate(candidate);
            if (selected.Count >= limit)
                break;
        }

        return selected;

        void AddCandidate(Candidate candidate)
        {
            if (selected.Count >= limit)
                return;

            if (seen.Add($"{candidate.Category}:{candidate.Entry.Name}"))
                selected.Add(candidate);
        }
    }

    private static IReadOnlyList<CurrencyArbitrageOpportunity> BuildOpportunities(
        PricingCategory category,
        CachedPriceEntry entry,
        CurrencyArbitrageQuote quote,
        double? exaltedPerDivine,
        double? chaosPerDivine,
        IReadOnlyDictionary<string, CurrencyValue> currencyValues,
        CurrencyValue startValue,
        CurrencyValue targetValue,
        CurrencyArbitrageOptions options,
        DateTimeOffset now)
    {
        var opportunities = new List<CurrencyArbitrageOpportunity>(4);
        if (quote.DivinePerItem is not > 0)
            return opportunities;

        if (quote.ExaltedPerItem is > 0 && exaltedPerDivine is > 0)
        {
            opportunities.AddRange(BuildDirectionalOpportunities(
                category,
                entry,
                "exalted",
                ExaltedOrb,
                quote.DivinePerItem.Value,
                quote.ExaltedPerItem.Value,
                exaltedPerDivine.Value,
                quote.DivineVolume,
                quote.ExaltedVolume,
                MaxAbs(quote.DivineChangePercent, quote.ExaltedChangePercent),
                currencyValues,
                startValue,
                targetValue,
                options,
                now));
        }

        if (quote.ChaosPerItem is > 0 && chaosPerDivine is > 0)
        {
            opportunities.AddRange(BuildDirectionalOpportunities(
                category,
                entry,
                "chaos",
                ChaosOrb,
                quote.DivinePerItem.Value,
                quote.ChaosPerItem.Value,
                chaosPerDivine.Value,
                quote.DivineVolume,
                quote.ChaosVolume,
                MaxAbs(quote.DivineChangePercent, quote.ChaosChangePercent),
                currencyValues,
                startValue,
                targetValue,
                options,
                now));
        }

        return opportunities;
    }

    private static IReadOnlyList<CurrencyArbitrageOpportunity> BuildDirectionalOpportunities(
        PricingCategory category,
        CachedPriceEntry entry,
        string routeKind,
        string otherCurrencyName,
        double divinePerItem,
        double otherPerItem,
        double baselineOtherPerDivine,
        double divineVolume,
        double otherVolume,
        double quoteChangePercent,
        IReadOnlyDictionary<string, CurrencyValue> currencyValues,
        CurrencyValue startValue,
        CurrencyValue targetValue,
        CurrencyArbitrageOptions options,
        DateTimeOffset now)
    {
        var opportunities = new List<CurrencyArbitrageOpportunity>(1);
        var impliedOtherPerDivine = otherPerItem / divinePerItem;
        var divineValue = currencyValues[DivineOrb];
        var otherValue = currencyValues[otherCurrencyName];

        var edge = impliedOtherPerDivine / baselineOtherPerDivine - 1.0;
        var quantity = divinePerItem < 1.0
            ? Math.Max(1, (int)Math.Ceiling(1.0 / divinePerItem))
            : 1;
        var divineIn = quantity * divinePerItem;
        var otherOut = quantity * otherPerItem;
        var opportunity = BuildOpportunity(
            category,
            entry,
            routeKind,
            otherCurrencyName,
            BuildRouteLabel(startValue, divineValue, otherValue, targetValue),
            divinePerItem,
            otherPerItem,
            baselineOtherPerDivine,
            impliedOtherPerDivine,
            divineVolume,
            otherVolume,
            quoteChangePercent,
            edge,
            quantity,
            divineIn,
            divineIn,
            otherOut,
            divineValue,
            otherValue,
            startValue,
            targetValue,
            BuildPlaybook(
                startValue,
                divineValue,
                otherValue,
                targetValue,
                quantity,
                entry.Name,
                divineIn,
                otherOut),
            options,
            now);
        if (opportunity is not null)
            opportunities.Add(opportunity);

        return opportunities;
    }

    private static CurrencyArbitrageOpportunity? BuildOpportunity(
        PricingCategory category,
        CachedPriceEntry entry,
        string routeKind,
        string otherCurrencyName,
        string routeLabel,
        double divinePerItem,
        double otherPerItem,
        double baselineOtherPerDivine,
        double impliedOtherPerDivine,
        double divineVolume,
        double otherVolume,
        double quoteChangePercent,
        double edge,
        int quantity,
        double startingDivine,
        double coreStartAmount,
        double coreEndAmount,
        CurrencyValue coreStartValue,
        CurrencyValue coreEndValue,
        CurrencyValue startValue,
        CurrencyValue targetValue,
        string playbookPrefix,
        CurrencyArbitrageOptions options,
        DateTimeOffset now)
    {
        var profitPercent = edge * 100.0;
        var minProfit = Math.Clamp(options.MinProfitPercent, 0.0, 1000.0);
        if (profitPercent < minProfit)
            return null;

        var maxProfit = Math.Max(minProfit, options.MaxProfitPercent);
        if (profitPercent > maxProfit)
            return null;

        if (!options.IncludeLowVolume &&
            options.MaxQuoteChangePercent > 0 &&
            quoteChangePercent > options.MaxQuoteChangePercent)
        {
            return null;
        }

        var volumeMin = MinPositive(divineVolume, otherVolume);
        if (volumeMin < Math.Max(0.0, options.MinVolume))
            return null;

        var fillRatio = volumeMin > 0 ? quantity / volumeMin : 1.0;
        if (!options.IncludeLowVolume && fillRatio > Math.Max(0.0, options.MaxFillRatio))
            return null;

        var estimatedGoldCost = EstimateGoldCost(category, entry.Name, coreEndValue.Name, quantity, coreEndAmount);
        if (!options.IncludeLowVolume && options.MaxGoldCost > 0 && estimatedGoldCost > options.MaxGoldCost)
            return null;

        var startingAmount = ConvertAmount(coreStartAmount, coreStartValue, startValue);
        var endingAmount = ConvertAmount(coreEndAmount, coreEndValue, targetValue);
        var startingTargetAmount = ConvertAmount(startingAmount, startValue, targetValue);
        var profitAmount = endingAmount - startingTargetAmount;

        var roundTripProfitPercent = startingTargetAmount > 0
            ? (endingAmount / startingTargetAmount - 1.0) * 100.0
            : profitPercent;

        var profitRating = Clamp01((profitPercent - minProfit) / 60.0);
        var liquidityRating = Clamp01(Math.Log10(volumeMin + 1.0) / 2.0);
        var fillRating = 1.0 - Clamp01(fillRatio / Math.Max(0.01, options.MaxFillRatio));
        var goldRating = options.MaxGoldCost > 0
            ? 1.0 - Clamp01(estimatedGoldCost / options.MaxGoldCost)
            : 1.0;
        var executionRating = Clamp01((liquidityRating * 0.55) + (fillRating * 0.30) + (goldRating * 0.15));
        var overall = Clamp01((profitRating * 0.65) + (executionRating * 0.35));
        var divinePer100KGold = estimatedGoldCost > 0
            ? edge / estimatedGoldCost * 100_000.0
            : 0.0;

        return new CurrencyArbitrageOpportunity
        {
            Id = $"{routeKind}:{routeLabel}:{category}:{entry.Name}",
            ItemName = entry.Name,
            Category = category,
            RouteKind = routeKind,
            OtherCurrencyName = otherCurrencyName,
            RouteLabel = routeLabel,
            ItemIcon = entry.Icon,
            DetailsUrl = entry.DetailsId is not null
                ? $"https://poe.ninja/poe2/economy/currency?detailsId={Uri.EscapeDataString(entry.DetailsId)}"
                : null,
            DivinePrice = divinePerItem,
            OtherPrice = otherPerItem,
            BaselineOtherPerDivine = baselineOtherPerDivine,
            ImpliedOtherPerDivine = impliedOtherPerDivine,
            Edge = edge,
            VolumeDivineLeg = divineVolume,
            VolumeOtherLeg = otherVolume,
            VolumeMin = volumeMin,
            FillRatio = fillRatio,
            EstimatedGoldCost = estimatedGoldCost,
            DivinePer100KGold = divinePer100KGold,
            QuoteChangePercent = quoteChangePercent,
            StartingDivine = startingDivine,
            StartingCurrencyName = startValue.Name,
            TargetCurrencyName = targetValue.Name,
            StartingAmount = startingAmount,
            EndingAmount = endingAmount,
            ProfitAmount = profitAmount,
            ItemQuantity = quantity,
            ProfitRating = profitRating,
            ExecutionRating = executionRating,
            Overall = overall,
            Playbook = $"{playbookPrefix} ({FormatSignedAmount(profitAmount)} {CurrencyUnit(targetValue.Name)}, {roundTripProfitPercent:+0.0;-0.0;0.0}%)",
            PricedAt = now
        };
    }

    private static List<CurrencyArbitrageRecipe> BuildRecipes(
        IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> byCategory,
        double? chaosPerDivine,
        double minProfitPercent,
        CurrencyArbitrageOptions options)
    {
        var recipes = new List<CurrencyArbitrageRecipe>();

        foreach (var (category, entries) in byCategory)
        {
            var byName = entries
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(GetDivinePriceOrZero).First(), StringComparer.OrdinalIgnoreCase);

            foreach (var lower in byName.Values)
            {
                var higherName = ResolveHigherTierName(lower.Name, byName);
                if (higherName is null || !byName.TryGetValue(higherName, out var higher))
                    continue;

                var lowerDivine = GetDivinePrice(lower, chaosPerDivine);
                var higherDivine = GetDivinePrice(higher, chaosPerDivine);
                if (lowerDivine is not > 0 || higherDivine is not > 0)
                    continue;

                var cost = lowerDivine.Value * 3.0;
                var profit = higherDivine.Value - cost;
                if (profit <= 0)
                    continue;

                var profitPercent = profit / cost * 100.0;
                if (profitPercent < minProfitPercent)
                    continue;

                var maxProfitPercent = Math.Max(minProfitPercent, options.MaxRecipeProfitPercent);
                if (profitPercent > maxProfitPercent)
                    continue;

                var volumeMin = MinPositive(lower.VolumePrimaryValue ?? 0.0, higher.VolumePrimaryValue ?? 0.0);
                if (volumeMin < Math.Max(0.0, options.MinVolume) && !options.IncludeLowVolume)
                    continue;

                recipes.Add(new CurrencyArbitrageRecipe
                {
                    Id = $"recipe:{category}:{lower.Name}:{higher.Name}",
                    Category = category,
                    LowerTierName = lower.Name,
                    HigherTierName = higher.Name,
                    LowerIcon = lower.Icon,
                    HigherIcon = higher.Icon,
                    LowerDivinePrice = lowerDivine.Value,
                    HigherDivinePrice = higherDivine.Value,
                    CostDivine = cost,
                    ProfitDivine = profit,
                    VolumeMin = volumeMin,
                    ProfitPercent = profitPercent,
                    Playbook = $"Vendor 3 {lower.Name} -> 1 {higher.Name}; cost {FormatAmount(cost)} div, value {FormatAmount(higherDivine.Value)} div"
                });
            }
        }

        return recipes
            .OrderByDescending(r => r.ProfitPercent)
            .ThenByDescending(r => r.ProfitDivine)
            .ToList();
    }

    private static string? ResolveHigherTierName(
        string lowerName,
        IReadOnlyDictionary<string, CachedPriceEntry> byName)
    {
        if (lowerName.StartsWith("Lesser ", StringComparison.OrdinalIgnoreCase))
            return lowerName["Lesser ".Length..];

        if (lowerName.StartsWith("Greater ", StringComparison.OrdinalIgnoreCase))
            return null;

        var greater = $"Greater {lowerName}";
        return byName.ContainsKey(greater) ? greater : null;
    }

    private static bool HasQuoteCandidate(CachedPriceEntry entry) =>
        !string.IsNullOrWhiteSpace(entry.DetailsId) || BuildOverviewQuote(entry) is not null;

    private static CurrencyArbitrageQuote? BuildOverviewQuote(CachedPriceEntry entry)
    {
        var divinePerItem = entry.PrimaryValue is > 0 &&
                            IsCurrencyId(entry.PrimaryCurrency, "divine")
            ? entry.PrimaryValue.Value
            : entry.DivineValue;

        if (divinePerItem is not > 0)
            return null;

        double? exaltedPerItem = null;
        double? chaosPerItem = null;
        var maxVolumeCurrency = NormalizeCurrencyId(entry.MaxVolumeCurrency);
        if (entry.MaxVolumeRate is > 0)
        {
            if (maxVolumeCurrency == "exalted")
                exaltedPerItem = 1.0 / entry.MaxVolumeRate.Value;
            else if (maxVolumeCurrency == "chaos")
                chaosPerItem = 1.0 / entry.MaxVolumeRate.Value;
        }

        if (exaltedPerItem is null && chaosPerItem is null)
            return null;

        var volume = entry.VolumePrimaryValue ?? 0.0;
        return new CurrencyArbitrageQuote
        {
            DivinePerItem = divinePerItem,
            ExaltedPerItem = exaltedPerItem,
            ChaosPerItem = chaosPerItem,
            DivineVolume = volume,
            ExaltedVolume = exaltedPerItem is not null ? volume : 0.0,
            ChaosVolume = chaosPerItem is not null ? volume : 0.0,
            Source = "poe.ninja overview"
        };
    }

    private static CurrencyArbitrageQuote? MergeQuotes(
        CurrencyArbitrageQuote? primary,
        CurrencyArbitrageQuote? fallback)
    {
        if (primary is null)
            return fallback;
        if (fallback is null)
            return primary;

        return new CurrencyArbitrageQuote
        {
            DivinePerItem = primary.DivinePerItem ?? fallback.DivinePerItem,
            ExaltedPerItem = primary.ExaltedPerItem ?? fallback.ExaltedPerItem,
            ChaosPerItem = primary.ChaosPerItem ?? fallback.ChaosPerItem,
            DivineVolume = primary.DivineVolume > 0 ? primary.DivineVolume : fallback.DivineVolume,
            ExaltedVolume = primary.ExaltedVolume > 0 ? primary.ExaltedVolume : fallback.ExaltedVolume,
            ChaosVolume = primary.ChaosVolume > 0 ? primary.ChaosVolume : fallback.ChaosVolume,
            DivineChangePercent = primary.DivineChangePercent != 0.0 ? primary.DivineChangePercent : fallback.DivineChangePercent,
            ExaltedChangePercent = primary.ExaltedChangePercent != 0.0 ? primary.ExaltedChangePercent : fallback.ExaltedChangePercent,
            ChaosChangePercent = primary.ChaosChangePercent != 0.0 ? primary.ChaosChangePercent : fallback.ChaosChangePercent,
            Source = primary.Source
        };
    }

    private static (double? ExaltedPerDivine, double? ChaosPerDivine) ResolveBaselines(
        IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> byCategory)
    {
        var all = byCategory.Values.SelectMany(e => e).ToList();
        var exalted = all.FirstOrDefault(e => e.ExaltedPerDivine is > 0)?.ExaltedPerDivine;
        var chaos = all.FirstOrDefault(e => e.ChaosPerDivine is > 0)?.ChaosPerDivine;

        if (!byCategory.TryGetValue(PricingCategory.Currency, out var currencies))
            return (exalted, chaos);

        var divineEntry = currencies.FirstOrDefault(e => e.Name.Equals(DivineOrb, StringComparison.OrdinalIgnoreCase));
        var exaltedEntry = currencies.FirstOrDefault(e => e.Name.Equals(ExaltedOrb, StringComparison.OrdinalIgnoreCase));
        var chaosEntry = currencies.FirstOrDefault(e => e.Name.Equals(ChaosOrb, StringComparison.OrdinalIgnoreCase));

        if (exalted is not > 0)
        {
            var exaltedDivine = GetDivinePrice(exaltedEntry, chaos);
            if (exaltedDivine is > 0)
                exalted = 1.0 / exaltedDivine.Value;
            else if (divineEntry?.ChaosValue is > 0 && exaltedEntry?.ChaosValue is > 0)
                exalted = divineEntry.ChaosValue / exaltedEntry.ChaosValue;
        }

        if (chaos is not > 0)
        {
            var chaosDivine = GetDivinePrice(chaosEntry, chaos);
            if (chaosDivine is > 0)
                chaos = 1.0 / chaosDivine.Value;
            else if (divineEntry?.ChaosValue is > 0)
                chaos = divineEntry.ChaosValue;
        }

        return (exalted, chaos);
    }

    private static double? GetDivinePrice(CachedPriceEntry? entry, double? chaosPerDivine)
    {
        if (entry is null)
            return null;

        if (entry.PrimaryValue is > 0 && IsCurrencyId(entry.PrimaryCurrency, "divine"))
            return entry.PrimaryValue.Value;

        if (entry.DivineValue is > 0)
            return entry.DivineValue.Value;

        if (chaosPerDivine is > 0 && entry.ChaosValue > 0)
            return entry.ChaosValue / chaosPerDivine.Value;

        return null;
    }

    private static double GetDivinePriceOrZero(CachedPriceEntry entry) =>
        GetDivinePrice(entry, null) ?? 0.0;

    private static string BuildPlaybook(
        CurrencyValue startValue,
        CurrencyValue coreStartValue,
        CurrencyValue coreEndValue,
        CurrencyValue targetValue,
        int quantity,
        string itemName,
        double coreStartAmount,
        double coreEndAmount)
    {
        var parts = new List<string>();
        var startingAmount = ConvertAmount(coreStartAmount, coreStartValue, startValue);
        if (!SameCurrency(startValue, coreStartValue))
            parts.Add($"{FormatAmount(startingAmount)} {CurrencyUnit(startValue.Name)} -> {FormatAmount(coreStartAmount)} {CurrencyUnit(coreStartValue.Name)}");
        else
            parts.Add($"{FormatAmount(coreStartAmount)} {CurrencyUnit(coreStartValue.Name)}");

        parts.Add($"buy {quantity:N0} {itemName}");
        parts.Add($"sell for {FormatAmount(coreEndAmount)} {CurrencyUnit(coreEndValue.Name)}");

        if (!SameCurrency(coreEndValue, targetValue))
        {
            var targetAmount = ConvertAmount(coreEndAmount, coreEndValue, targetValue);
            parts.Add($"convert to {FormatAmount(targetAmount)} {CurrencyUnit(targetValue.Name)}");
        }

        return string.Join(" -> ", parts);
    }

    private static string BuildRouteLabel(
        CurrencyValue startValue,
        CurrencyValue coreStartValue,
        CurrencyValue coreEndValue,
        CurrencyValue targetValue)
    {
        var parts = new List<string>();
        Add(startValue);
        Add(coreStartValue);
        parts.Add("Item");
        Add(coreEndValue);
        Add(targetValue);
        return string.Join(" -> ", parts);

        void Add(CurrencyValue value)
        {
            var label = CurrencyShort(value.Name);
            if (parts.Count == 0 || !parts[^1].Equals(label, StringComparison.OrdinalIgnoreCase))
                parts.Add(label);
        }
    }

    private static Dictionary<string, CurrencyValue> BuildCurrencyValues(
        IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> byCategory,
        double? exaltedPerDivine,
        double? chaosPerDivine)
    {
        var values = new Dictionary<string, CurrencyValue>(StringComparer.OrdinalIgnoreCase);

        if (byCategory.TryGetValue(PricingCategory.Currency, out var entries))
        {
            foreach (var entry in entries)
            {
                if (entry.ChaosValue > 0)
                    values[entry.Name] = new CurrencyValue(entry.Name, entry.ChaosValue);
            }
        }

        values[ChaosOrb] = new CurrencyValue(ChaosOrb, 1.0);
        if (chaosPerDivine is > 0)
            values[DivineOrb] = new CurrencyValue(DivineOrb, chaosPerDivine.Value);

        if (chaosPerDivine is > 0 && exaltedPerDivine is > 0)
            values[ExaltedOrb] = new CurrencyValue(ExaltedOrb, chaosPerDivine.Value / exaltedPerDivine.Value);

        values.TryAdd(DivineOrb, new CurrencyValue(DivineOrb, entriesOrEmpty(byCategory).FirstOrDefault(e => e.Name.Equals(DivineOrb, StringComparison.OrdinalIgnoreCase))?.ChaosValue ?? 1.0));
        values.TryAdd(ExaltedOrb, new CurrencyValue(ExaltedOrb, entriesOrEmpty(byCategory).FirstOrDefault(e => e.Name.Equals(ExaltedOrb, StringComparison.OrdinalIgnoreCase))?.ChaosValue ?? 1.0));

        return values;

        static IEnumerable<CachedPriceEntry> entriesOrEmpty(IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> source) =>
            source.TryGetValue(PricingCategory.Currency, out var currencyEntries) ? currencyEntries : Array.Empty<CachedPriceEntry>();
    }

    private static string? ResolveCurrency(
        string configured,
        IReadOnlyDictionary<string, CurrencyValue> values)
    {
        if (values.ContainsKey(configured))
            return configured;

        var normalized = configured.Trim();
        if (normalized.Equals("div", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("divine", StringComparison.OrdinalIgnoreCase))
            return values.ContainsKey(DivineOrb) ? DivineOrb : null;

        if (normalized.Equals("ex", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("exalt", StringComparison.OrdinalIgnoreCase))
            return values.ContainsKey(ExaltedOrb) ? ExaltedOrb : null;

        if (normalized.Equals("c", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("chaos", StringComparison.OrdinalIgnoreCase))
            return values.ContainsKey(ChaosOrb) ? ChaosOrb : null;

        if (normalized.Contains("annul", StringComparison.OrdinalIgnoreCase))
            return values.Keys.FirstOrDefault(k => k.Contains("annul", StringComparison.OrdinalIgnoreCase));

        return values.Keys.FirstOrDefault(k => k.Contains(normalized, StringComparison.OrdinalIgnoreCase));
    }

    private static double ConvertAmount(double amount, CurrencyValue from, CurrencyValue to) =>
        to.ChaosValue > 0 ? amount * from.ChaosValue / to.ChaosValue : 0.0;

    private static double EstimateGoldCost(
        PricingCategory category,
        string itemName,
        string payoutCurrencyName,
        int itemQuantity,
        double payoutAmount)
    {
        var itemGold = GetExchangeGoldCost(itemName, category);
        var payoutGold = GetExchangeGoldCost(payoutCurrencyName, PricingCategory.Currency);
        return Math.Max(0.0, itemQuantity * itemGold) + Math.Max(0.0, payoutAmount * payoutGold);
    }

    private static double GetExchangeGoldCost(string itemName, PricingCategory category)
    {
        if (ExchangeGoldCosts.TryGetValue(itemName, out var cost))
            return cost;

        if (itemName.StartsWith("Perfect ", StringComparison.OrdinalIgnoreCase))
            return 1000;
        if (itemName.StartsWith("Greater ", StringComparison.OrdinalIgnoreCase))
            return category switch
            {
                PricingCategory.Runes => 750,
                PricingCategory.Essences => 500,
                PricingCategory.Currency => 500,
                _ => 600
            };
        if (itemName.StartsWith("Lesser ", StringComparison.OrdinalIgnoreCase))
            return category switch
            {
                PricingCategory.Runes => 125,
                PricingCategory.Essences => 80,
                _ => 100
            };

        return category switch
        {
            PricingCategory.Currency => 1000,
            PricingCategory.Runes => 350,
            PricingCategory.Omens => 450,
            PricingCategory.UncutGems => 500,
            PricingCategory.LineageSupportGems => 1000,
            PricingCategory.Essences => 160,
            PricingCategory.Catalysts => 1000,
            PricingCategory.Fragments => 100,
            _ => 1000
        };
    }

    private static bool SameCurrency(CurrencyValue left, CurrencyValue right) =>
        left.Name.Equals(right.Name, StringComparison.OrdinalIgnoreCase);

    private static string CurrencyShort(string name)
    {
        if (name.Equals(DivineOrb, StringComparison.OrdinalIgnoreCase)) return "Div";
        if (name.Equals(ExaltedOrb, StringComparison.OrdinalIgnoreCase)) return "Ex";
        if (name.Equals(ChaosOrb, StringComparison.OrdinalIgnoreCase)) return "C";
        if (name.Contains("annul", StringComparison.OrdinalIgnoreCase)) return "Annul";
        return name.Replace(" Orb", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Perfect ", "", StringComparison.OrdinalIgnoreCase);
    }

    private static string CurrencyUnit(string name)
    {
        if (name.Equals(DivineOrb, StringComparison.OrdinalIgnoreCase)) return "div";
        if (name.Equals(ExaltedOrb, StringComparison.OrdinalIgnoreCase)) return "ex";
        if (name.Equals(ChaosOrb, StringComparison.OrdinalIgnoreCase)) return "c";
        if (name.Contains("annul", StringComparison.OrdinalIgnoreCase)) return "annul";
        return CurrencyShort(name);
    }

    private static bool IsCurrencyId(string? value, string id) =>
        NormalizeCurrencyId(value) == id;

    private static string? NormalizeCurrencyId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return value.Trim()
            .Replace("-", "", StringComparison.Ordinal)
            .Replace("_", "", StringComparison.Ordinal)
            .Replace(" ", "", StringComparison.Ordinal)
            .ToLowerInvariant();
    }

    private static double MinPositive(params double[] values)
    {
        var min = double.PositiveInfinity;
        foreach (var value in values)
        {
            if (value > 0 && value < min)
                min = value;
        }

        return double.IsPositiveInfinity(min) ? 0.0 : min;
    }

    private static double MaxAbs(params double[] values)
    {
        var max = 0.0;
        foreach (var value in values)
            max = Math.Max(max, Math.Abs(value));
        return max;
    }

    private static double Clamp01(double value) => Math.Clamp(value, 0.0, 1.0);

    private static string FormatAmount(double value)
    {
        if (value >= 100) return value.ToString("N0");
        if (value >= 10) return value.ToString("N1");
        if (value >= 1) return value.ToString("N2");
        if (value >= 0.01) return value.ToString("N3");
        return value.ToString("N5");
    }

    private static string FormatSignedAmount(double value)
    {
        if (Math.Abs(value) < 0.00001)
            return "0";

        var sign = value > 0 ? "+" : "-";
        return $"{sign}{FormatAmount(Math.Abs(value))}";
    }

    private sealed record Candidate(PricingCategory Category, CachedPriceEntry Entry);

    private sealed record CurrencyValue(string Name, double ChaosValue);
}
