using Microsoft.Extensions.Logging.Abstractions;
using Sift.API.CraftingData;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Xunit;

namespace Sift.API.Tests;

public class CraftingDataServiceTests
{
    [Fact]
    public async Task GetEligibleMods_ReturnsRealSpawnWeights()
    {

        var baseItem = new CraftingBaseItem
        {
            Id = "bow/recurve",
            Name = "Recurve Bow",
            ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"],
        };

        var physMod = new ModDefinition
        {
            ModId = "phys_damage_t2",
            Name = "Merciless",
            SlotType = ModSlotType.Prefix,
            Group = "IncreasedPhysicalDamage",
            RequiredLevel = 75,
            Tier = 2,
            Stats = [new StatRange("phys_dmg_pct", 155, 169)],
            Weight = 100,
            WeightIsEstimated = true,
            SpawnWeights = [new SpawnWeight("bow", 50), new SpawnWeight("default", 0)],
        };

        var accMod = new ModDefinition
        {
            ModId = "accuracy_t1",
            Name = "Sniper's",
            SlotType = ModSlotType.Prefix,
            Group = "IncreasedAccuracy",
            RequiredLevel = 60,
            Tier = 1,
            Stats = [new StatRange("accuracy", 300, 400)],
            Weight = 100,
            WeightIsEstimated = true,
            SpawnWeights = [new SpawnWeight("bow", 1000), new SpawnWeight("default", 0)],
        };

        var spellMod = new ModDefinition
        {
            ModId = "spell_damage_t1",
            Name = "Wizard's",
            SlotType = ModSlotType.Prefix,
            Group = "SpellDamage",
            RequiredLevel = 60,
            Tier = 1,
            Stats = [new StatRange("spell_dmg", 50, 60)],
            Weight = 100,
            WeightIsEstimated = true,
            SpawnWeights = [new SpawnWeight("bow", 0), new SpawnWeight("default", 1000)],
        };

        var repo = new StubRepo
        {
            Mods = [physMod, accMod, spellMod],
            BaseItems = [baseItem],
            LastSync = DateTimeOffset.UtcNow,
        };

        var service = new CraftingDataService(
            new StubHttpClientFactory(),
            repo,
            new StubPricingService());
        await service.InitializeAsync();

        var item = new CraftableItem
        {
            BaseItemId = "bow/recurve",
            BaseName = "Recurve Bow",
            ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"],
            ItemLevel = 80,
            Rarity = ItemRarity.Rare,
        };

        var eligible = service.GetEligibleMods(item, ModSlotType.Prefix);

        Assert.Equal(2, eligible.Count);

        var phys = eligible.First(m => m.Group == "IncreasedPhysicalDamage");
        var acc = eligible.First(m => m.Group == "IncreasedAccuracy");

        Assert.Equal(50, phys.Weight);
        Assert.Equal(1000, acc.Weight);
        Assert.False(phys.WeightIsEstimated);
        Assert.False(acc.WeightIsEstimated);
    }

    [Fact]
    public async Task GetModPool_ReturnsRealSpawnWeights()
    {
        var baseItem = new CraftingBaseItem
        {
            Id = "bow/recurve",
            Name = "Recurve Bow",
            ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"],
        };

        var prefixMod = new ModDefinition
        {
            ModId = "phys_t3",
            Name = "Cruel",
            SlotType = ModSlotType.Prefix,
            Group = "PhysDmg",
            RequiredLevel = 50,
            Tier = 3,
            Stats = [new StatRange("phys", 100, 120)],
            Weight = 100,
            WeightIsEstimated = true,
            SpawnWeights = [new SpawnWeight("bow", 200), new SpawnWeight("default", 0)],
        };

        var suffixMod = new ModDefinition
        {
            ModId = "attack_speed_t1",
            Name = "of the Leopard",
            SlotType = ModSlotType.Suffix,
            Group = "AttackSpeed",
            RequiredLevel = 72,
            Tier = 1,
            Stats = [new StatRange("attack_speed", 13, 15)],
            Weight = 100,
            WeightIsEstimated = true,
            SpawnWeights = [new SpawnWeight("bow", 800), new SpawnWeight("default", 0)],
        };

        var repo = new StubRepo
        {
            Mods = [prefixMod, suffixMod],
            BaseItems = [baseItem],
            LastSync = DateTimeOffset.UtcNow,
        };

        var service = new CraftingDataService(
            new StubHttpClientFactory(),
            repo,
            new StubPricingService());
        await service.InitializeAsync();

        var pool = service.GetModPool("bow/recurve", 80);

        Assert.Equal(2, pool.Count);
        Assert.Equal(200, pool.First(m => m.Group == "PhysDmg").Weight);
        Assert.Equal(800, pool.First(m => m.Group == "AttackSpeed").Weight);
        Assert.All(pool, m => Assert.False(m.WeightIsEstimated));
    }

