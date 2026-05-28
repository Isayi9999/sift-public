using Microsoft.Extensions.Logging.Abstractions;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Trading;
using Xunit;

namespace Sift.Core.Tests;

public class PriceCheckServiceTests
{
    [Fact]
    public async Task PrepareAsync_RareItem_DoesNotBlockOnPricingEstimate()
    {
        var pricing = new RecordingPricingDataService();
        var service = CreateService(
            pricing: pricing,
            statData: new RecordingStatDataService(),
            baseItems: new RecordingBaseItemDataService());

        var context = await service.PrepareAsync("rare", "Standard");

        Assert.NotNull(context);
        Assert.Equal(0, pricing.GetEstimateCalls);
        Assert.Null(context!.Estimate);
        Assert.Null(context.EstimateError);
        Assert.Contains(context.ModFilters, f => f.StatId == "explicit.stat_123" && f.Value == 40);
    }

    [Fact]
    public async Task PrepareAsync_SimpleItem_UsesPricingEstimate()
    {
        var pricing = new RecordingPricingDataService
        {
            Estimate = new PriceEstimate
            {
                Source = "test",
                ChaosValue = 12,
                FetchedAt = DateTimeOffset.UtcNow
            }
        };
        var service = CreateService(
            item: new ParsedItem
            {
                Name = "Chaos Orb",
                TypeLine = "Chaos Orb",
                Rarity = ItemRarity.Currency
            },
            pricing: pricing,
            statData: new RecordingStatDataService(),
            baseItems: new RecordingBaseItemDataService());

        var context = await service.PrepareAsync("currency", "Standard");

        Assert.NotNull(context);
        Assert.Equal(1, pricing.GetEstimateCalls);
        Assert.Equal(12, context!.Estimate?.ChaosValue);
    }

    [Fact]
    public async Task PrepareAsync_UniqueItem_SkipsEstimateAndBaseDataButResolvesMods()
    {
        var pricing = new RecordingPricingDataService();
        var statData = new RecordingStatDataService();
        var baseItems = new RecordingBaseItemDataService();
        var service = CreateService(
            item: MutatedUniqueItem,
            pricing: pricing,
            statData: statData,
            baseItems: baseItems);

        var context = await service.PrepareAsync("unique", "Standard");

        Assert.NotNull(context);
        Assert.Equal(ItemRarity.Unique, context!.Item.Rarity);
        Assert.Contains(context.ModFilters, f =>
            f.StatId == "explicit.stat_poison_magnitude"
            && f.ModText == "10% increased Magnitude of Poison you inflict (mutated)"
            && f.Value == 9
            && f.Enabled);
        Assert.Contains(context.ModFilters, f =>
            f.StatId == "rune.stat_attack_speed"
            && f.ModText == "8% increased Attack Speed (rune)"
            && f.Value == 7
            && !f.Enabled);
        Assert.Equal(0, pricing.GetEstimateCalls);
        Assert.Equal(1, statData.InitializeCalls);
        Assert.Equal(0, baseItems.InitializeCalls);
    }

    [Fact]
    public async Task PrepareAsync_LowItemLevelItem_DefaultsItemLevelToMaxFilter()
    {
        var service = CreateService(item: LowLevelUniqueItem);

        var context = await service.PrepareAsync("unique", "Standard");

        Assert.NotNull(context);
        Assert.True(context!.ItemLevelEnabled);
        Assert.Equal(5, context.ItemLevelMin);
        Assert.Equal(FilterOperator.Max, context.ItemLevelOperator);
    }

