using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class StashScannerServiceTests
{
    [Fact]
    public async Task ScanAsync_SkipsTabsWithMatchingHash()
    {
        var mockRepo = new MockStashScanRepository();

        await mockRepo.SaveItemHashAsync("Standard", "tab1", "existing-hash");

        var stashClient = new MockStashApiClient
        {
            Tabs = [new StashTab("tab1", "Tab 1", "Normal", 0, null, [])],
            TabContents =
            {
                ["tab1"] = new StashTabContents("tab1", "Tab 1", "Normal",
                    [CreateStashItem("item1")])
            }
        };

        var items = stashClient.TabContents["tab1"].Items;
        var sortedIds = items.Select(i => i.Id).OrderBy(id => id).ToList();
        var combined = string.Join("|", sortedIds);
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(combined));
        var expectedHash = Convert.ToHexStringLower(bytes);

        await mockRepo.SaveItemHashAsync("Standard", "tab1", expectedHash);

        var stateService = new StashScanStateService();
        var service = CreateService(stashClient, mockRepo, stateService);

        await service.ScanAsync("Standard", 1);

        var savedItems = await mockRepo.GetValuableItemsAsync("Standard", 0);
        Assert.Empty(savedItems);
    }

    [Fact]
    public async Task ScanAsync_ProcessesTabWithNewItems()
    {
        var mockRepo = new MockStashScanRepository();
        var stashClient = new MockStashApiClient
        {
            Tabs = [new StashTab("tab1", "Tab 1", "Normal", 0, null, [])],
            TabContents =
            {
                ["tab1"] = new StashTabContents("tab1", "Tab 1", "Normal",
                    [CreateStashItem("item1", name: "Chaos Orb", rarity: ItemRarity.Currency)])
            }
        };

        var pricingService = new MockPricingDataService
        {
            Estimate = new PriceEstimate
            {
                Source = "poe.ninja",
                ChaosValue = 1.0,
                FetchedAt = DateTimeOffset.UtcNow
            }
        };

        var stateService = new StashScanStateService();
        var service = CreateService(stashClient, mockRepo, stateService, pricingService: pricingService);

        await service.ScanAsync("Standard", 1);

        Assert.Equal(ScanStatus.Completed, stateService.CurrentProgress.Status);
        var savedItems = await mockRepo.GetValuableItemsAsync("Standard", 0);
        Assert.Single(savedItems);
        Assert.Equal("Chaos Orb", savedItems[0].Name);
        Assert.Equal("poe.ninja", savedItems[0].Source);
        Assert.Equal("High", savedItems[0].Confidence);
    }

    [Fact]
    public async Task ScanAsync_ReportsProgressEvents()
    {
        var stashClient = new MockStashApiClient
        {
            Tabs =
            [
                new StashTab("tab1", "Tab 1", "Normal", 0, null, []),
                new StashTab("tab2", "Tab 2", "Normal", 1, null, [])
            ],
            TabContents =
            {
                ["tab1"] = new StashTabContents("tab1", "Tab 1", "Normal", []),
                ["tab2"] = new StashTabContents("tab2", "Tab 2", "Normal", [])
            }
        };

        var stateService = new StashScanStateService();
        var progressUpdates = new List<StashScanProgress>();
        stateService.StateChanged += () => progressUpdates.Add(stateService.CurrentProgress);

        var service = CreateService(stashClient, new MockStashScanRepository(), stateService);

        await service.ScanAsync("Standard", 1);

        Assert.True(progressUpdates.Count >= 3);
        Assert.Equal(ScanStatus.Scanning, progressUpdates[0].Status);
        Assert.Equal(ScanStatus.Completed, progressUpdates[^1].Status);
    }

    [Fact]
    public async Task ScanAsync_CancellationStopsGracefully()
    {
        var stashClient = new MockStashApiClient
        {
            Tabs = [new StashTab("tab1", "Tab 1", "Normal", 0, null, [])],
            TabContents =
            {
                ["tab1"] = new StashTabContents("tab1", "Tab 1", "Normal",
                    [CreateStashItem("item1")])
            }
        };

        var stateService = new StashScanStateService();
        var cts = new CancellationTokenSource();
        cts.Cancel();

        var service = CreateService(stashClient, new MockStashScanRepository(), stateService);

        await service.ScanAsync("Standard", 1, cts.Token);

        Assert.Equal(ScanStatus.Idle, stateService.CurrentProgress.Status);
    }

    [Fact]
    public async Task ScanAsync_FiltersByMinValue()
    {
        var mockRepo = new MockStashScanRepository();
        var stashClient = new MockStashApiClient
        {
            Tabs = [new StashTab("tab1", "Tab 1", "Normal", 0, null, [])],
            TabContents =
            {
                ["tab1"] = new StashTabContents("tab1", "Tab 1", "Normal",
                [
                    CreateStashItem("item1", name: "Cheap Item", rarity: ItemRarity.Currency),
                    CreateStashItem("item2", name: "Expensive Item", rarity: ItemRarity.Currency)
                ])
            }
        };

        var callCount = 0;
        var pricingService = new MockPricingDataService
        {
            EstimateFunc = _ =>
            {
                callCount++;
                return new PriceEstimate
                {
                    Source = "poe.ninja",
                    ChaosValue = callCount == 1 ? 5.0 : 50.0,
                    FetchedAt = DateTimeOffset.UtcNow
                };
            }
        };

        var stateService = new StashScanStateService();
        var service = CreateService(stashClient, mockRepo, stateService, pricingService: pricingService);

        await service.ScanAsync("Standard", 10);

        var saved = await mockRepo.GetValuableItemsAsync("Standard", 10);
        Assert.Single(saved);
        Assert.Equal(50.0, saved[0].ChaosValue);
    }

    [Fact]
    public async Task ScanAsync_FlattensFolderTabs()
    {
        var stashClient = new MockStashApiClient
        {
            Tabs =
            [
                new StashTab("folder1", "My Folder", "Folder", 0, null,
                [
                    new StashTab("child1", "Child Tab", "Normal", 0, null, [])
                ])
            ],
            SubTabContents =
            {
                [("folder1", "child1")] = new StashTabContents("child1", "Child Tab", "Normal", [])
            }
        };

        var stateService = new StashScanStateService();
        var service = CreateService(stashClient, new MockStashScanRepository(), stateService);

        await service.ScanAsync("Standard", 1);

        Assert.Equal(ScanStatus.Completed, stateService.CurrentProgress.Status);
        Assert.Equal(1, stateService.CurrentProgress.TotalTabs);
    }

    private static StashItem CreateStashItem(
        string id = "test-id",
        string name = "Test Item",
        string typeLine = "Test Item",
        ItemRarity rarity = ItemRarity.Normal)
    {
        return new StashItem
        {
            Id = id,
            Name = name,
            TypeLine = typeLine,
            Rarity = rarity,
            ItemLevel = 1,
            ExplicitMods = [],
            ImplicitMods = [],
            Properties = [],
            Requirements = []
        };
    }

    private static StashScannerService CreateService(
        MockStashApiClient? stashClient = null,
        MockStashScanRepository? repo = null,
        StashScanStateService? stateService = null,
        MockPricingDataService? pricingService = null)
    {
        return new StashScannerService(
            stashClient ?? new MockStashApiClient(),
            pricingService ?? new MockPricingDataService(),
            new MockPoePricesClient(),
            new MockTradeApiClient(),
            repo ?? new MockStashScanRepository(),
            stateService ?? new StashScanStateService(),
            new NoOpRateLimiter());
    }

    private class NoOpRateLimiter : IGggRateLimiter
    {
        public Task AcquireAsync(RequestPriority priority = RequestPriority.Normal, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public RateLimitStatus CurrentStatus => new(0, 30, 60, false);
        public event Action<RateLimitStatus>? StatusChanged;
        public IReadOnlyDictionary<string, RuleRateLimitStatus> RuleStatuses => new Dictionary<string, RuleRateLimitStatus>();
        public event Action<RuleRateLimitStatus>? RuleStatusChanged;
    }

    private class MockStashApiClient : IStashApiClient
    {
        public IReadOnlyList<StashTab> Tabs { get; set; } = [];
        public Dictionary<string, StashTabContents> TabContents { get; } = new();
        public Dictionary<(string, string), StashTabContents> SubTabContents { get; } = new();

        public Task<IReadOnlyList<StashTab>> GetTabsAsync(string league, CancellationToken ct = default)
            => Task.FromResult(Tabs);

        public Task<StashTabContents> GetTabContentsAsync(string league, string tabId, CancellationToken ct = default)
            => Task.FromResult(TabContents.GetValueOrDefault(tabId)
                ?? new StashTabContents(tabId, "Tab", "Normal", []));

        public Task<StashTabContents> GetSubTabContentsAsync(string league, string tabId, string subTabId, CancellationToken ct = default)
            => Task.FromResult(SubTabContents.GetValueOrDefault((tabId, subTabId))
                ?? new StashTabContents(subTabId, "Tab", "Normal", []));
    }

    private class MockPricingDataService : IPricingDataService
    {
        public PriceEstimate? Estimate { get; set; }
        public Func<ParsedItem, PriceEstimate?>? EstimateFunc { get; set; }

        public Task InitializeAsync(string league, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<PriceEstimate?> GetEstimateAsync(ParsedItem item, string league, CancellationToken ct = default)
            => Task.FromResult(EstimateFunc is not null ? EstimateFunc(item) : Estimate);
    }

    private class MockPoePricesClient : IPoePricesClient
    {
        public Task<PoePriceEstimate?> GetPriceAsync(string league, string itemText, CancellationToken ct = default)
            => Task.FromResult<PoePriceEstimate?>(null);
    }

    private class MockTradeApiClient : ITradeApiClient
    {
        public Task<TradeSearchResponse> SearchAsync(TradeQuery query, CancellationToken ct = default)
            => Task.FromResult(new TradeSearchResponse("q1", [], 0));

        public Task<IReadOnlyList<TradeListing>> FetchListingsAsync(string queryId, IReadOnlyList<string> resultIds, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<TradeListing>>([]);
    }

    private class MockStashScanRepository : IStashScanRepository
    {
        private readonly Dictionary<string, string> _hashes = new();
        private readonly List<ValuableStashItem> _items = new();

        public Task<string?> GetItemHashAsync(string league, string tabId, CancellationToken ct = default)
        {
            _hashes.TryGetValue($"{league}:{tabId}", out var hash);
            return Task.FromResult(hash);
        }

        public Task SaveItemHashAsync(string league, string tabId, string itemHash, CancellationToken ct = default)
        {
            _hashes[$"{league}:{tabId}"] = itemHash;
            return Task.CompletedTask;
        }

        public Task SaveValuableItemsAsync(string league, IReadOnlyList<ValuableStashItem> items, CancellationToken ct = default)
        {
            _items.AddRange(items);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ValuableStashItem>> GetValuableItemsAsync(string league, double minChaosValue, CancellationToken ct = default)
        {
            return Task.FromResult<IReadOnlyList<ValuableStashItem>>(
                _items.Where(i => i.ChaosValue >= minChaosValue).OrderByDescending(i => i.ChaosValue).ToList());
        }

        public Task ClearLeagueDataAsync(string league, CancellationToken ct = default)
        {
            _items.Clear();
            return Task.CompletedTask;
        }

        public Task UpdateItemValueAsync(string league, string itemId, double chaosValue, double? divineValue, string source, string confidence, CancellationToken ct = default)
        {
            var item = _items.FirstOrDefault(i => i.ItemId == itemId);
            if (item is not null)
            {
                var idx = _items.IndexOf(item);
                _items[idx] = item with { ChaosValue = chaosValue, DivineValue = divineValue, Source = source, Confidence = confidence };
            }
            return Task.CompletedTask;
        }
    }
}