    [Fact]
    public async Task GetEligibleMods_DefaultTag_UsedWhenNoSpecificTagMatches()
    {
        var baseItem = new CraftingBaseItem
        {
            Id = "armour/plate",
            Name = "Full Plate",
            ItemClass = "Body Armours",
            Tags = ["str_armour", "body_armour", "default"],
        };

        var mod = new ModDefinition
        {
            ModId = "life_t1",
            Name = "Pulsing",
            SlotType = ModSlotType.Prefix,
            Group = "IncreasedLife",
            RequiredLevel = 60,
            Tier = 1,
            Stats = [new StatRange("life", 80, 100)],
            Weight = 100,
            WeightIsEstimated = true,
            SpawnWeights = [new SpawnWeight("default", 750)],
        };

        var repo = new StubRepo
        {
            Mods = [mod],
            BaseItems = [baseItem],
            LastSync = DateTimeOffset.UtcNow,
        };

        var service = new CraftingDataService(
            new StubHttpClientFactory(),
            repo,
            new StubPricingService());
        await service.InitializeAsync();

        var item = new CraftableItem
        {
            BaseItemId = "armour/plate",
            BaseName = "Full Plate",
            ItemClass = "Body Armours",
            Tags = ["str_armour", "body_armour", "default"],
            ItemLevel = 80,
            Rarity = ItemRarity.Rare,
        };

        var eligible = service.GetEligibleMods(item, ModSlotType.Prefix);

        Assert.Single(eligible);
        Assert.Equal(750, eligible[0].Weight);
        Assert.False(eligible[0].WeightIsEstimated);
    }

    [Fact]
    public async Task GetMarketPrice_ReturnsFallbackPrices_WhenNoLiveData()
    {
        var repo = new StubRepo
        {
            Mods = [DummyMod],
            BaseItems = [DummyBase],
            LastSync = DateTimeOffset.UtcNow,
        };

        var service = new CraftingDataService(
            new StubHttpClientFactory(),
            repo,
            new StubPricingService());
        await service.InitializeAsync();

        Assert.Equal(10m, service.GetMarketPrice("Exalted Orb"));
        Assert.Equal(1m, service.GetMarketPrice("Chaos Orb"));
        Assert.Equal(60m, service.GetMarketPrice("Fracturing Orb"));
        Assert.Equal(4m, service.GetMarketPrice("Orb of Annulment"));
        Assert.Equal(20m, service.GetMarketPrice("Omen of Sinistral Exaltation"));
        Assert.Equal(50m, service.GetMarketPrice("Concentrated Liquid Isolation"));

        Assert.Equal(10m, service.GetMarketPrice("exalted orb"));

        Assert.Equal(1m, service.GetMarketPrice("Some Unknown Currency"));
    }

    [Fact]
    public async Task GetMarketPrice_UsesLiveData_WhenAvailable()
    {
        var repo = new StubRepo
        {
            Mods = [DummyMod],
            BaseItems = [DummyBase],
            LastSync = DateTimeOffset.UtcNow,
        };

        var pricingService = new StubPricingService
        {
            Prices =
            {
                ["Exalted Orb"] = 15.5,
                ["Fracturing Orb"] = 85.0,
            }
        };

        var service = new CraftingDataService(
            new StubHttpClientFactory(),
            repo,
            pricingService);
        await service.InitializeAsync();

        await service.UpdateMarketPricesAsync("TestLeague");

        Assert.Equal(15.5m, service.GetMarketPrice("Exalted Orb"));
        Assert.Equal(85m, service.GetMarketPrice("Fracturing Orb"));

        Assert.Equal(4m, service.GetMarketPrice("Orb of Annulment"));
    }