    [Fact]
    public async Task SearchAsync_UniqueItem_UsesNormalTradeQueryWithEnabledStatFilters()
    {
        var tradeApi = new RecordingTradeApiClient();
        var service = CreateService(item: MutatedUniqueItem, tradeApi: tradeApi);
        var context = await service.PrepareAsync("unique", "Standard");
        context!.InstantBuyout = false;

        var result = await service.SearchAsync(context);

        Assert.Null(result.Error);
        Assert.NotNull(tradeApi.LastQuery);
        Assert.Equal("Plaguefinger", tradeApi.LastQuery!.Name);
        Assert.Equal("Gauze Wraps", tradeApi.LastQuery.Type);
        Assert.False(tradeApi.LastQuery.InstantBuyout);
        Assert.Null(tradeApi.LastQuery.Category);
        Assert.Contains(tradeApi.LastQuery.Stats, s =>
            s.Id == "explicit.stat_poison_magnitude" && s.Value?.Min == 9);
        Assert.DoesNotContain(tradeApi.LastQuery.Stats, s => s.Id.StartsWith("rune.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PrepareAsync_BeltCharmSlots_ResolvesAndDoesNotThreshold()
    {
        var service = CreateService(item: BeltWithCharmSlots);

        var context = await service.PrepareAsync("belt", "Standard", statThreshold: 0.5);

        Assert.NotNull(context);
        Assert.Contains(context!.ModFilters, f =>
            f.StatId == "implicit.stat_1416292992"
            && f.ModText == "Has 2 Charm Slots (implicit)"
            && f.Value == 2
            && f.Enabled);
    }

    [Fact]
    public async Task SearchAsync_PseudoAttributes_UsesPseudoTotalStat()
    {
        var tradeApi = new RecordingTradeApiClient();
        var service = CreateService(item: AttributeItem, tradeApi: tradeApi);
        var context = await service.PrepareAsync("attributes", "Standard", statThreshold: 1);

        var result = await service.SearchAsync(context!);

        Assert.Null(result.Error);
        Assert.NotNull(tradeApi.LastQuery);
        Assert.Contains(tradeApi.LastQuery!.Stats, s =>
            s.Id == "pseudo.pseudo_total_attributes" && s.Value?.Min == 50);
        Assert.DoesNotContain(tradeApi.LastQuery.Stats, s =>
            s.Id is "explicit.stat_strength" or "explicit.stat_dexterity");
        Assert.Empty(tradeApi.LastQuery.WeightedGroups);
    }

    [Fact]
    public async Task PrepareAsync_InitializesStatAndBaseDataInParallel()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var statData = new RecordingStatDataService { InitGate = gate.Task };
        var baseItems = new RecordingBaseItemDataService { InitGate = gate.Task };
        var service = CreateService(statData: statData, baseItems: baseItems);

        var prepareTask = service.PrepareAsync("rare", "Standard");

        await Task.WhenAll(statData.Started.Task, baseItems.Started.Task).WaitAsync(TimeSpan.FromSeconds(1));
        gate.SetResult();
        var context = await prepareTask.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.NotNull(context);
        Assert.Equal(1, statData.InitializeCalls);
        Assert.Equal(1, baseItems.InitializeCalls);
    }

    private static PriceCheckService CreateService(
        ParsedItem? item = null,
        RecordingPricingDataService? pricing = null,
        RecordingStatDataService? statData = null,
        RecordingBaseItemDataService? baseItems = null,
        ITradeApiClient? tradeApi = null)
    {
        return new PriceCheckService(
            new StubItemParser(item ?? RareItem),
            statData ?? new RecordingStatDataService(),
            baseItems ?? new RecordingBaseItemDataService(),
            new TradeQueryBuilder(),
            tradeApi ?? new NoOpTradeApiClient(),
            pricing ?? new RecordingPricingDataService(),
            new NoOpRateLimiter(),
            NullLogger<PriceCheckService>.Instance);
    }

    private static readonly ParsedItem RareItem = new()
    {
        Name = "Tempest Shell",
        TypeLine = "Runic Vestment",
        Rarity = ItemRarity.Rare,
        ItemClass = "Body Armours",
        ItemLevel = 75,
        Armour = 312,
        EnergyShield = 85,
        ExplicitMods = ["+45 to maximum Life"]
    };

    private static readonly ParsedItem MutatedUniqueItem = new()
    {
        Name = "Plaguefinger",
        TypeLine = "Gauze Wraps",
        Rarity = ItemRarity.Unique,
        ItemClass = "Gloves",
        ItemLevel = 82,
        Quality = 20,
        Evasion = 14,
        EnergyShield = 11,
        Sockets = 2,
        IsCorrupted = true,
        ExplicitMods =
        [
            "8% increased Attack Speed (rune)",
            "20% increased Magnitude of Damaging Ailments you inflict (rune)",
            "47% increased Evasion and Energy Shield",
            "6% increased Attack Speed",
            "All Damage from Hits Contributes to Poison Magnitude",
            "10% increased Magnitude of Poison you inflict (mutated)"
        ]
    };

    private static readonly ParsedItem LowLevelUniqueItem = new()
    {
        Name = "Mystic Talons",
        TypeLine = "Nettle Talisman",
        Rarity = ItemRarity.Unique,
        ItemClass = "Amulets",
        ItemLevel = 5,
        ExplicitMods =
        [
            "40% increased Physical Damage",
            "+2 to Level of all Melee Skills"
        ]
    };

    private static readonly ParsedItem BeltWithCharmSlots = new()
    {
        Name = "Fine Belt",
        TypeLine = "Fine Belt",
        Rarity = ItemRarity.Normal,
        ItemClass = "Belts",
        ItemLevel = 70,
        ImplicitMods = ["Has 2 Charm Slots (implicit)"]
    };

    private static readonly ParsedItem AttributeItem = new()
    {
        Name = "Tempest Hold",
        TypeLine = "Ruby Ring",
        Rarity = ItemRarity.Rare,
        ItemClass = "Rings",
        ItemLevel = 80,
        ExplicitMods =
        [
            "+20 total to Strength",
            "+30 total to Dexterity"
        ]
    };

    private sealed class StubItemParser(ParsedItem item) : IItemParser
    {
        public ParsedItem? Parse(string clipboardText) => item;
    }

    private sealed class RecordingStatDataService : IStatDataService
    {
        public int InitializeCalls { get; private set; }
        public Task InitGate { get; init; } = Task.CompletedTask;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            InitializeCalls++;
            Started.TrySetResult();
            await InitGate.WaitAsync(cancellationToken);
        }

        public ResolvedMod? ResolveModText(string modText) => modText switch
        {
            "+45 to maximum Life" => new ResolvedMod("explicit.stat_123", modText, 45),
            "8% increased Attack Speed (rune)" => new ResolvedMod("rune.stat_attack_speed", modText, 8),
            "20% increased Magnitude of Damaging Ailments you inflict (rune)" =>
                new ResolvedMod("rune.stat_damaging_ailment_magnitude", modText, 20),
            "47% increased Evasion and Energy Shield" =>
                new ResolvedMod("explicit.stat_evasion_energy_shield", modText, 47),
            "6% increased Attack Speed" => new ResolvedMod("explicit.stat_attack_speed", modText, 6),
            "All Damage from Hits Contributes to Poison Magnitude" =>
                new ResolvedMod("explicit.stat_hits_contribute_to_poison", modText, null),
            "10% increased Magnitude of Poison you inflict (mutated)" =>
                new ResolvedMod("explicit.stat_poison_magnitude", modText, 10),
            "Has 2 Charm Slots (implicit)" => new ResolvedMod("implicit.stat_1416292992", modText, 2),
            "+20 total to Strength" => new ResolvedMod("explicit.stat_strength", modText, 20),
            "+30 total to Dexterity" => new ResolvedMod("explicit.stat_dexterity", modText, 30),
            "+10 total to Attributes" => new ResolvedMod("pseudo.pseudo_total_attributes", modText, 10),
            _ => null
        };

        public string? GetCurrencyImageUrl(string currencyId) => null;
        public string? ResolveModTemplate(string modTemplateText) => null;
        public IReadOnlyList<(string StatId, string Text)> SearchStats(string searchText, int maxResults = 20) => [];
    }

    private sealed class RecordingBaseItemDataService : IBaseItemDataService
    {
        public int InitializeCalls { get; private set; }
        public Task InitGate { get; init; } = Task.CompletedTask;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            InitializeCalls++;
            Started.TrySetResult();
            await InitGate.WaitAsync(cancellationToken);
        }

        public BaseItemDefenses? GetBaseDefenses(string typeLine) =>
            new(312, null, 85, 1, 10);

        public string? ResolveBaseType(string fullName) => fullName;
    }

