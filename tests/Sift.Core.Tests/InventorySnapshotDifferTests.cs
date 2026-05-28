using Sift.Core.Interfaces;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class InventorySnapshotDifferTests
{
    [Fact]
    public void Diff_SumsStacksAndResolvesCurrencyNames()
    {
        var entry = new List<GameInventoryItem>
        {
            new("CurrencyUpgradeToMagic", "Orb of Transmutation", 40),
            new("CurrencyUpgradeToMagic", "Orb of Transmutation", 38),
            new("CurrencyAddModToRare", "Exalted Orb", 9),
            new("CurrencyRerollRare", "Chaos Orb", 20),
        };

        var exit = new List<GameInventoryItem>
        {
            new("CurrencyUpgradeToMagic", "Orb of Transmutation", 40),
            new("CurrencyUpgradeToMagic", "Orb of Transmutation", 40),
            new("CurrencyAddModToRare", "Exalted Orb", 10),
            new("CurrencyRerollRare", "Chaos Orb", 18),
        };

        var deltas = InventorySnapshotDiffer.Diff(entry, exit);

        Assert.Collection(
            deltas,
            delta =>
            {
                Assert.Equal("CurrencyUpgradeToMagic", delta.ItemId);
                Assert.Equal("Orb of Transmutation", delta.DisplayName);
                Assert.Equal(2, delta.QuantityDelta);
            },
            delta =>
            {
                Assert.Equal("CurrencyAddModToRare", delta.ItemId);
                Assert.Equal("Exalted Orb", delta.DisplayName);
                Assert.Equal(1, delta.QuantityDelta);
            },
            delta =>
            {
                Assert.Equal("CurrencyRerollRare", delta.ItemId);
                Assert.Equal("Chaos Orb", delta.DisplayName);
                Assert.Equal(-2, delta.QuantityDelta);
            });
    }

    [Fact]
    public void Diff_ReturnsEmptyWhenSnapshotMissing()
    {
        var snapshot = new List<GameInventoryItem>
        {
            new("CurrencyUpgradeToMagic", "Orb of Transmutation", 40),
        };

        Assert.Empty(InventorySnapshotDiffer.Diff(null, snapshot));
        Assert.Empty(InventorySnapshotDiffer.Diff(snapshot, null));
    }

    [Fact]
    public void Diff_TreatsEmptySnapshotAsValidInventory()
    {
        var exit = new List<GameInventoryItem>
        {
            new("CurrencyAddModToRare", "Exalted Orb", 1),
        };

        var delta = Assert.Single(InventorySnapshotDiffer.Diff([], exit));
        Assert.Equal("CurrencyAddModToRare", delta.ItemId);
        Assert.Equal(1, delta.QuantityDelta);
    }

    [Theory]
    [InlineData("CurrencyBreachShard_", "Simulacrum Splinter")]
    [InlineData("CurrencyBreachShard__", "Breach Splinter")]
    [InlineData("CurrencyAfflictionShard", "Simulacrum Splinter")]
    [InlineData("CurrencyBreachShard", "Breach Splinter")]
    [InlineData("CurrencyRitualSplinter", "Petition Splinter")]
    [InlineData("CurrencyRitualSplinter_", "Petition Splinter")]
    [InlineData("CurrencyRitualShard", "Petition Splinter")]
    [InlineData("CurrencyExpeditionShard", "Runic Splinter")]
    [InlineData("CurrencyIdentification", "Scroll of Wisdom")]
    [InlineData("CurrencyUpgradeToMagicShard", "Transmutation Shard")]
    [InlineData("CurrencyUpgradeMagicToRareShard", "Regal Shard")]
    [InlineData("CurrencyUpgradeRandomlyShard", "Chance Shard")]
    [InlineData("CurrencyAddEquipmentSocketShard", "Artificer's Shard")]
    [InlineData("CurrencyFlaskQuality", "Glassblower's Bauble")]
    [InlineData("CurrencyWeaponQuality", "Blacksmith's Whetstone")]
    [InlineData("CurrencyMagicQuality", "Arcanist's Etcher")]
    [InlineData("CurrencyAddSkillGemSocket3", "Lesser Jeweller's Orb")]
    [InlineData("CurrencyAddSkillGemSocket4", "Greater Jeweller's Orb")]
    [InlineData("CurrencyAddSkillGemSocket5", "Perfect Jeweller's Orb")]
    [InlineData("CurrencyFractureRare", "Fracturing Orb")]
    [InlineData("CurrencyRefreshExpedition", "Exotic Coinage")]
    [InlineData("CurrencyCorruptedEssenceHysteria__", "Essence of Hysteria")]
    [InlineData("CurrencyCorruptedEssenceDelirium_", "Essence of Delirium")]
    [InlineData("CurrencyCorruptedEssenceHorror_", "Essence of Horror")]
    [InlineData("CurrencyCorruptedEssenceAbyss", "Essence of the Abyss")]
    [InlineData("CurrencyCorruptedEssenceInsanity", "Essence of Insanity")]
    [InlineData("CurrencyEssenceCaster_", "Essence of Sorcery")]
    [InlineData("CurrencyGreaterEssenceSpeedCaster", "Greater Essence of Alacrity")]
    [InlineData("CurrencyPerfectEssenceLightningResist", "Perfect Essence of Grounding")]
    [InlineData("CurrencyIncursionDoubleCorruptGem__", "Crystallised Corruption")]
    [InlineData("CurrencyIncursionDoubleCorrupt", "Architect's Orb")]
    [InlineData("CurrencyIncursionModifySoulCore", "Core Destabiliser")]
    [InlineData("CurrencyIncursionCorruptTablet", "Ancient Infuser")]
    [InlineData("CurrencyIncursionMutateUnique", "Vaal Cultivation Orb")]
    [InlineData("CurrencyIncursionExtractAllSocketablesCurrency", "Orb of Extraction")]
    [InlineData("CurrencyIncursionWeaponOrArmourQualityHigh", "Vaal Infuser")]
    [InlineData("CurrencyJewelleryQualityLife", "Flesh Catalyst")]
    [InlineData("CurrencyJewelleryQualityMana", "Neural Catalyst")]
    [InlineData("CurrencyJewelleryQualityDefences", "Carapace Catalyst")]
    [InlineData("CurrencyJewelleryQualityPhysical", "Uul-Netol's Catalyst")]
    [InlineData("CurrencyJewelleryQualityFire", "Xoph's Catalyst")]
    [InlineData("CurrencyJewelleryQualityCold", "Tul's Catalyst")]
    [InlineData("CurrencyJewelleryQualityLightning", "Esh's Catalyst")]
    [InlineData("CurrencyJewelleryQualityChaos", "Chayula's Catalyst")]
    [InlineData("CurrencyJewelleryQualityAttack", "Reaver Catalyst")]
    [InlineData("CurrencyJewelleryQualityCaster", "Sibilant Catalyst")]
    [InlineData("CurrencyJewelleryQualitySpeed", "Skittering Catalyst")]
    [InlineData("CurrencyJewelleryQualityAttribute", "Adaptive Catalyst")]
    public void CurrencyCatalog_ResolvesKnownShardNames(string itemId, string expectedName)
    {
        Assert.Equal(expectedName, CurrencyItemCatalog.ResolveName(itemId));
    }

    [Theory]
    [InlineData("CurrencyDistilledIre", "Diluted Liquid Ire")]
    [InlineData("DistilledEmotion1", "Diluted Liquid Ire")]
    [InlineData("CurrencyDistilledGuilt", "Diluted Liquid Guilt")]
    [InlineData("DistilledEmotion2", "Diluted Liquid Guilt")]
    [InlineData("CurrencyDistilledGreed_", "Diluted Liquid Greed")]
    [InlineData("DistilledEmotion3", "Diluted Liquid Greed")]
    [InlineData("CurrencyDistilledParanoia", "Liquid Paranoia")]
    [InlineData("DistilledEmotion4", "Liquid Paranoia")]
    [InlineData("CurrencyDistilledEnvy", "Liquid Envy")]
    [InlineData("DistilledEmotion5", "Liquid Envy")]
    [InlineData("CurrencyDistilledDisgust", "Liquid Disgust")]
    [InlineData("DistilledEmotion6", "Liquid Disgust")]
    [InlineData("CurrencyDistilledDespair", "Liquid Despair")]
    [InlineData("DistilledEmotion7", "Liquid Despair")]
    [InlineData("CurrencyDistilledFear", "Concentrated Liquid Fear")]
    [InlineData("DistilledEmotion8", "Concentrated Liquid Fear")]
    [InlineData("CurrencyDistilledSuffering", "Concentrated Liquid Suffering")]
    [InlineData("DistilledEmotion9", "Concentrated Liquid Suffering")]
    [InlineData("CurrencyDistilledIsolation", "Concentrated Liquid Isolation")]
    [InlineData("DistilledEmotion10", "Concentrated Liquid Isolation")]
    public void CurrencyCatalog_ResolvesLiquidEmotionNames(string itemId, string expectedName)
    {
        Assert.Equal(expectedName, CurrencyItemCatalog.ResolveName(itemId));
    }

    [Theory]
    [InlineData("RuneColdGreater", "Greater Glacial Rune")]
    [InlineData("RuneDexterityGreater", "Greater Adept Rune")]
    [InlineData("RuneEnhanceLesser", "Lesser Iron Rune")]
    [InlineData("RuneManaLesser_", "Lesser Mind Rune")]
    [InlineData("RuneSpecial18", "Countess Seske's Rune of Archery")]
    public void CurrencyCatalog_ResolvesRuneNames(string itemId, string expectedName)
    {
        Assert.Equal(expectedName, CurrencyItemCatalog.ResolveName(itemId));
        Assert.True(CurrencyItemCatalog.IsMappedInventoryItemId(itemId));
        Assert.True(CurrencyItemCatalog.IsTrackedInventoryItemId(itemId));
    }

    [Theory]
    [InlineData("SoulCoreStrength", "Soul Core of Atmohua")]
    [InlineData("SoulCoreSpecial15", "Xipocado's Soul Core of Dominion")]
    [InlineData("TalismanBear", "Bear Idol")]
    [InlineData("TalismanSpecial7", "Idol of Ralakesh")]
    [InlineData("AmanamusGaze", "Amanamu's Gaze")]
    [InlineData("ThesisOfSouls", "Jiquani's Thesis")]
    public void CurrencyCatalog_ResolvesSocketableNames(string itemId, string expectedName)
    {
        Assert.Equal(expectedName, CurrencyItemCatalog.ResolveName(itemId));
        Assert.True(CurrencyItemCatalog.IsMappedInventoryItemId(itemId));
        Assert.True(CurrencyItemCatalog.IsTrackedInventoryItemId(itemId));
    }

    [Theory]
    [InlineData("CurrencyOmenOnExaltAddPrefixes", "Omen of Sinistral Exaltation")]
    [InlineData("CurrencyOmenOnExaltAddSuffixes", "Omen of Dextral Exaltation")]
    [InlineData("CurrencyOmenOnExaltAddTwoMods", "Omen of Greater Exaltation")]
    [InlineData("OmenOnExaltConsumeQuality", "Omen of Catalysing Exaltation")]
    [InlineData("CurrencyOmenOnLowLifeFullyHeal", "Omen of Resurgence")]
    [InlineData("CurrencyOmenOnLowLifeRecoverCharges", "Omen of Refreshment")]
    [InlineData("OmenSellVendorRandomise_", "Omen of Bartering")]
    [InlineData("OmenOnChanceAncientOrb", "Omen of the Ancients")]
    [InlineData("OmenGambleNoGoldCost", "Omen of Gambling")]
    [InlineData("OmenTormentedMonsterReleased", "Omen of the Hunt")]
    [InlineData("OmenOnChaosMapMonsterRarity__", "Omen of Chaotic Monsters")]
    [InlineData("OmenOnChaosMapItemRarity", "Omen of Chaotic Rarity")]
    [InlineData("OmenOnChaosMapPackSize", "Omen of Chaotic Quantity")]
    [InlineData("OmenOnDivineRerollImplicits", "Omen of the Blessed")]
    [InlineData("OmenRogueExileSummonsPartyMember", "Omen of Reinforcements")]
    [InlineData("OmenOnAnnulRemoveAbyssMod_", "Omen of Light")]
    [InlineData("OmenOnAbyssRerollOptions_", "Omen of Abyssal Echoes")]
    [InlineData("OmenOnAbyssAddPrefixes_", "Omen of Sinistral Necromancy")]
    [InlineData("OmenOnAbyssAddSuffixes", "Omen of Dextral Necromancy")]
    [InlineData("OmenOnAbyssVeilAllAndCorrupt", "Omen of Putrefaction")]
    [InlineData("OmenOnAbyssGuarenteeLichTypeMod1", "Omen of the Sovereign")]
    [InlineData("OmenOnAbyssGuarenteeLichTypeMod2", "Omen of the Liege")]
    [InlineData("OmenOnAbyssGuarenteeLichTypeMod3", "Omen of the Blackblooded")]
    public void CurrencyCatalog_ResolvesOmenNames(string itemId, string expectedName)
    {
        Assert.Equal(expectedName, CurrencyItemCatalog.ResolveName(itemId));
    }

    [Theory]
    [InlineData("CurrencyAddModToRare")]
    [InlineData("OmenOfLight")]
    [InlineData("omen_of_light")]
    [InlineData("CurrencyEssenceCaster_")]
    [InlineData("DistilledEmotion1")]
    [InlineData("AbyssalBenchTicketWeaponHigh")]
    [InlineData("ExpeditionVendorCurrencyFaction2")]
    public void CurrencyCatalog_TracksCurrencyAndOmenInventoryIds(string itemId)
    {
        Assert.True(CurrencyItemCatalog.IsTrackedInventoryItemId(itemId));
    }

    [Theory]
    [InlineData("CurrencySeasonStartThing")]
    [InlineData("RuneSeasonStartThing")]
    [InlineData("rune_season_start_thing")]
    [InlineData("SoulCoreSeasonStartThing")]
    [InlineData("soul_core_season_start_thing")]
    public void CurrencyCatalog_TreatsFutureStackablePrefixesAsInventoryCandidates(string itemId)
    {
        Assert.True(CurrencyItemCatalog.IsCandidateInventoryItemId(itemId));
        Assert.False(CurrencyItemCatalog.IsMappedInventoryItemId(itemId));
    }

    [Theory]
    [InlineData("Metadata/Items/Currency/OmenOfLight")]
    [InlineData("Art/2DItems/Currency/OmenOfLight.dds")]
    [InlineData("Ring")]
    public void CurrencyCatalog_DoesNotTrackNonPrimaryInventoryIds(string itemId)
    {
        Assert.False(CurrencyItemCatalog.IsTrackedInventoryItemId(itemId));
    }
}