    [Fact]
    public async Task UpdateMarketPricesAsync_LoadsLiquidEmotionPrices()
    {
        var repo = new StubRepo
        {
            Mods = [DummyMod],
            BaseItems = [DummyBase],
            LastSync = DateTimeOffset.UtcNow,
        };
        var pricingService = new StubPricingService
        {
            Prices =
            {
                ["Diluted Liquid Ire"] = 0.25,
                ["Concentrated Liquid Isolation"] = 90,
            }
        };
        var service = new CraftingDataService(new StubHttpClientFactory(), repo, pricingService);
        await service.InitializeAsync();

        await service.UpdateMarketPricesAsync("TestLeague");

        Assert.Equal(0.25m, service.GetMarketPrice("Diluted Liquid Ire"));
        Assert.Equal(90m, service.GetMarketPrice("Concentrated Liquid Isolation"));
        Assert.Contains("Diluted Liquid Ire", pricingService.RequestedNames);
        Assert.Contains("Concentrated Liquid Isolation", pricingService.RequestedNames);
    }

    [Fact]
    public async Task GetEligibleMods_BinaryWeights_EstimatesFromTier()
    {

        var baseItem = new CraftingBaseItem
        {
            Id = "bow/recurve",
            Name = "Recurve Bow",
            ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"],
        };

        var t1Mod = new ModDefinition
        {
            ModId = "phys_t1", Name = "Tyrannical", SlotType = ModSlotType.Prefix,
            Group = "PhysDmg", RequiredLevel = 83, Tier = 1,
            Stats = [new StatRange("phys", 170, 179)],
            SpawnWeights = [new SpawnWeight("bow", 1), new SpawnWeight("default", 0)],
        };

        var t2Mod = new ModDefinition
        {
            ModId = "phys_t2", Name = "Merciless", SlotType = ModSlotType.Prefix,
            Group = "PhysDmg2", RequiredLevel = 75, Tier = 2,
            Stats = [new StatRange("phys", 155, 169)],
            SpawnWeights = [new SpawnWeight("bow", 1), new SpawnWeight("default", 0)],
        };

        var t5Mod = new ModDefinition
        {
            ModId = "life_t5", Name = "Stout", SlotType = ModSlotType.Prefix,
            Group = "Life", RequiredLevel = 20, Tier = 5,
            Stats = [new StatRange("life", 30, 39)],
            SpawnWeights = [new SpawnWeight("bow", 1), new SpawnWeight("default", 0)],
        };

        var excludedMod = new ModDefinition
        {
            ModId = "spell_t1", Name = "Wizard's", SlotType = ModSlotType.Prefix,
            Group = "SpellDmg", RequiredLevel = 60, Tier = 1,
            Stats = [new StatRange("spell", 50, 60)],
            SpawnWeights = [new SpawnWeight("bow", 0), new SpawnWeight("default", 1)],
        };

        var repo = new StubRepo
        {
            Mods = [t1Mod, t2Mod, t5Mod, excludedMod],
            BaseItems = [baseItem],
            LastSync = DateTimeOffset.UtcNow,
        };

        var service = new CraftingDataService(
            new StubHttpClientFactory(), repo, new StubPricingService());
        await service.InitializeAsync();

        var item = new CraftableItem
        {
            BaseItemId = "bow/recurve", BaseName = "Recurve Bow", ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"], ItemLevel = 85, Rarity = ItemRarity.Rare,
        };

        var eligible = service.GetEligibleMods(item, ModSlotType.Prefix);

        Assert.Equal(3, eligible.Count);

        Assert.Equal(25, eligible.First(m => m.Tier == 1).Weight);
        Assert.Equal(50, eligible.First(m => m.Tier == 2).Weight);
        Assert.Equal(400, eligible.First(m => m.Tier == 5).Weight);

        Assert.All(eligible, m => Assert.True(m.WeightIsEstimated));
    }

