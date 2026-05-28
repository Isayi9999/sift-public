using Bunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data;
using Sift.UI.Pages;
using Xunit;

namespace Sift.UI.Tests;

public class CraftingAdvisorTests : BunitContext
{
    [Fact]
    public void Renders_LoadDataButton_WhenNotInitialized()
    {

        RegisterServices(initialized: false, stayUninitialized: true);

        var cut = Render<CraftingAdvisor>();

        cut.WaitForState(() => cut.Markup.Contains("Load Data"));
        Assert.Contains("Load Data", cut.Markup);
    }

    [Fact]
    public void Renders_ItemInputSection_WhenInitialized()
    {
        RegisterServices(initialized: true);

        var cut = Render<CraftingAdvisor>();

        var textarea = cut.Find("textarea");
        Assert.NotNull(textarea);
        Assert.Contains("Paste item text", textarea.GetAttribute("placeholder"));
        Assert.DoesNotContain("craft-anoint-search", cut.Markup);

        var analyzeBtn = cut.Find("button.stash-btn-primary");
        Assert.Contains("Analyze Item", analyzeBtn.TextContent);
    }

    [Fact]
    public void Renders_ParseError_WhenAnalyzeWithEmptyInput()
    {
        RegisterServices(initialized: true);

        var cut = Render<CraftingAdvisor>();
        cut.Find("button.stash-btn-primary").Click();

        Assert.Contains("Paste item text first", cut.Markup);
    }

    [Fact]
    public void Renders_ItemDisplay_AfterAnalyze()
    {
        var item = MakeTestItem();
        RegisterServices(initialized: true, analyzeResult: item);

        var cut = Render<CraftingAdvisor>();

        cut.Find("textarea").Change("Item: Rusted Cuirass");
        cut.Find("button.stash-btn-primary").Click();

        cut.WaitForState(() => cut.Markup.Contains("craft-item-header"));
        Assert.Contains("Rusted Cuirass", cut.Markup);
        Assert.Contains("Body Armour", cut.Markup);
        Assert.Contains("ilvl 82", cut.Markup);
    }

    [Fact]
    public void Renders_GoalSelection_AfterItemAnalyzed()
    {
        var item = MakeTestItem();
        RegisterServices(initialized: true, analyzeResult: item);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();

        cut.WaitForState(() => cut.Markup.Contains("Desired Mods"));
        Assert.Contains("Desired Mods", cut.Markup);
        Assert.Contains("All", cut.Markup);
    }

    [Fact]
    public void Renders_RecipeTimeline_AfterPlanning()
    {
        var item = MakeTestItem();
        var recipe = new CraftingRecipe
        {
            Steps =
            [
                new RecipeStep
                {
                    Order = 1,
                    Action = "Chaos Orb",
                    Goal = "Hit Increased Life",
                    Mechanic = "Spam chaos",
                    Type = RecipeStepType.SpamUntilHit,
                    EstimatedCostChaos = 100,
                    P25CostChaos = 50,
                    P50CostChaos = 70,
                    P75CostChaos = 140,
                    P90CostChaos = 230,
                    SuccessProbability = 0.01,
                    ExpectedAttempts = 100,
                },
            ],
            EstimatedTotalCostChaos = 100,
            MedianTotalCostChaos = 70,
            Summary = "1-step recipe targeting Increased Life. Estimated cost: 100c.",
        };
        RegisterServices(initialized: true, analyzeResult: item, planResult: recipe);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();

        cut.WaitForState(() => cut.Markup.Contains("Desired Mods"));

        var modOption = cut.Find(".craft-tree-group-row");
        modOption.Click();

        var planBtn = cut.FindAll("button.stash-btn-primary").Last();
        planBtn.Click();

        cut.WaitForState(() => cut.Markup.Contains("Crafting Recipe"));
        Assert.Contains("Chaos Orb", cut.Markup);
        Assert.Contains("Hit Increased Life", cut.Markup);
    }

