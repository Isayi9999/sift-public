using System.Security.Cryptography;
using System.Text;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Parsing;

namespace Sift.Core.Services;

public class StashScannerService : IStashScannerService
{
    private readonly IStashApiClient _stashApiClient;
    private readonly IPricingDataService _pricingDataService;
    private readonly IPoePricesClient _poePricesClient;
    private readonly ITradeApiClient _tradeApiClient;
    private readonly IStashScanRepository _repository;
    private readonly IStashScanStateService _stateService;
    private readonly IGggRateLimiter _rateLimiter;

    private const int MaxTradeDeepDiveItems = 10;
    private const double DeepDiveThreshold = 10.0;

    public StashScannerService(
        IStashApiClient stashApiClient,
        IPricingDataService pricingDataService,
        IPoePricesClient poePricesClient,
        ITradeApiClient tradeApiClient,
        IStashScanRepository repository,
        IStashScanStateService stateService,
        IGggRateLimiter rateLimiter)
    {
        _stashApiClient = stashApiClient;
        _pricingDataService = pricingDataService;
        _poePricesClient = poePricesClient;
        _tradeApiClient = tradeApiClient;
        _repository = repository;
        _stateService = stateService;
        _rateLimiter = rateLimiter;
    }

    public async Task ScanAsync(string league, double minValueThreshold, CancellationToken cancellationToken = default)
    {
        try
        {
            _stateService.UpdateProgress(new StashScanProgress
            {
                Status = ScanStatus.Scanning,
                CurrentTabName = "Initializing pricing data..."
            });

            await _pricingDataService.InitializeAsync(league, cancellationToken);

            await _rateLimiter.AcquireAsync(RequestPriority.Low, cancellationToken);
            var tabs = await _stashApiClient.GetTabsAsync(league, cancellationToken);
            var flatTabs = FlattenTabs(tabs);

            var allValuedItems = new List<ValuableStashItem>();
            var totalItems = 0;

            for (var i = 0; i < flatTabs.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var (tab, parentId) = flatTabs[i];

                _stateService.UpdateProgress(new StashScanProgress
                {
                    Status = ScanStatus.Scanning,
                    TotalTabs = flatTabs.Count,
                    ScannedTabs = i,
                    TotalItems = totalItems,
                    ValuedItems = allValuedItems.Count,
                    EstimatedTotalValue = allValuedItems.Sum(x => x.ChaosValue),
                    CurrentTabName = tab.Name,
                    Items = allValuedItems
                });

                StashTabContents contents;
                try
                {
                    await _rateLimiter.AcquireAsync(RequestPriority.Low, cancellationToken);
                    contents = parentId is not null
                        ? await _stashApiClient.GetSubTabContentsAsync(league, parentId, tab.Id, cancellationToken)
                        : await _stashApiClient.GetTabContentsAsync(league, tab.Id, cancellationToken);
                }
                catch (HttpRequestException)
                {
                    continue;
                }

                if (contents.Items.Count == 0) continue;

                totalItems += contents.Items.Count;

                var currentHash = ComputeItemHash(contents.Items);
                var storedHash = await _repository.GetItemHashAsync(league, tab.Id, cancellationToken);

                if (storedHash == currentHash)
                    continue;

                var tabItems = await ValueItemsAsync(contents.Items, tab.Id, tab.Name, league, minValueThreshold, cancellationToken);

                if (tabItems.Count > 0)
                {
                    allValuedItems.AddRange(tabItems);
                    await _repository.SaveValuableItemsAsync(league, tabItems, cancellationToken);
                }

                await _repository.SaveItemHashAsync(league, tab.Id, currentHash, cancellationToken);
            }

            var deepDiveCandidates = allValuedItems
                .Where(item => item.Confidence != "High" && item.ChaosValue >= DeepDiveThreshold)
                .OrderByDescending(item => item.ChaosValue)
                .Take(MaxTradeDeepDiveItems)
                .ToList();

            foreach (var candidate in deepDiveCandidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await DeepDiveItemAsync(league, candidate, cancellationToken);
            }

            var finalItems = await _repository.GetValuableItemsAsync(league, minValueThreshold, cancellationToken);

            _stateService.UpdateProgress(new StashScanProgress
            {
                Status = ScanStatus.Completed,
                TotalTabs = flatTabs.Count,
                ScannedTabs = flatTabs.Count,
                TotalItems = totalItems,
                ValuedItems = finalItems.Count,
                EstimatedTotalValue = finalItems.Sum(x => x.ChaosValue),
                Items = finalItems
            });
        }
        catch (OperationCanceledException)
        {
            _stateService.UpdateProgress(_stateService.CurrentProgress with
            {
                Status = ScanStatus.Idle,
                CurrentTabName = null
            });
        }
        catch (Exception ex)
        {
            _stateService.UpdateProgress(new StashScanProgress
            {
                Status = ScanStatus.Error,
                ErrorMessage = ex.Message,
                Items = _stateService.CurrentProgress.Items
            });
        }
    }

