using Microsoft.Extensions.Logging;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Trading;

public class PriceCheckService : IPriceCheckService
{
    private readonly IItemParser _itemParser;
    private readonly IStatDataService _statDataService;
    private readonly IBaseItemDataService _baseItemDataService;
    private readonly ITradeQueryBuilder _queryBuilder;
    private readonly ITradeApiClient _tradeApiClient;
    private readonly IPricingDataService _pricingDataService;
    private readonly IGggRateLimiter _rateLimiter;
    private readonly ILogger<PriceCheckService> _logger;

    public PriceCheckService(
        IItemParser itemParser,
        IStatDataService statDataService,
        IBaseItemDataService baseItemDataService,
        ITradeQueryBuilder queryBuilder,
        ITradeApiClient tradeApiClient,
        IPricingDataService pricingDataService,
        IGggRateLimiter rateLimiter,
        ILogger<PriceCheckService> logger)
    {
        _itemParser = itemParser;
        _statDataService = statDataService;
        _baseItemDataService = baseItemDataService;
        _queryBuilder = queryBuilder;
        _tradeApiClient = tradeApiClient;
        _pricingDataService = pricingDataService;
        _rateLimiter = rateLimiter;
        _logger = logger;
    }

    private static readonly string[] ResistanceTemplates =
        ["+10% to Fire Resistance", "+10% to Cold Resistance", "+10% to Lightning Resistance"];

    private static readonly string[] AttributeTemplates =
        ["+10 total to Strength", "+10 total to Dexterity", "+10 total to Intelligence"];

    private const string TotalElementalResistanceTemplate = "+10% total Elemental Resistance";
    private const string TotalAttributesTemplate = "+10 total to Attributes";

    private sealed record WeightedGroupPlan(string Label, WeightedStatGroup Group);

    private List<string> ResolveAllStatIds(string[] templates, List<ModFilterEntry> presentFilters)
    {
        var ids = new HashSet<string>(presentFilters.Select(f => f.StatId));
        foreach (var id in ResolveTemplateStatIds(templates))
            ids.Add(id);
        return ids.ToList();
    }