    [Fact]
    public void ClearItem_ResetsToInputState()
    {
        var item = MakeTestItem();
        RegisterServices(initialized: true, analyzeResult: item);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();

        cut.WaitForState(() => cut.Markup.Contains("craft-item-header"));

        cut.Find(".craft-clear-btn").Click();

        Assert.Contains("Paste item text", cut.Markup);
        Assert.DoesNotContain("craft-item-header", cut.Markup);
    }

    [Fact]
    public void Renders_StrategySection_WithSideAnalysisAndStartingPoint()
    {
        var item = MakeTestItem();
        var sideAnalysis = new SideAnalysis
        {
            RecommendedFirstSide = ModSlotType.Prefix,
            PrefixTotalCost = 500,
            SuffixTotalCost = 200,
            ModCosts =
            [
                new ModCostEstimate
                {
                    Mod = new GoalMod { ModGroup = "IncreasedLife", DisplayText = "+Life", SlotType = ModSlotType.Prefix },
                    Side = ModSlotType.Prefix,
                    CheapestCost = 500,
                    AcquisitionMethod = "Exalted Orb",
                },
            ],
        };
        var startingEval = new StartingPointEvaluation
        {
            Recommended = new StartingScenario
            {
                Type = StartingScenarioType.NormalBaseTransmute,
                Description = "Normal Rusted Cuirass + Transmute",
                EstimatedCost = 50,
                IsRecommended = true,
            },
            AllScenarios =
            [
                new StartingScenario
                {
                    Type = StartingScenarioType.NormalBaseTransmute,
                    Description = "Normal Rusted Cuirass + Transmute",
                    EstimatedCost = 50,
                    IsRecommended = true,
                },
                new StartingScenario
                {
                    Type = StartingScenarioType.MagicBaseFromTrade,
                    Description = "Buy Magic from trade",
                    EstimatedCost = 75,
                },
            ],
        };
        var recipe = MakeSimpleRecipe();
        RegisterServices(initialized: true, analyzeResult: item, planResult: recipe,
            sideAnalysis: sideAnalysis, startingEval: startingEval);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();
        cut.WaitForState(() => cut.Markup.Contains("Desired Mods"));
        cut.Find(".craft-tree-group-row").Click();
        cut.FindAll("button.stash-btn-primary").Last().Click();

        cut.WaitForState(() => cut.Markup.Contains("Strategy"));
        Assert.Contains("prefixes first", cut.Markup);
        Assert.Contains("500c prefix", cut.Markup);
        Assert.Contains("200c suffix", cut.Markup);
        Assert.Contains("Starting Point", cut.Markup);
        Assert.Contains("Normal Rusted Cuirass + Transmute", cut.Markup);
        Assert.Contains("Buy Magic from trade", cut.Markup);
    }

    [Fact]
    public void Renders_PhaseMarkers_InTimeline()
    {
        var item = MakeTestItem();
        var recipe = new CraftingRecipe
        {
            Steps =
            [
                new RecipeStep
                {
                    Order = 1, Action = "Orb of Transmutation", Goal = "Hit +Life",
                    Mechanic = "Transmute", Type = RecipeStepType.Transmute,
                    EstimatedCostChaos = 10, SuccessProbability = 0.5, ExpectedAttempts = 2,
                },
                new RecipeStep
                {
                    Order = 2, Action = "Fracturing Orb", Goal = "Lock +Life",
                    Mechanic = "Fracture", Type = RecipeStepType.Fracture,
                    Phase = CraftingPhase.Fracture,
                    EstimatedCostChaos = 100, SuccessProbability = 0.25, ExpectedAttempts = 4,
                    IsConditional = true, FailureAction = "Restart",
                },
                new RecipeStep
                {
                    Order = 3, Action = "Exalted Orb", Goal = "Fill 1 remaining open slot",
                    Mechanic = "Exalt slam", Type = RecipeStepType.FillRemaining,
                    Phase = CraftingPhase.Cleanup,
                    EstimatedCostChaos = 50, SuccessProbability = 1.0, ExpectedAttempts = 1,
                },
            ],
            EstimatedTotalCostChaos = 160,
            Summary = "3-step recipe.",
        };
        RegisterServices(initialized: true, analyzeResult: item, planResult: recipe);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();
        cut.WaitForState(() => cut.Markup.Contains("Desired Mods"));
        cut.Find(".craft-tree-group-row").Click();
        cut.FindAll("button.stash-btn-primary").Last().Click();

        cut.WaitForState(() => cut.Markup.Contains("Crafting Recipe"));
        Assert.Contains("Build Primary Side", cut.Markup);
        Assert.Contains("Fracture", cut.Markup);

    }