    [Fact]
    public async Task GetEligibleMods_CoEWeights_UsesRealWeights()
    {

        var baseItem = new CraftingBaseItem
        {
            Id = "bow/recurve",
            Name = "Recurve Bow",
            ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"],
        };

        var t1Mod = new ModDefinition
        {
            ModId = "phys_t1", Name = "Tyrannical", SlotType = ModSlotType.Prefix,
            Group = "LocalPhysicalDamagePercent", RequiredLevel = 83, Tier = 1,
            Stats = [new StatRange("phys", 170, 179)],
            SpawnWeights = [new SpawnWeight("bow", 1), new SpawnWeight("default", 0)],
        };

        var t2Mod = new ModDefinition
        {
            ModId = "phys_t2", Name = "Merciless", SlotType = ModSlotType.Prefix,
            Group = "LocalPhysicalDamagePercent2", RequiredLevel = 75, Tier = 2,
            Stats = [new StatRange("phys", 155, 169)],
            SpawnWeights = [new SpawnWeight("bow", 1), new SpawnWeight("default", 0)],
        };

        var repo = new StubRepo
        {
            Mods = [t1Mod, t2Mod],
            BaseItems = [baseItem],
            LastSync = DateTimeOffset.UtcNow,
        };

        var coeProvider = new CraftOfExileWeightProvider(
            NullLogger<CraftOfExileWeightProvider>.Instance);
        coeProvider.InitializeFromJson("""
            {
              "modifiers": {
                "seq": [
                  { "id_modifier": 1, "modgroups": "[\"LocalPhysicalDamagePercent\"]", "affix": "prefix" },
                  { "id_modifier": 2, "modgroups": "[\"LocalPhysicalDamagePercent2\"]", "affix": "prefix" }
                ]
              },
              "tiers": {
                "1": { "20": [{ "ilvl": 83, "weighting": 25 }] },
                "2": { "20": [{ "ilvl": 75, "weighting": 50 }] }
              },
              "bases": { "seq": [{ "id_base": 20, "name_base": "Bow" }] }
            }
            """);

        var service = new CraftingDataService(
            new StubHttpClientFactory(), repo, new StubPricingService(), coeProvider);
        await service.InitializeAsync();

        var item = new CraftableItem
        {
            BaseItemId = "bow/recurve", BaseName = "Recurve Bow", ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"], ItemLevel = 85, Rarity = ItemRarity.Rare,
        };

        var eligible = service.GetEligibleMods(item, ModSlotType.Prefix);

        Assert.Equal(2, eligible.Count);
        Assert.Equal(25, eligible.First(m => m.Tier == 1).Weight);
        Assert.Equal(50, eligible.First(m => m.Tier == 2).Weight);
        Assert.All(eligible, m => Assert.False(m.WeightIsEstimated));
    }

    [Fact]
    public async Task GetEligibleMods_CoEWeightsMissing_FallsBackToTierEstimation()
    {

        var baseItem = new CraftingBaseItem
        {
            Id = "bow/recurve",
            Name = "Recurve Bow",
            ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"],
        };

        var t3Mod = new ModDefinition
        {
            ModId = "unknown_t3", Name = "Unknown", SlotType = ModSlotType.Prefix,
            Group = "SomeObscureModGroup", RequiredLevel = 50, Tier = 3,
            Stats = [new StatRange("x", 10, 20)],
            SpawnWeights = [new SpawnWeight("bow", 1), new SpawnWeight("default", 0)],
        };

        var repo = new StubRepo
        {
            Mods = [t3Mod],
            BaseItems = [baseItem],
            LastSync = DateTimeOffset.UtcNow,
        };

        var coeProvider = new CraftOfExileWeightProvider(
            NullLogger<CraftOfExileWeightProvider>.Instance);
        coeProvider.InitializeFromJson("""
            {
              "modifiers": { "seq": [] },
              "tiers": {},
              "bases": { "seq": [{ "id_base": 20, "name_base": "Bow" }] }
            }
            """);

        var service = new CraftingDataService(
            new StubHttpClientFactory(), repo, new StubPricingService(), coeProvider);
        await service.InitializeAsync();

        var item = new CraftableItem
        {
            BaseItemId = "bow/recurve", BaseName = "Recurve Bow", ItemClass = "Bow",
            Tags = ["bow", "weapon", "ranged", "default"], ItemLevel = 80, Rarity = ItemRarity.Rare,
        };

        var eligible = service.GetEligibleMods(item, ModSlotType.Prefix);

        Assert.Single(eligible);
        Assert.Equal(100, eligible[0].Weight);
        Assert.True(eligible[0].WeightIsEstimated);
    }

    private async Task<CraftingDataService> CreateMinimalServiceAsync()
    {
        var repo = new StubRepo
        {
            Mods = [DummyMod],
            BaseItems = [DummyBase],
            LastSync = DateTimeOffset.UtcNow,
        };
        var service = new CraftingDataService(
            new StubHttpClientFactory(), repo, new StubPricingService());
        await service.InitializeAsync();
        return service;
    }