    private List<string> ResolveTemplateStatIds(string[] templates)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var template in templates)
        {
            var resolved = _statDataService.ResolveModText(template);
            if (resolved is not null)
                ids.Add(resolved.StatId);
        }
        return ids.ToList();
    }

    private static bool IsSimpleItem(ParsedItem item) =>
        item.Rarity is ItemRarity.Currency or ItemRarity.Gem or ItemRarity.DivinationCard;

    private static bool SupportsPoeNinjaEstimate(ParsedItem item) =>
        item.Rarity is ItemRarity.Currency or ItemRarity.Gem or ItemRarity.DivinationCard;

    private static bool NeedsBaseItemData(ParsedItem item) =>
        item.MapTier is null && item.Rarity is not (ItemRarity.Currency or ItemRarity.Gem or ItemRarity.DivinationCard or ItemRarity.Unique);

    private async Task<(PriceEstimate? Estimate, string? Error)> TryGetEstimateAsync(
        ParsedItem item, string league, CancellationToken cancellationToken)
    {
        if (!SupportsPoeNinjaEstimate(item))
            return (null, null);

        try
        {
            var estimate = await _pricingDataService.GetEstimateAsync(item, league, cancellationToken);
            return estimate is null
                ? (null, "No match found in poe.ninja data")
                : (estimate, null);
        }
        catch (Exception ex)
        {
            return (null, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    public async Task<PriceCheckContext?> PrepareAsync(
        string clipboardText, string league, double statThreshold = 0.9, CancellationToken cancellationToken = default)
    {
        var item = _itemParser.Parse(clipboardText);
        if (item is null)
            return null;

        var (estimate, estimateError) = await TryGetEstimateAsync(item, league, cancellationToken);

        if (IsSimpleItem(item))
        {
            return new PriceCheckContext
            {
                Item = item,
                League = league,
                Estimate = estimate,
                EstimateError = estimateError
            };
        }

        var needsBaseItemData = NeedsBaseItemData(item);
        var statInit = _statDataService.InitializeAsync(cancellationToken);
        var baseInit = needsBaseItemData
            ? _baseItemDataService.InitializeAsync(cancellationToken)
            : Task.CompletedTask;
        await Task.WhenAll(statInit, baseInit);

        var baseDefenses = needsBaseItemData
            ? _baseItemDataService.GetBaseDefenses(item.TypeLine)
            : null;

        string? resolvedBaseType = null;
        if (needsBaseItemData && item.Rarity is (ItemRarity.Magic or ItemRarity.Normal) && item.Name == item.TypeLine)
            resolvedBaseType = _baseItemDataService.ResolveBaseType(item.Name);
        else if (item.Name != item.TypeLine)
            resolvedBaseType = item.TypeLine;

        var modFilters = new List<ModFilterEntry>();
        var allMods = item.ImplicitMods.Concat(item.ExplicitMods);
        foreach (var mod in allMods)
        {
            var resolved = _statDataService.ResolveModText(mod);
            if (resolved is not null)
            {
                var entry = new ModFilterEntry
                {
                    StatId = resolved.StatId,
                    ModText = resolved.ModText,
                    Value = resolved.Value,
                    Operator = FilterOperator.Min
                };
                if (entry.Value.HasValue && entry.UsesStatThreshold)
                    entry.Value = Math.Floor(entry.Value.Value * statThreshold);
                entry.Enabled = !entry.IsDefenseMod && !entry.IsRuneMod;
                modFilters.Add(entry);
            }
            else
            {
                modFilters.Add(new ModFilterEntry
                {
                    StatId = string.Empty,
                    ModText = mod,
                    Value = null,
                    Enabled = false,
                    Operator = FilterOperator.Min
                });
            }
        }

        var isWhiteOrMagic = item.Rarity is ItemRarity.Normal or ItemRarity.Magic;
        var isLevelingItem = item.ItemLevel is >= 1 and <= 50;

        return new PriceCheckContext
        {
            Item = item,
            League = league,
            BaseDefenses = baseDefenses,
            ResolvedBaseType = resolvedBaseType,
            Estimate = estimate,
            ModFilters = modFilters,
            ItemLevelEnabled = isLevelingItem,
            ItemLevelMin = item.ItemLevel,
            ItemLevelOperator = isLevelingItem ? FilterOperator.Max : FilterOperator.Min,
            ArmourEnabled = item.Armour.HasValue,
            ArmourMin = ApplyThreshold(item.Armour, statThreshold),
            ArmourOperator = FilterOperator.Min,
            EvasionEnabled = item.Evasion.HasValue,
            EvasionMin = ApplyThreshold(item.Evasion, statThreshold),
            EvasionOperator = FilterOperator.Min,
            EnergyShieldEnabled = item.EnergyShield.HasValue,
            EnergyShieldMin = ApplyThreshold(item.EnergyShield, statThreshold),
            EnergyShieldOperator = FilterOperator.Min,
            SocketsEnabled = false,
            SocketsMin = item.Sockets,
            SocketsOperator = FilterOperator.Min,
            Corrupted = CorruptedFilter.Any,
            WeightedResistances = modFilters.Any(f => f.Enabled && f.IsResistanceMod),
            WeightedAttributes = modFilters.Any(f => f.Enabled && f.IsAttributeMod),
            MatchRarity = isWhiteOrMagic,
            MatchBaseType = isWhiteOrMagic
        };
    }

    private static int? ApplyThreshold(int? value, double threshold)
    {
        return value.HasValue ? (int)Math.Floor(value.Value * threshold) : null;
    }

    public async Task<PriceCheckResult> SearchAsync(
        PriceCheckContext context, RequestPriority priority = RequestPriority.High, CancellationToken cancellationToken = default)
    {
        try
        {
            var enabledFilters = context.ModFilters
                .Where(f => f.Enabled && !string.IsNullOrEmpty(f.StatId))
                .ToList();

            var weightedGroups = new List<WeightedGroupPlan>();
            var replacedStatIds = new HashSet<string>(StringComparer.Ordinal);
            var additionalStatFilters = new List<StatFilter>();

            if (context.WeightedResistances)
            {
                var resFilters = enabledFilters.Where(f => f.IsResistanceMod).ToList();
                if (resFilters.Count > 0)
                {
                    var totalMin = resFilters.Sum(f => f.Value ?? 0);
                    var pseudoTotalRes = _statDataService.ResolveModText(TotalElementalResistanceTemplate)?.StatId;
                    if (pseudoTotalRes is not null)
                    {
                        foreach (var filter in resFilters)
                            replacedStatIds.Add(filter.StatId);
                        additionalStatFilters.Add(new StatFilter(pseudoTotalRes, new MinMax(Min: totalMin)));
                    }
                    else
                    {
                        var allResIds = ResolveAllStatIds(ResistanceTemplates, resFilters);
                        weightedGroups.Add(new WeightedGroupPlan("resistances", new WeightedStatGroup(allResIds, totalMin)));
                    }
                }
            }

            if (context.WeightedAttributes)
            {
                var attrFilters = enabledFilters.Where(f => f.IsAttributeMod).ToList();
                if (attrFilters.Count > 1)
                {
                    var totalMin = attrFilters.Sum(f => f.Value ?? 0);
                    var pseudoTotalAttrs = _statDataService.ResolveModText(TotalAttributesTemplate)?.StatId;
                    if (pseudoTotalAttrs is not null)
                    {
                        foreach (var filter in attrFilters)
                            replacedStatIds.Add(filter.StatId);
                        additionalStatFilters.Add(new StatFilter(pseudoTotalAttrs, new MinMax(Min: totalMin)));
                    }
                    else
                    {
                        var allAttrIds = ResolveTemplateStatIds(AttributeTemplates);
                        if (allAttrIds.Count > 0)
                        {
                            foreach (var filter in attrFilters)
                                replacedStatIds.Add(filter.StatId);
                            weightedGroups.Add(new WeightedGroupPlan("attributes", new WeightedStatGroup(allAttrIds, totalMin)));
                        }
                    }
                }
            }

            var query = BuildSearchQuery(context, enabledFilters, weightedGroups, replacedStatIds, additionalStatFilters);

            TradeSearchResponse searchResult;
            var warnings = new List<string>();
            try
            {
                await _rateLimiter.AcquireAsync(priority, cancellationToken);
                searchResult = await _tradeApiClient.SearchAsync(query, cancellationToken);
            }
            catch (HttpRequestException ex) when (weightedGroups.Count > 0 && IsTradeQueryComplexityFailure(ex))
            {
                var reducedWeightedSearch = weightedGroups.Count > 1
                    ? await TrySearchWithSingleWeightedGroupAsync(
                        context, enabledFilters, weightedGroups, replacedStatIds, additionalStatFilters, priority, cancellationToken)
                    : null;

                if (reducedWeightedSearch.HasValue)
                {
                    query = reducedWeightedSearch.Value.Query;
                    searchResult = reducedWeightedSearch.Value.SearchResult;
                    warnings.Add(
                        $"Combined-stat search was too complex with all groups; used {reducedWeightedSearch.Value.GroupLabel} only.");
                }
                else
                {
                    warnings.Add($"Combined-stat search failed ({ex.StatusCode}): {ex.Message} - retrying without combined stats");
                    query = BuildSearchQuery(context, enabledFilters, [], replacedStatIds, additionalStatFilters);
                    await _rateLimiter.AcquireAsync(priority, cancellationToken);
                    searchResult = await _tradeApiClient.SearchAsync(query, cancellationToken);
                }
            }

            var result = await BuildResult(query, searchResult, context, priority, cancellationToken);
            if (warnings.Count > 0)
                return result with { Warnings = warnings };
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Price check failed for {Item}", context.Item?.Name);
            return new PriceCheckResult { Error = $"Price check failed: {ex.Message}" };
        }
    }

    private TradeQuery BuildSearchQuery(
        PriceCheckContext context,
        IReadOnlyList<ModFilterEntry> enabledFilters,
        IReadOnlyList<WeightedGroupPlan> weightedGroups,
        IReadOnlySet<string> replacedStatIds,
        IReadOnlyList<StatFilter> additionalStatFilters)
    {
        var weightedIds = new HashSet<string>(
            weightedGroups.SelectMany(g => g.Group.StatIds),
            StringComparer.Ordinal);
        var statFilters = enabledFilters
            .Where(f => !replacedStatIds.Contains(f.StatId)
                        && (weightedIds.Count == 0 || !weightedIds.Contains(f.StatId)))
            .Select(f => f.ToStatFilter())
            .ToList();
        statFilters.AddRange(additionalStatFilters);

        var query = _queryBuilder.Build(context, statFilters);
        if (weightedGroups.Count > 0)
            query = query with { WeightedGroups = weightedGroups.Select(g => g.Group).ToList() };
        return query with { InstantBuyout = context.InstantBuyout };
    }

    private async Task<(TradeQuery Query, TradeSearchResponse SearchResult, string GroupLabel)?> TrySearchWithSingleWeightedGroupAsync(
        PriceCheckContext context,
        IReadOnlyList<ModFilterEntry> enabledFilters,
        IReadOnlyList<WeightedGroupPlan> weightedGroups,
        IReadOnlySet<string> replacedStatIds,
        IReadOnlyList<StatFilter> additionalStatFilters,
        RequestPriority priority,
        CancellationToken cancellationToken)
    {
        foreach (var weightedGroup in weightedGroups)
        {
            var query = BuildSearchQuery(
                context,
                enabledFilters,
                [weightedGroup],
                replacedStatIds,
                additionalStatFilters);
            try
            {
                await _rateLimiter.AcquireAsync(priority, cancellationToken);
                var searchResult = await _tradeApiClient.SearchAsync(query, cancellationToken);
                return (query, searchResult, weightedGroup.Label);
            }
            catch (HttpRequestException ex) when (IsTradeQueryComplexityFailure(ex))
            {
                _logger.LogDebug(
                    ex,
                    "Combined-stat {GroupLabel} trade search was still too complex for {Item}",
                    weightedGroup.Label,
                    context.Item?.Name);
            }
        }

        return null;
    }

    private static bool IsTradeQueryComplexityFailure(HttpRequestException ex) =>
        ex.StatusCode is System.Net.HttpStatusCode.BadRequest
        || ex.Message.Contains("too complex", StringComparison.OrdinalIgnoreCase);

    private async Task<PriceCheckResult> BuildResult(
        TradeQuery query, TradeSearchResponse searchResult, PriceCheckContext context,
        RequestPriority priority, CancellationToken cancellationToken)
    {
        var fetchCount = priority == RequestPriority.Low ? 5 : 10;
        var idsToFetch = searchResult.ResultIds.Take(fetchCount).ToList();
        if (idsToFetch.Count > 0)
            await _rateLimiter.AcquireAsync(priority, cancellationToken);
        var listings = idsToFetch.Count > 0
            ? await _tradeApiClient.FetchListingsAsync(searchResult.QueryId, idsToFetch, cancellationToken)
            : [];

        var groups = listings
            .GroupBy(l => (l.Price.Currency, l.Price.Amount))
            .Select(g => new TradeListingGroup(
                new PriceAmount(g.Key.Amount, g.Key.Currency),
                g.Count()))
            .OrderBy(g => g.Price.Amount)
            .ToList();

        var tradeUrl = $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(context.League)}/{searchResult.QueryId}";

        return new PriceCheckResult
        {
            Item = context.Item,
            Query = query,
            Listings = listings,
            Groups = groups,
            TotalResultCount = searchResult.Total,
            TradeUrl = tradeUrl,
            Estimate = context.Estimate,
            Confidence = PriceCheckResult.ComputeConfidence(searchResult.Total, listings)
        };
    }
}