    [Fact]
    public void Renders_BrickWarning_ForWhittlingStep()
    {
        var item = MakeTestItem();
        var recipe = new CraftingRecipe
        {
            Steps =
            [
                new RecipeStep
                {
                    Order = 1, Action = "Chaos Orb", Goal = "Remove lowest-level junk suffix",
                    OmenName = "Omen of Whittling", Mechanic = "Chaos + Whittling",
                    Type = RecipeStepType.WhittlingCleanup,
                    EstimatedCostChaos = 80, SuccessProbability = 1.0, ExpectedAttempts = 1,
                    IsConditional = true, IsBrick = true,
                    FailureAction = "BRICK: If Whittling removes a desired mod, craft is destroyed. Restart cost: 500c.",
                    RestartCostChaos = 500, RecoveryCostChaos = null,
                },
            ],
            EstimatedTotalCostChaos = 80,
            Summary = "1-step recipe.",
        };
        RegisterServices(initialized: true, analyzeResult: item, planResult: recipe);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();
        cut.WaitForState(() => cut.Markup.Contains("Desired Mods"));
        cut.Find(".craft-tree-group-row").Click();
        cut.FindAll("button.stash-btn-primary").Last().Click();

        cut.WaitForState(() => cut.Markup.Contains("Crafting Recipe"));

        cut.InvokeAsync(() => cut.Find(".craft-step").Click());
        cut.WaitForState(() => cut.Markup.Contains("BRICK RISK"));
        Assert.Contains("Whittling", cut.Markup);
        Assert.Contains("Restart cost: 500c", cut.Markup);
    }

    [Fact]
    public void Renders_RecoveryComparison_ForFractureStep()
    {
        var item = MakeTestItem();
        var recipe = new CraftingRecipe
        {
            Steps =
            [
                new RecipeStep
                {
                    Order = 1, Action = "Fracturing Orb", Goal = "Lock +Life",
                    Mechanic = "Fracture", Type = RecipeStepType.Fracture,
                    EstimatedCostChaos = 300, SuccessProbability = 0.25, ExpectedAttempts = 4,
                    IsConditional = true,
                    FailureAction = "If fracture locks wrong mod — Restart cheaper. Recovery (chaos spam): ~800c. Restart: ~200c.",
                    RestartCostChaos = 200, RecoveryCostChaos = 800,
                },
            ],
            EstimatedTotalCostChaos = 300,
            Summary = "1-step recipe.",
        };
        RegisterServices(initialized: true, analyzeResult: item, planResult: recipe);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();
        cut.WaitForState(() => cut.Markup.Contains("Desired Mods"));
        cut.Find(".craft-tree-group-row").Click();
        cut.FindAll("button.stash-btn-primary").Last().Click();

        cut.WaitForState(() => cut.Markup.Contains("Crafting Recipe"));

        cut.InvokeAsync(() => cut.Find(".craft-step").Click());
        cut.WaitForState(() => cut.Markup.Contains("Restart cheaper"));
        Assert.Contains("Restart cheaper", cut.Markup);

        Assert.Contains("200c", cut.Markup);
        Assert.Contains("800c", cut.Markup);
    }

