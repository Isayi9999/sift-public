using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CraftingEngineTests
{
    [Theory]
    [InlineData(CurrencyMechanic.Chaos, ItemRarity.Rare, true)]
    [InlineData(CurrencyMechanic.Chaos, ItemRarity.Magic, false)]
    [InlineData(CurrencyMechanic.Chaos, ItemRarity.Normal, false)]
    [InlineData(CurrencyMechanic.Exalted, ItemRarity.Rare, true)]
    [InlineData(CurrencyMechanic.Exalted, ItemRarity.Magic, false)]
    [InlineData(CurrencyMechanic.Transmutation, ItemRarity.Normal, true)]
    [InlineData(CurrencyMechanic.Transmutation, ItemRarity.Magic, false)]
    [InlineData(CurrencyMechanic.Regal, ItemRarity.Magic, true)]
    [InlineData(CurrencyMechanic.Regal, ItemRarity.Rare, false)]
    public void CanApply_RespectsRarityRules(CurrencyMechanic mechanic, ItemRarity rarity, bool expected)
    {
        var engine = new CraftingEngine(new StubCraftingDataService());
        var currency = new CurrencyDefinition { Id = "test", Name = "Test", Mechanic = mechanic };
        var item = MakeItem(rarity);

        Assert.Equal(expected, engine.CanApply(currency, item));
    }

    [Fact]
    public void CanApply_Exalted_RequiresOpenSlot()
    {
        var engine = new CraftingEngine(new StubCraftingDataService());
        var currency = new CurrencyDefinition { Id = "ex", Name = "Exalted Orb", Mechanic = CurrencyMechanic.Exalted };

        var fullItem = MakeItem(ItemRarity.Rare);
        fullItem.Prefixes = MakeMods(3, ModSlotType.Prefix);
        fullItem.Suffixes = MakeMods(3, ModSlotType.Suffix);
        Assert.False(engine.CanApply(currency, fullItem));

        var openItem = MakeItem(ItemRarity.Rare);
        openItem.Prefixes = MakeMods(2, ModSlotType.Prefix);
        openItem.Suffixes = MakeMods(3, ModSlotType.Suffix);
        Assert.True(engine.CanApply(currency, openItem));
    }

    [Fact]
    public void ProbabilityOfHitting_CalculatesCorrectly()
    {
        var pool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 1000),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var stub = new StubCraftingDataService { PrefixPool = pool };
        var engine = new CraftingEngine(stub);

        var item = MakeItem(ItemRarity.Rare);
        var goal = new GoalMod { ModGroup = "IncreasedLife" };

        var probability = engine.ProbabilityOfHitting(item, goal, ModSlotType.Prefix);

        Assert.Equal(0.5, probability, precision: 3);
    }

    [Fact]
    public void ProbabilityOfHitting_WithMinTier_OnlyMatchesTierAndBetter()
    {

        var pool = new List<ModDefinition>
        {
            MakeModDef("phys_t1", "PhysDmg", ModSlotType.Prefix, 25, tier: 1),
            MakeModDef("phys_t2", "PhysDmg", ModSlotType.Prefix, 50, tier: 2),
            MakeModDef("phys_t3", "PhysDmg", ModSlotType.Prefix, 100, tier: 3),
            MakeModDef("filler", "Filler", ModSlotType.Prefix, 1000),
        };
        var stub = new StubCraftingDataService { PrefixPool = pool };
        var engine = new CraftingEngine(stub);
        var item = MakeItem(ItemRarity.Rare);

        var goalT2 = new GoalMod { ModGroup = "PhysDmg", MinTier = 2 };
        var probT2 = engine.ProbabilityOfHitting(item, goalT2, ModSlotType.Prefix);

        Assert.Equal(75.0 / 1175.0, probT2, precision: 4);

        var goalAny = new GoalMod { ModGroup = "PhysDmg" };
        var probAny = engine.ProbabilityOfHitting(item, goalAny, ModSlotType.Prefix);

        Assert.Equal(175.0 / 1175.0, probAny, precision: 4);

        Assert.True(probT2 < probAny);
    }

    [Fact]
    public void ProbabilityOfHitting_WithMinStatValue_AccountsForRollRange()
    {
        var pool = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 110),
            MakeModDef("filler", "Filler", ModSlotType.Prefix, 110),
        };
        var stub = new StubCraftingDataService { PrefixPool = pool };
        var engine = new CraftingEngine(stub);
        var item = MakeItem(ItemRarity.Rare);

        var goal = new GoalMod { ModGroup = "IncreasedLife", MinStatValue = 18 };
        var probability = engine.ProbabilityOfHitting(item, goal, ModSlotType.Prefix);

        Assert.Equal(30.0 / 220.0, probability, precision: 4);
    }

    [Fact]
    public void ProbabilityOfHitting_NoMatchingMod_ReturnsZero()
    {
        var pool = new List<ModDefinition>
        {
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var stub = new StubCraftingDataService { PrefixPool = pool };
        var engine = new CraftingEngine(stub);

        var item = MakeItem(ItemRarity.Rare);
        var goal = new GoalMod { ModGroup = "IncreasedLife" };

        Assert.Equal(0.0, engine.ProbabilityOfHitting(item, goal, ModSlotType.Prefix));
    }

    [Fact]
    public void ProbabilityOfExalt_CrossSlot_CombinesBothPools()
    {
        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 400),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var stub = new StubCraftingDataService { PrefixPool = prefixPool, SuffixPool = suffixPool };
        var engine = new CraftingEngine(stub);

        var item = MakeItem(ItemRarity.Rare);
        var goal = new GoalMod { ModGroup = "IncreasedLife" };

        var crossSlotProb = engine.ProbabilityOfExalt(item, goal);
        var singleSlotProb = engine.ProbabilityOfHitting(item, goal, ModSlotType.Prefix);

        Assert.Equal(0.1, crossSlotProb, precision: 3);

        Assert.Equal(0.2, singleSlotProb, precision: 3);

        Assert.True(crossSlotProb < singleSlotProb);
    }

    [Fact]
    public void ProbabilityOfExalt_NoMatchingMod_ReturnsZero()
    {
        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var stub = new StubCraftingDataService { PrefixPool = prefixPool, SuffixPool = suffixPool };
        var engine = new CraftingEngine(stub);

        var item = MakeItem(ItemRarity.Rare);
        var goal = new GoalMod { ModGroup = "IncreasedLife" };

        Assert.Equal(0.0, engine.ProbabilityOfExalt(item, goal));
    }

    [Fact]
    public void ProbabilityOfAnnulling_CorrectFraction()
    {
        var engine = new CraftingEngine(new StubCraftingDataService());
        var item = MakeItem(ItemRarity.Rare);
        var target = MakeMod("life5", "IncreasedLife", ModSlotType.Prefix);
        item.Prefixes = [target];
        item.Suffixes = MakeMods(2, ModSlotType.Suffix);

        var prob = engine.ProbabilityOfAnnulling(item, target);
        Assert.Equal(1.0 / 3.0, prob, precision: 3);
    }

    [Fact]
    public void ProbabilityWithOmen_ForceAnnulPrefix_RestrictsToPrefix()
    {
        var engine = new CraftingEngine(new StubCraftingDataService());
        var item = MakeItem(ItemRarity.Rare);
        item.Prefixes = MakeMods(2, ModSlotType.Prefix);
        item.Suffixes = MakeMods(3, ModSlotType.Suffix);

        var omen = new OmenDefinition
        {
            Id = "test", Name = "Test Omen", Effect = "test",
            AffectedCurrency = "Orb of Annulment",
            EffectType = OmenEffect.ForceAnnulPrefix
        };
        var goal = new GoalMod { ModGroup = "test" };
        var currency = new CurrencyDefinition { Id = "annul", Name = "Annul", Mechanic = CurrencyMechanic.Annulment };

        var prob = engine.ProbabilityWithOmen(item, goal, currency, omen);
        Assert.Equal(0.5, prob, precision: 3);
    }

    [Fact]
    public void CanApply_Fracture_RequiresRareWith4PlusMods()
    {
        var engine = new CraftingEngine(new StubCraftingDataService());
        var currency = new CurrencyDefinition { Id = "frac", Name = "Fracturing Orb", Mechanic = CurrencyMechanic.Fracture };

        var item4 = MakeItem(ItemRarity.Rare);
        item4.Prefixes = MakeMods(2, ModSlotType.Prefix);
        item4.Suffixes = MakeMods(2, ModSlotType.Suffix);
        Assert.True(engine.CanApply(currency, item4));

        var item3 = MakeItem(ItemRarity.Rare);
        item3.Prefixes = MakeMods(2, ModSlotType.Prefix);
        item3.Suffixes = MakeMods(1, ModSlotType.Suffix);
        Assert.False(engine.CanApply(currency, item3));

        var magic = MakeItem(ItemRarity.Magic);
        Assert.False(engine.CanApply(currency, magic));
    }

    [Fact]
    public void CanApply_GreaterAugmentation_RequiresMagicWithOpenSlot()
    {
        var engine = new CraftingEngine(new StubCraftingDataService());
        var currency = new CurrencyDefinition { Id = "gaug", Name = "Greater Orb of Augmentation", Mechanic = CurrencyMechanic.Augmentation, Tier = "greater", MinModLevel = 55 };

        var magic = MakeItem(ItemRarity.Magic);
        Assert.True(engine.CanApply(currency, magic));

        var full = MakeItem(ItemRarity.Magic);
        full.Prefixes = MakeMods(1, ModSlotType.Prefix);
        full.Suffixes = MakeMods(1, ModSlotType.Suffix);
        Assert.False(engine.CanApply(currency, full));

        var rare = MakeItem(ItemRarity.Rare);
        Assert.False(engine.CanApply(currency, rare));
    }

    [Fact]
    public void CraftableItem_DeepCopy_IsIndependent()
    {
        var item = MakeItem(ItemRarity.Rare);
        item.Prefixes = MakeMods(2, ModSlotType.Prefix);
        item.Suffixes = MakeMods(1, ModSlotType.Suffix);

        var copy = item.DeepCopy();
        copy.Prefixes.Clear();
        copy.Rarity = ItemRarity.Normal;

        Assert.Equal(2, item.Prefixes.Count);
        Assert.Equal(ItemRarity.Rare, item.Rarity);
    }

    [Fact]
    public void CraftableItem_DeepCopy_CopiesFracturedModsAndDesecrate()
    {
        var item = MakeItem(ItemRarity.Rare);
        item.FracturedMods = ["IncreasedLife", "FireResistance"];
        item.HasCraftedModifier = true;
        item.HasDesecrateMod = true;
        var craftedPrefix = MakeMod("life5", "IncreasedLife", ModSlotType.Prefix);
        craftedPrefix.IsCrafted = true;
        item.Prefixes = [craftedPrefix];

        var copy = item.DeepCopy();
        copy.FracturedMods.Add("ColdResistance");
        copy.HasCraftedModifier = false;
        copy.HasDesecrateMod = false;
        copy.Prefixes[0].IsCrafted = false;

        Assert.Equal(2, item.FracturedMods.Count);
        Assert.True(item.HasCraftedModifier);
        Assert.True(item.HasDesecrateMod);
        Assert.True(item.Prefixes[0].IsCrafted);
        Assert.Equal(3, copy.FracturedMods.Count);
        Assert.False(copy.HasCraftedModifier);
        Assert.False(copy.HasDesecrateMod);
        Assert.False(copy.Prefixes[0].IsCrafted);
    }

    [Fact]
    public void CraftableItem_OpenSlots_Correct()
    {
        var item = MakeItem(ItemRarity.Rare);
        item.Prefixes = MakeMods(2, ModSlotType.Prefix);
        item.Suffixes = MakeMods(3, ModSlotType.Suffix);

        Assert.Equal(1, item.OpenPrefixes);
        Assert.Equal(0, item.OpenSuffixes);
        Assert.True(item.HasOpenPrefix);
        Assert.False(item.HasOpenSuffix);
        Assert.Equal(5, item.TotalMods);
    }

    [Fact]
    public void CraftableItem_OccupiedGroups_CollectsAllGroups()
    {
        var item = MakeItem(ItemRarity.Rare);
        item.Prefixes = [MakeMod("life5", "IncreasedLife", ModSlotType.Prefix)];
        item.Suffixes = [MakeMod("str1", "Strength", ModSlotType.Suffix)];

        var groups = item.OccupiedGroups;
        Assert.Contains("IncreasedLife", groups);
        Assert.Contains("Strength", groups);
        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void ProbabilityOfHitting_WithMinModLevel_ReducesPool()
    {

        var pool = new List<ModDefinition>
        {
            MakeModDef("life35", "IncreasedLife", ModSlotType.Prefix, 500, requiredLevel: 35),
            MakeModDef("fire35", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 40),
            MakeModDef("cold10", "ColdResistance", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var stub = new StubCraftingDataService { PrefixPool = pool };
        var engine = new CraftingEngine(stub);
        var item = MakeItem(ItemRarity.Rare);
        var goal = new GoalMod { ModGroup = "IncreasedLife" };

        var probAll = engine.ProbabilityOfHitting(item, goal, ModSlotType.Prefix);
        var probFiltered = engine.ProbabilityOfHitting(item, goal, ModSlotType.Prefix, minModLevel: 35);

        Assert.Equal(500.0 / 1500.0, probAll, precision: 4);
        Assert.Equal(500.0 / 1000.0, probFiltered, precision: 4);
        Assert.True(probFiltered > probAll);
    }

    [Fact]
    public void ProbabilityOfExalt_WithMinModLevel_ReducesBothPools()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life40", "IncreasedLife", ModSlotType.Prefix, 500, requiredLevel: 40),
            MakeModDef("fire10", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str50", "Strength", ModSlotType.Suffix, 500, requiredLevel: 50),
            MakeModDef("dex20", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 20),
        };
        var stub = new StubCraftingDataService { PrefixPool = prefixPool, SuffixPool = suffixPool };
        var engine = new CraftingEngine(stub);
        var item = MakeItem(ItemRarity.Rare);
        var goal = new GoalMod { ModGroup = "IncreasedLife" };

        var probAll = engine.ProbabilityOfExalt(item, goal);
        var probFiltered = engine.ProbabilityOfExalt(item, goal, minModLevel: 35);

        Assert.Equal(500.0 / 2000.0, probAll, precision: 4);
        Assert.Equal(500.0 / 1000.0, probFiltered, precision: 4);
    }

    [Fact]
    public void ProbabilityOfChaosHit_WithMinModLevel_ReducesPool()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life40", "IncreasedLife", ModSlotType.Prefix, 500, requiredLevel: 40),
            MakeModDef("fire10", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str50", "Strength", ModSlotType.Suffix, 500, requiredLevel: 50),
            MakeModDef("dex20", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 20),
        };
        var stub = new StubCraftingDataService { PrefixPool = prefixPool, SuffixPool = suffixPool };
        var engine = new CraftingEngine(stub);
        var item = MakeItem(ItemRarity.Rare);
        var goal = new GoalMod { ModGroup = "IncreasedLife" };

        var probNormal = engine.ProbabilityOfChaosHit(item, goal);
        var probGreater = engine.ProbabilityOfChaosHit(item, goal, minModLevel: 35);

        Assert.Equal(500.0 / 2000.0, probNormal, precision: 4);
        Assert.Equal(500.0 / 1000.0, probGreater, precision: 4);
        Assert.True(probGreater > probNormal);
    }

    private static CraftableItem MakeItem(ItemRarity rarity) => new()
    {
        BaseItemId = "test/body/str1",
        BaseName = "Rusted Cuirass",
        ItemClass = "Body Armour",
        Tags = ["str_armour", "body_armour", "armour", "default"],
        ItemLevel = 82,
        Rarity = rarity,
    };

    private static ModDefinition MakeModDef(string modId, string group, ModSlotType slot, int weight, int tier = 1, int requiredLevel = 1) => new()
    {
        ModId = modId,
        Name = modId,
        SlotType = slot,
        Group = group,
        RequiredLevel = requiredLevel,
        Tier = tier,
        Stats = [new StatRange("test_stat", 10, 20)],
        Weight = weight,
        SpawnWeights = [],
    };

    private static CraftedMod MakeMod(string modId, string group, ModSlotType slot) => new()
    {
        Definition = new ModDefinition
        {
            ModId = modId, Name = modId, SlotType = slot, Group = group,
            RequiredLevel = 1, Stats = [], SpawnWeights = [],
        },
        RolledValues = [],
    };

    private static List<CraftedMod> MakeMods(int count, ModSlotType slot) =>
        Enumerable.Range(1, count)
            .Select(i => MakeMod($"mod{i}", $"Group{i}", slot))
            .ToList();

    private class StubCraftingDataService : ICraftingDataService
    {
        public List<ModDefinition> PrefixPool { get; set; } = [];
        public List<ModDefinition> SuffixPool { get; set; } = [];
        public Dictionary<string, CurrencyDefinition> Currencies { get; set; } = [];

        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
        public List<ModDefinition> GetEligibleMods(CraftableItem item, ModSlotType slotType, int? minModLevel = null)
        {
            var pool = slotType == ModSlotType.Prefix ? PrefixPool : SuffixPool;
            return minModLevel.HasValue ? pool.Where(m => m.RequiredLevel >= minModLevel.Value).ToList() : pool;
        }
        public List<ModDefinition> GetModPool(string baseItemId, int itemLevel, ModSlotType? slotType = null, int? minModLevel = null) =>
            [..PrefixPool, ..SuffixPool];
        public CurrencyDefinition? GetCurrency(string currencyId)
        {
            if (Currencies.TryGetValue(currencyId, out var c)) return c;
            return currencyId switch
            {
                "exalted_orb" => new() { Id = "exalted_orb", Name = "Exalted Orb", Mechanic = CurrencyMechanic.Exalted },
                "chaos_orb" => new() { Id = "chaos_orb", Name = "Chaos Orb", Mechanic = CurrencyMechanic.Chaos },
                "orb_of_annulment" => new() { Id = "orb_of_annulment", Name = "Orb of Annulment", Mechanic = CurrencyMechanic.Annulment },
                "fracturing_orb" => new() { Id = "fracturing_orb", Name = "Fracturing Orb", Mechanic = CurrencyMechanic.Fracture },
                _ => null,
            };
        }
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
        public int TotalModCount => PrefixPool.Count + SuffixPool.Count;
        public DateTime? LastUpdated => DateTime.UtcNow;
        public bool IsInitialized => true;
        public bool HasMarketPrices => true;
        public Task UpdateMarketPricesAsync(string league, CancellationToken ct = default) => Task.CompletedTask;
    }
}