    private sealed class RecordingPricingDataService : IPricingDataService
    {
        public int GetEstimateCalls { get; private set; }
        public PriceEstimate? Estimate { get; init; }

        public Task InitializeAsync(string league, CancellationToken ct = default) => Task.CompletedTask;

        public Task<PriceEstimate?> GetEstimateAsync(ParsedItem item, string league, CancellationToken ct = default)
        {
            GetEstimateCalls++;
            return Task.FromResult(Estimate);
        }
    }

    private sealed class NoOpTradeApiClient : ITradeApiClient
    {
        public Task<TradeSearchResponse> SearchAsync(TradeQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TradeSearchResponse("query", [], 0));

        public Task<IReadOnlyList<TradeListing>> FetchListingsAsync(
            string queryId,
            IReadOnlyList<string> resultIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TradeListing>>([]);
    }

    private sealed class RecordingTradeApiClient : ITradeApiClient
    {
        public TradeQuery? LastQuery { get; private set; }

        public Task<TradeSearchResponse> SearchAsync(TradeQuery query, CancellationToken cancellationToken = default)
        {
            LastQuery = query;
            return Task.FromResult(new TradeSearchResponse("query", [], 0));
        }

        public Task<IReadOnlyList<TradeListing>> FetchListingsAsync(
            string queryId,
            IReadOnlyList<string> resultIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TradeListing>>([]);
    }

    private sealed class NoOpRateLimiter : IGggRateLimiter
    {
        public Task AcquireAsync(RequestPriority priority = RequestPriority.Normal, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public RateLimitStatus CurrentStatus { get; } = new(0, 30, 60, false);
        public event Action<RateLimitStatus>? StatusChanged;
        public IReadOnlyDictionary<string, RuleRateLimitStatus> RuleStatuses { get; } =
            new Dictionary<string, RuleRateLimitStatus>();
        public event Action<RuleRateLimitStatus>? RuleStatusChanged;
    }
}