    [Fact]
    public void Renders_InvestmentTracker_ShowsCumulativeCost()
    {
        var item = MakeTestItem();
        var recipe = new CraftingRecipe
        {
            Steps =
            [
                new RecipeStep
                {
                    Order = 1, Action = "Orb of Transmutation", Goal = "Hit +Life",
                    Mechanic = "Transmute", Type = RecipeStepType.Transmute,
                    EstimatedCostChaos = 100, RiskAdjustedCostChaos = 100,
                    SuccessProbability = 0.5, ExpectedAttempts = 2,
                },
                new RecipeStep
                {
                    Order = 2, Action = "Exalted Orb", Goal = "Hit Strength",
                    Mechanic = "Exalt", Type = RecipeStepType.AugmentSlot,
                    EstimatedCostChaos = 200, RiskAdjustedCostChaos = 200,
                    SuccessProbability = 0.1, ExpectedAttempts = 10,
                },
            ],
            EstimatedTotalCostChaos = 300,
            Summary = "2-step recipe.",
        };
        RegisterServices(initialized: true, analyzeResult: item, planResult: recipe);

        var cut = Render<CraftingAdvisor>();
        cut.Find("textarea").Change("Item: test");
        cut.Find("button.stash-btn-primary").Click();
        cut.WaitForState(() => cut.Markup.Contains("Desired Mods"));
        cut.Find(".craft-tree-group-row").Click();
        cut.FindAll("button.stash-btn-primary").Last().Click();

        cut.WaitForState(() => cut.Markup.Contains("Crafting Recipe"));

        cut.InvokeAsync(() => cut.Find(".craft-step").Click());
        cut.WaitForState(() => cut.Markup.Contains("Invested: ~100"));

        Assert.Contains("Invested: ~100", cut.Markup);

        cut.InvokeAsync(() => cut.FindAll(".craft-step")[1].Click());
        Assert.Contains("Invested: ~300", cut.Markup);
    }

    private static CraftingRecipe MakeSimpleRecipe() => new()
    {
        Steps =
        [
            new RecipeStep
            {
                Order = 1, Action = "Chaos Orb", Goal = "Hit Increased Life",
                Mechanic = "Spam chaos", Type = RecipeStepType.SpamUntilHit,
                EstimatedCostChaos = 100, SuccessProbability = 0.01, ExpectedAttempts = 100,
                P25CostChaos = 50, P50CostChaos = 70, P75CostChaos = 140, P90CostChaos = 230,
            },
        ],
        EstimatedTotalCostChaos = 100,
        MedianTotalCostChaos = 70,
        Summary = "1-step recipe targeting Increased Life. Estimated cost: 100c.",
    };

    private void RegisterServices(bool initialized, CraftableItem? analyzeResult = null,
        CraftingRecipe? planResult = null, bool stayUninitialized = false,
        SideAnalysis? sideAnalysis = null, StartingPointEvaluation? startingEval = null)
    {
        var modPool = new List<ModDefinition>
        {
            new()
            {
                ModId = "life5", Name = "Increased Life", Group = "IncreasedLife",
                SlotType = ModSlotType.Prefix, RequiredLevel = 1, Tier = 5, Weight = 500,
                Stats = [new StatRange("life", 50, 70)], SpawnWeights = [],
                Text = "+50-70 to Maximum Life",
            },
            new()
            {
                ModId = "str1", Name = "Strength", Group = "Strength",
                SlotType = ModSlotType.Suffix, RequiredLevel = 1, Tier = 1, Weight = 500,
                Stats = [new StatRange("str", 10, 20)], SpawnWeights = [],
                Text = "+10-20 to Strength",
            },
        };

        Services.AddSingleton<ICraftingDataService>(new StubCraftingDataService
        {
            IsInit = initialized,
            StayUninitialized = stayUninitialized,
            ModPool = modPool,
        });
        Services.AddSingleton<ICraftingItemAnalyzer>(new StubItemAnalyzer { Result = analyzeResult });
        Services.AddSingleton<ICraftingRecipePlanner>(new StubRecipePlanner
        {
            Result = planResult,
            SideAnalysisResult = sideAnalysis,
            StartingEvalResult = startingEval,
        });
        Services.AddSingleton<IPricingCacheRepository>(new StubPricingCacheRepository());
        Services.AddSingleton<ITradeApiClient>(new StubTradeApiClient());
        Services.AddSingleton<IStatDataService>(new StubStatDataService());
        Services.AddSingleton<ICraftingPresetService>(new StubCraftingPresetService());
        Services.AddSingleton<ICurrencyDisplayService>(new StubCurrencyDisplayService());
        Services.AddSingleton<IBaseItemDataService>(new StubBaseItemDataService());
        Services.AddDbContext<SiftDbContext>(options =>
            options.UseInMemoryDatabase($"SiftTest_{Guid.NewGuid()}"));
    }