    public async Task RecheckItemAsync(string league, ValuableStashItem item, CancellationToken cancellationToken = default)
    {
        await DeepDiveItemAsync(league, item, cancellationToken, RequestPriority.Normal);
        var items = await _repository.GetValuableItemsAsync(league, 0, cancellationToken);
        _stateService.UpdateProgress(_stateService.CurrentProgress with { Items = items });
    }

    private async Task<List<ValuableStashItem>> ValueItemsAsync(
        IReadOnlyList<StashItem> items, string tabId, string tabName,
        string league, double minValue, CancellationToken ct)
    {
        var result = new List<ValuableStashItem>();

        foreach (var item in items)
        {
            var parsed = StashItemConverter.ToParserItem(item);

            var estimate = await _pricingDataService.GetEstimateAsync(parsed, league, ct);
            if (estimate is not null)
            {
                var chaosValue = estimate.ChaosValue * (item.StackSize ?? 1);
                if (chaosValue >= minValue)
                {
                    result.Add(new ValuableStashItem
                    {
                        ItemId = item.Id,
                        Name = item.Name,
                        TypeLine = item.TypeLine,
                        Rarity = item.Rarity,
                        ItemLevel = item.ItemLevel,
                        TabId = tabId,
                        TabName = tabName,
                        ChaosValue = chaosValue,
                        DivineValue = estimate.DivineValue.HasValue
                            ? estimate.DivineValue.Value * (item.StackSize ?? 1)
                            : null,
                        Source = "poe.ninja",
                        Confidence = "High",
                        Icon = item.Icon,
                        ValuedAt = DateTimeOffset.UtcNow
                    });
                }
                continue;
            }

            if (item.Rarity is ItemRarity.Rare or ItemRarity.Magic)
            {
                try
                {
                    var itemText = StashItemConverter.BuildPseudoClipboardText(item);
                    var priceEstimate = await _poePricesClient.GetPriceAsync(league, itemText, ct);
                    if (priceEstimate is not null)
                    {
                        var avg = (priceEstimate.Min + priceEstimate.Max) / 2.0;
                        var confidence = priceEstimate.Confidence > 0.7 ? "Medium" : "Low";

                        if (avg >= minValue)
                        {
                            result.Add(new ValuableStashItem
                            {
                                ItemId = item.Id,
                                Name = item.Name,
                                TypeLine = item.TypeLine,
                                Rarity = item.Rarity,
                                ItemLevel = item.ItemLevel,
                                TabId = tabId,
                                TabName = tabName,
                                ChaosValue = avg,
                                DivineValue = null,
                                Source = "poeprices",
                                Confidence = confidence,
                                MinValue = priceEstimate.Min,
                                MaxValue = priceEstimate.Max,
                                Icon = item.Icon,
                                ValuedAt = DateTimeOffset.UtcNow
                            });
                        }
                    }
                }
                catch
                {
                }
            }
        }

        return result;
    }

    private async Task DeepDiveItemAsync(
        string league, ValuableStashItem item, CancellationToken ct,
        RequestPriority priority = RequestPriority.Low)
    {
        try
        {
            var query = new TradeQuery
            {
                League = league,
                Name = item.Rarity == ItemRarity.Unique ? item.Name : null,
                Type = item.TypeLine,
                InstantBuyout = true
            };

            await _rateLimiter.AcquireAsync(priority, ct);
            var searchResult = await _tradeApiClient.SearchAsync(query, ct);
            if (searchResult.Total == 0) return;

            var idsToFetch = searchResult.ResultIds.Take(10).ToList();
            await _rateLimiter.AcquireAsync(priority, ct);
            var listings = await _tradeApiClient.FetchListingsAsync(searchResult.QueryId, idsToFetch, ct);

            if (listings.Count == 0) return;

            var chaosValues = listings
                .Select(l => l.Price.Currency.Contains("divine", StringComparison.OrdinalIgnoreCase)
                    ? l.Price.Amount * 100
                    : l.Price.Amount)
                .OrderBy(v => v)
                .ToList();

            var median = chaosValues[chaosValues.Count / 2];

            await _repository.UpdateItemValueAsync(
                league, item.ItemId, median, median / 100.0, "trade", "High", ct);
        }
        catch
        {
        }
    }

    private static List<(StashTab Tab, string? ParentId)> FlattenTabs(IReadOnlyList<StashTab> tabs)
    {
        var result = new List<(StashTab, string?)>();
        foreach (var tab in tabs)
        {
            if (tab.Children.Count > 0)
            {
                foreach (var child in tab.Children)
                    result.Add((child, tab.Id));
            }
            else
            {
                result.Add((tab, null));
            }
        }
        return result;
    }

    private static string ComputeItemHash(IReadOnlyList<StashItem> items)
    {
        var sortedIds = items.Select(i => i.Id).OrderBy(id => id).ToList();
        var combined = string.Join("|", sortedIds);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(combined));
        return Convert.ToHexStringLower(bytes);
    }
}