    [Fact]
    public async Task GetOmens_ReturnsAllOmens()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmens();
        Assert.Equal(18, omens.Count);
    }

    [Fact]
    public async Task GetAnointments_Returns050CatalogWithLiquidRequirements()
    {
        var service = await CreateMinimalServiceAsync();

        var anointments = service.GetAnointments();
        var infusedFlesh = anointments.Single(a => a.Name == "Infused Flesh");
        var unnaturalResilience = anointments.Single(a => a.Name == "Unnatural Resilience");

        Assert.Equal(821, anointments.Count);
        Assert.Contains(infusedFlesh.Stats, s => s.Contains("Recouped as Life", StringComparison.Ordinal));
        Assert.Equal(["Greed", "Envy", "Envy"], infusedFlesh.Emotions.Select(e => e.Name).ToArray());
        Assert.Equal(["Diluted Liquid Greed", "Liquid Envy", "Liquid Envy"], infusedFlesh.Emotions.Select(e => e.ItemName).ToArray());
        Assert.Equal(["Isolation", "Isolation", "Isolation"], unnaturalResilience.Emotions.Select(e => e.Name).ToArray());
    }

    [Theory]
    [InlineData("omen_sinistral_exalt", OmenEffect.ForcePrefix, ModSlotType.Prefix)]
    [InlineData("omen_dextral_exalt", OmenEffect.ForceSuffix, ModSlotType.Suffix)]
    [InlineData("omen_greater_exalt", OmenEffect.DoubleAction, null)]
    [InlineData("omen_catalysing_exalt", OmenEffect.CatalysingExalt, null)]
    [InlineData("omen_sinistral_erasure", OmenEffect.ChaosPrefixErase, ModSlotType.Prefix)]
    [InlineData("omen_dextral_erasure", OmenEffect.ChaosSuffixErase, ModSlotType.Suffix)]
    [InlineData("omen_whittling", OmenEffect.ChaosWhittling, null)]
    [InlineData("omen_sinistral_annul", OmenEffect.ForceAnnulPrefix, ModSlotType.Prefix)]
    [InlineData("omen_dextral_annul", OmenEffect.ForceAnnulSuffix, ModSlotType.Suffix)]
    [InlineData("omen_dextral_crystallisation", OmenEffect.ForceSuffix, ModSlotType.Suffix)]
    [InlineData("omen_sinistral_crystallisation", OmenEffect.ForcePrefix, ModSlotType.Prefix)]
    [InlineData("omen_of_light", OmenEffect.OmenOfLight, null)]
    public async Task GetOmens_EachOmenHasCorrectEffectAndTargetSide(string id, OmenEffect expectedEffect, ModSlotType? expectedSide)
    {
        var service = await CreateMinimalServiceAsync();
        var omen = service.GetOmens().Single(o => o.Id == id);
        Assert.Equal(expectedEffect, omen.EffectType);
        Assert.Equal(expectedSide, omen.TargetSide);
    }

    [Fact]
    public async Task GetOmensForCurrency_ExaltedOrb_Returns4()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmensForCurrency("Exalted Orb");
        Assert.Equal(4, omens.Count);
        Assert.All(omens, o => Assert.Equal("Exalted Orb", o.AffectedCurrency));
    }

    [Fact]
    public async Task GetOmensForCurrency_ChaosOrb_Returns3()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmensForCurrency("Chaos Orb");
        Assert.Equal(3, omens.Count);
        Assert.All(omens, o => Assert.Equal("Chaos Orb", o.AffectedCurrency));
    }

    [Fact]
    public async Task GetOmensForCurrency_Annulment_Returns3()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmensForCurrency("Orb of Annulment");
        Assert.Equal(3, omens.Count);
    }

    [Fact]
    public async Task GetOmensForCurrency_RegalOrb_ReturnsEmpty()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmensForCurrency("Regal Orb");
        Assert.Empty(omens);
    }

    [Fact]
    public async Task GetOmensForCurrency_Essence_Returns2()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmensForCurrency("Essence");
        Assert.Equal(2, omens.Count);
    }

    [Fact]
    public async Task GetOmensForCurrency_CaseInsensitive()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmensForCurrency("exalted orb");
        Assert.Equal(4, omens.Count);
    }

    [Fact]
    public async Task GetOmenByEffect_ReturnsCorrectOmen()
    {
        var service = await CreateMinimalServiceAsync();
        var omen = service.GetOmenByEffect(OmenEffect.ForceAnnulPrefix);
        Assert.NotNull(omen);
        Assert.Equal("omen_sinistral_annul", omen.Id);
    }

    [Fact]
    public async Task GetOmenByEffect_ChaosWhittling_ReturnsWhittling()
    {
        var service = await CreateMinimalServiceAsync();
        var omen = service.GetOmenByEffect(OmenEffect.ChaosWhittling);
        Assert.NotNull(omen);
        Assert.Equal("omen_whittling", omen.Id);
    }

    [Fact]
    public async Task GetOmenByEffect_OmenOfLight_ReturnsLight()
    {
        var service = await CreateMinimalServiceAsync();
        var omen = service.GetOmenByEffect(OmenEffect.OmenOfLight);
        Assert.NotNull(omen);
        Assert.Equal("omen_of_light", omen.Id);
    }

    [Fact]
    public async Task AllOmens_HaveNonZeroFallbackPrices()
    {
        var service = await CreateMinimalServiceAsync();
        var omens = service.GetOmens();
        foreach (var omen in omens)
        {
            var price = service.GetMarketPrice(omen.Name);
            Assert.True(price > 0, $"Omen '{omen.Name}' has zero or negative fallback price: {price}");
        }
    }

    [Fact]
    public async Task FindEssenceForMod_FiltersOutInapplicableItemClasses()
    {

        var service = await CreateMinimalServiceAsync();
        var results = service.FindEssenceForMod("IncreasedCastSpeed", "Amulet");
        Assert.Empty(results);
    }

    [Fact]
    public async Task FindEssenceForMod_ReturnsEssencesForApplicableItemClass()
    {

        var service = await CreateMinimalServiceAsync();
        var results = service.FindEssenceForMod("IncreasedCastSpeed", "Focus");
        Assert.NotEmpty(results);
        Assert.All(results, e => Assert.Equal("Alacrity", e.BaseName));
    }

    [Fact]
    public async Task FindEssenceForMod_AllEquipmentEssence_ReturnsForAmulet()
    {

        var service = await CreateMinimalServiceAsync();
        var results = service.FindEssenceForMod("AllAttributes", "Amulet");
        Assert.NotEmpty(results);
        Assert.All(results, e => Assert.Equal("Infinite", e.BaseName));
    }

    [Fact]
    public async Task GreaterTransmuteAndAugment_MinModLevel_Is44()
    {
        var service = await CreateMinimalServiceAsync();

        var greaterTransmute = service.GetCurrencyTiers(CurrencyMechanic.Transmutation)
            .Single(c => c.Name == "Greater Orb of Transmutation");
        var greaterAugment = service.GetCurrencyTiers(CurrencyMechanic.Augmentation)
            .Single(c => c.Name == "Greater Orb of Augmentation");

        Assert.Equal(44, greaterTransmute.MinModLevel);
        Assert.Equal(44, greaterAugment.MinModLevel);
    }

    [Fact]
    public async Task PerfectBattleEssence_Uses050AttackSkillValues()
    {
        var service = await CreateMinimalServiceAsync();

        var bowEssence = service.FindEssenceForMod("EssenceAttackSkillLevel", "Bow")
            .Single(e => e.Name == "Perfect Essence of Battle");
        var crossbowEssence = service.FindEssenceForMod("EssenceAttackSkillLevel", "Crossbow")
            .Single(e => e.Name == "Perfect Essence of Battle");

        Assert.Equal("+2 to Level of all Attack Skills", bowEssence.GetModForItemClass("Bow").ModText);
        Assert.Equal("+3 to Level of all Attack Skills", crossbowEssence.GetModForItemClass("Crossbow").ModText);
    }

    [Fact]
    public async Task EssenceMods_Use050PerfectBattleValuesByWeaponClass()
    {
        var service = await CreateMinimalServiceAsync();
        var bow = new CraftableItem
        {
            BaseItemId = "bow/base",
            BaseName = "Bow",
            ItemClass = "Bow",
            Tags = ["bow", "weapon", "default"],
            ItemLevel = 82,
            Rarity = ItemRarity.Rare,
        };
        var crossbow = bow.DeepCopy();
        crossbow.BaseItemId = "crossbow/base";
        crossbow.BaseName = "Crossbow";
        crossbow.ItemClass = "Crossbow";
        crossbow.Tags = ["crossbow", "weapon", "default"];

        var bowMod = service.GetEssenceModsForItem(bow).Single(m => m.Group == "EssenceAttackSkillLevel");
        var crossbowMod = service.GetEssenceModsForItem(crossbow).Single(m => m.Group == "EssenceAttackSkillLevel");

        Assert.Equal("+2 to Level of all Attack Skills", bowMod.Text);
        Assert.Equal(new[] { new StatRange("attack_skill_level", 2, 2) }, bowMod.Stats);
        Assert.Equal("+3 to Level of all Attack Skills", crossbowMod.Text);
        Assert.Equal(new[] { new StatRange("attack_skill_level", 3, 3) }, crossbowMod.Stats);
    }

    [Fact]
    public async Task CachedRePoeMods_AreNormalizedFor050SkillLevelCaps()
    {
        var staleCrossbowMod = new ModDefinition
        {
            ModId = "GlobalProjectileSkillGemLevelTwoHandWeapon5",
            Name = "of Old Projectiles",
            SlotType = ModSlotType.Suffix,
            Group = "IncreaseSocketedGemLevel",
            RequiredLevel = 81,
            Tier = 1,
            Text = "+7 to Level of all [Projectile] Skills",
            Stats = [new StatRange("projectile_skill_gem_level_+", 7, 7)],
            SpawnWeights = [new SpawnWeight("crossbow", 1), new SpawnWeight("default", 0)],
        };
        var crossbowBase = new CraftingBaseItem
        {
            Id = "crossbow/base",
            Name = "Crossbow",
            ItemClass = "Crossbow",
            Tags = ["crossbow", "weapon", "default"],
        };
        var repo = new StubRepo
        {
            Mods = [staleCrossbowMod],
            BaseItems = [crossbowBase],
            LastSync = DateTimeOffset.UtcNow,
        };
        var service = new CraftingDataService(new StubHttpClientFactory(), repo, new StubPricingService());
        await service.InitializeAsync();

        var item = new CraftableItem
        {
            BaseItemId = "crossbow/base",
            BaseName = "Crossbow",
            ItemClass = "Crossbow",
            Tags = ["crossbow", "weapon", "default"],
            ItemLevel = 82,
            Rarity = ItemRarity.Rare,
        };

        var mod = service.GetEligibleMods(item, ModSlotType.Suffix).Single();

        Assert.Equal("+5 to Level of all [Projectile] Skills", mod.Text);
        Assert.Equal(new[] { new StatRange("projectile_skill_gem_level_+", 5, 5) }, mod.Stats);
    }

    private static readonly ModDefinition DummyMod = new()
    {
        ModId = "dummy", Name = "Dummy", SlotType = ModSlotType.Prefix, Group = "Dummy",
        RequiredLevel = 1, Stats = [], SpawnWeights = [new SpawnWeight("default", 100)],
    };

    private static readonly CraftingBaseItem DummyBase = new()
    {
        Id = "dummy/base", Name = "Dummy Base", ItemClass = "Body Armours",
        Tags = ["default"],
    };

    private class StubRepo : ICraftingDataRepository
    {
        public List<ModDefinition> Mods { get; set; } = [];
        public List<CraftingBaseItem> BaseItems { get; set; } = [];
        public DateTimeOffset? LastSync { get; set; }

        public Task<IReadOnlyList<ModDefinition>> GetModsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ModDefinition>>(Mods);
        public Task SaveModsAsync(IReadOnlyList<ModDefinition> mods, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<IReadOnlyList<CraftingBaseItem>> GetBaseItemsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<CraftingBaseItem>>(BaseItems);
        public Task SaveBaseItemsAsync(IReadOnlyList<CraftingBaseItem> items, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<DateTimeOffset?> GetLastSyncTimeAsync(CancellationToken ct = default) =>
            Task.FromResult(LastSync);
        public Task SetLastSyncTimeAsync(DateTimeOffset time, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private class StubPricingService : IPricingDataService
    {
        public Dictionary<string, double> Prices { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> RequestedNames { get; } = [];

        public Task InitializeAsync(string league, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<PriceEstimate?> GetEstimateAsync(ParsedItem item, string league, CancellationToken ct = default)
        {
            RequestedNames.Add(item.Name);
            if (Prices.TryGetValue(item.Name, out var price))
                return Task.FromResult<PriceEstimate?>(new PriceEstimate
                {
                    Source = "test",
                    ChaosValue = price,
                    FetchedAt = DateTimeOffset.UtcNow,
                });
            return Task.FromResult<PriceEstimate?>(null);
        }
    }
}