    private static CraftableItem MakeTestItem() => new()
    {
        BaseItemId = "test/body/str1",
        BaseName = "Rusted Cuirass",
        ItemClass = "Body Armour",
        Tags = ["str_armour", "body_armour"],
        ItemLevel = 82,
        Rarity = ItemRarity.Rare,
        Prefixes =
        [
            new CraftedMod
            {
                Definition = new ModDefinition
                {
                    ModId = "fire1", Name = "Fire Resistance", Group = "FireResistance",
                    SlotType = ModSlotType.Prefix, RequiredLevel = 1, Tier = 1,
                    Stats = [], SpawnWeights = [],
                },
                RolledValues = [30],
            },
        ],
    };

    private class StubCraftingDataService : ICraftingDataService
    {
        public bool IsInit { get; set; }
        public bool StayUninitialized { get; set; }
        public List<ModDefinition> ModPool { get; set; } = [];

        public Task InitializeAsync(CancellationToken ct = default)
        {
            if (!StayUninitialized)
                IsInit = true;
            return Task.CompletedTask;
        }

        public List<ModDefinition> GetEligibleMods(CraftableItem item, ModSlotType slotType, int? minModLevel = null) =>
            ModPool.Where(m => m.SlotType == slotType && (!minModLevel.HasValue || m.RequiredLevel >= minModLevel.Value)).ToList();

        public List<ModDefinition> GetModPool(string baseItemId, int itemLevel, ModSlotType? slotType = null, int? minModLevel = null) =>
            ModPool.Where(m => (!slotType.HasValue || m.SlotType == slotType.Value) && (!minModLevel.HasValue || m.RequiredLevel >= minModLevel.Value)).ToList();

        public CurrencyDefinition? GetCurrency(string currencyId) => null;
        public List<CurrencyDefinition> GetCurrencyTiers(CurrencyMechanic mechanic) => [];
        public List<OmenDefinition> GetOmens() => [];
        public List<OmenDefinition> GetOmensForCurrency(string currencyName) => [];
        public OmenDefinition? GetOmenByEffect(OmenEffect effect) => null;
        public decimal GetMarketPrice(string itemName) => 1m;
        public List<CraftingBaseItem> GetCraftableBases() => [];
        public CraftingBaseItem? GetBaseItem(string baseItemId) => null;
        public CraftingBaseItem? FindBaseItem(string baseName, string itemClass) => null;
        public CraftingBaseItem? FindBaseItemBySubstring(string text, string itemClass) => null;
        public List<EssenceDefinition> GetEssences() => [];
        public List<AnointmentDefinition> GetAnointments() => [];
        public List<EssenceDefinition> FindEssenceForMod(string modGroup, string? itemClass = null) => [];
        public List<ModDefinition> GetDesecratableModPool(CraftableItem item, ModSlotType slotType) => [];
        public List<ModDefinition> GetLichModsForItem(CraftableItem item) => [];
        public List<ModDefinition> GetEssenceModsForItem(CraftableItem item) => [];
        public int TotalModCount => ModPool.Count;
        public DateTime? LastUpdated => DateTime.UtcNow;
        public bool IsInitialized => IsInit;
        public bool HasMarketPrices => true;
        public Task UpdateMarketPricesAsync(string league, CancellationToken ct = default) => Task.CompletedTask;
    }

    private class StubItemAnalyzer : ICraftingItemAnalyzer
    {
        public CraftableItem? Result { get; set; }
        public CraftableItem? AnalyzeItem(string clipboardText) => Result;
    }

    private class StubRecipePlanner : ICraftingRecipePlanner
    {
        public CraftingRecipe? Result { get; set; }
        public SideAnalysis? SideAnalysisResult { get; set; }
        public StartingPointEvaluation? StartingEvalResult { get; set; }

        public CraftingRecipe PlanRecipe(CraftableItem item, CraftingGoal goal, CancellationToken ct = default) =>
            Result ?? new CraftingRecipe { Summary = "No recipe" };

        public CraftingPlan PlanRecipes(CraftableItem item, CraftingGoal goal, CancellationToken ct = default) =>
            new() { Recipes = [PlanRecipe(item, goal, ct)] };

        public SideAnalysis AnalyzeSides(CraftableItem item, CraftingGoal goal) =>
            SideAnalysisResult ?? new() { RecommendedFirstSide = ModSlotType.Prefix, PrefixTotalCost = 0, SuffixTotalCost = 0, ModCosts = [] };

        public StartingPointEvaluation EvaluateStartingPoint(CraftableItem item, CraftingGoal goal, string? league = null) =>
            StartingEvalResult ?? new()
            {
                Recommended = new StartingScenario { Type = StartingScenarioType.NormalBaseTransmute, Description = "Stub", EstimatedCost = 0 },
                AllScenarios = [new StartingScenario { Type = StartingScenarioType.NormalBaseTransmute, Description = "Stub", EstimatedCost = 0 }],
            };
    }

    private class StubPricingCacheRepository : IPricingCacheRepository
    {
        public Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(string league, PricingCategory category, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CachedPriceEntry>>([]);

        public Task SaveEntriesAsync(string league, PricingCategory category, IReadOnlyList<CachedPriceEntry> entries, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<DateTimeOffset?> GetLastFetchTimeAsync(string league, PricingCategory category, CancellationToken ct = default) =>
            Task.FromResult<DateTimeOffset?>(null);
    }

    private class StubTradeApiClient : ITradeApiClient
    {
        public Task<TradeSearchResponse> SearchAsync(TradeQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TradeSearchResponse("stub", [], 0));

        public Task<IReadOnlyList<TradeListing>> FetchListingsAsync(string queryId, IReadOnlyList<string> resultIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TradeListing>>([]);
    }

    private class StubCraftingPresetService : ICraftingPresetService
    {
        public Task<List<CraftingPreset>> GetAllPresetsAsync() => Task.FromResult(new List<CraftingPreset>());
        public Task SavePresetAsync(CraftingPreset preset) => Task.CompletedTask;
        public Task DeletePresetAsync(string presetId) => Task.CompletedTask;
    }

    private class StubStatDataService : IStatDataService
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ResolvedMod? ResolveModText(string modText) => null;
        public string? GetCurrencyImageUrl(string currencyId) => null;
        public string? ResolveModTemplate(string modTemplateText) => null;
        public IReadOnlyList<(string StatId, string Text)> SearchStats(string searchText, int maxResults = 20) => [];
    }

    private class StubCurrencyDisplayService : ICurrencyDisplayService
    {
        public bool IsDivinePrimary => false;
        public decimal DivinePrice => 0;
        public string PrimaryCurrency => "Chaos Orb";
        public string PrimaryAlt => "c";
        public void Toggle() { }
        public void UpdateDivinePrice(decimal chaosPerDivine) { }
        public void UpdateCurrencyIcons(IDictionary<string, string> icons) { }
        public string DisplayCost(decimal chaosCost) => chaosCost >= 1000 ? $"{chaosCost / 1000:F1}k" : $"{chaosCost:F0}";
        public string? CurrencyIcon(string currencyName) => null;
        public event Action? OnChanged;
    }

    private class StubBaseItemDataService : IBaseItemDataService
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public BaseItemDefenses? GetBaseDefenses(string typeLine) => null;
        public string? ResolveBaseType(string fullName) => null;
    }
}
