using Sift.Core.Interfaces;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class MapStatCatalogTests
{
    [Fact]
    public void NormalizeAll_Uses6260AsAbyssTabletSourceOnly()
    {
        var mods = new List<GameMapMod>
        {
            new("AbyssDifficultyRewardPerPit", "TabletMod", 6260, 1),
            new("TabletContentFlag19661", "Internal", 19661, 1),
            new("TabletContentFlag20232", "Internal", 20232, 1),
            new("MagicMonsters", "MapMod", 1029, 65, ModXpRelevance.XpDirect),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "TabletSourceFlag6260" &&
            mod.ModGroup == "Internal" &&
            mod.StatId == 6260);
        Assert.DoesNotContain(normalized, mod => mod.ModName == "AbyssDifficultyRewardPerPit");
        Assert.Single(normalized, mod => mod.ModName == "AdditionalAbyss");
        Assert.Contains(normalized, mod =>
            mod.ModName == "AdditionalAbyss" &&
            mod.ModGroup == "ContentFlag" &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
    }

    [Fact]
    public void NormalizeAll_Uses7252AsRitualAltarsWhenRitualTabletStatsArePresent()
    {
        var mods = new List<GameMapMod>
        {
            new("ContentFlag3", "ContentFlag", 7252, 1),
            new("RitualReducedDeferCost", "AtlasPassive", 16685, -21),
            new("RitualMonstersMagicChance", "AtlasPassive", 20655, 53),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "RitualAltars" &&
            mod.ModGroup == "ContentFlag" &&
            mod.StatId == 7252 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.DoesNotContain(normalized, mod => mod.ModName == "ContentFlag3");
    }

    [Fact]
    public void NormalizeAll_Uses7252AsRitualAltarsForTributeTablets()
    {
        var mods = new List<GameMapMod>
        {
            new("ContentFlag3", "ContentFlag", 7252, 1),
            new("Stat_13209", "Unknown", 13209, 26),
            new("Stat_13269", "Unknown", 13269, -25),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "RitualAltars" &&
            mod.ModGroup == "ContentFlag" &&
            mod.StatId == 7252 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.Contains(normalized, mod =>
            mod.ModName == "RitualIncreasedTribute" &&
            mod.ModGroup == "AtlasPassive" &&
            mod.StatId == 13209 &&
            mod.Value == 26);
        Assert.Contains(normalized, mod =>
            mod.ModName == "RitualReducedRerollCost" &&
            mod.ModGroup == "AtlasPassive" &&
            mod.StatId == 13269 &&
            mod.Value == -25);
        Assert.DoesNotContain(normalized, mod => mod.ModName == "ContentFlag3");
    }

    [Fact]
    public void NormalizeAll_HidesAmbiguous22615SourceFlag()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_22615", "Unknown", 22615, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.DoesNotContain(normalized, mod => mod.ModName == "SporesDanceThroughAir");
        Assert.DoesNotContain(normalized, mod => mod.ModName == "AdditionalAzmeriSpirit");
        Assert.Contains(normalized, mod =>
            mod.ModName == "TabletSourceFlag22615" &&
            mod.ModGroup == "Internal" &&
            mod.StatId == 22615 &&
            mod.XpRelevance == ModXpRelevance.Neutral);
    }

    [Fact]
    public void NormalizeAll_KeepsTabletMonsterEffectivenessVisibleOutsideDecay()
    {
        var mods = new List<GameMapMod>
        {
            new("MonsterEffectiveness", "MapMod", 24480, 30, ModXpRelevance.XpDirect),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "MonsterEffectiveness" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24480 &&
            mod.Value == 30);
    }

    [Fact]
    public void NormalizeAll_HidesAbyssTabletSourceStats()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_10123", "Unknown", 10123, 30),
            new("SacredSpiritAdditionalPossession", "AtlasPassive", 22049, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "TabletRareMonsterSource10123" &&
            mod.ModGroup == "Internal" &&
            mod.StatId == 10123);
        Assert.Contains(normalized, mod =>
            mod.ModName == "SacredSpiritSource22049" &&
            mod.ModGroup == "Internal" &&
            mod.StatId == 22049);
    }

    [Fact]
    public void NormalizeAll_MapsBreachAndSummoningCircleStats()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_12480", "Unknown", 12480, 2),
            new("Stat_12861", "Unknown", 12861, 1),
            new("Stat_24214", "Unknown", 24214, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "BreachClaspedHands" &&
            mod.ModGroup == "AtlasPassive" &&
            mod.Value == 2 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.Contains(normalized, mod =>
            mod.ModName == "BreachAdditionalRareMonsters" &&
            mod.ModGroup == "AtlasPassive" &&
            mod.Value == 1 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.Contains(normalized, mod =>
            mod.ModName == "AdditionalSummoningCircle" &&
            mod.ModGroup == "ContentFlag" &&
            mod.Value == 1 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
    }

    [Fact]
    public void NormalizeAll_MapsAbyssClosedPitDifficultyReward()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_8227", "Unknown", 8227, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "AbyssDifficultyRewardPerPit" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 8227);
    }

    [Fact]
    public void NormalizeAll_MapsAbyssPitsAlwaysHaveRewards()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_23638", "Unknown", 23638, -100),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "AbyssPitsAlwaysHaveRewards" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 23638 &&
            mod.Value == -100 &&
            mod.XpRelevance == ModXpRelevance.Neutral);
    }

    [Fact]
    public void NormalizeAll_MapsNaturalRareMonstersExtraAbyssalModifier()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_23034", "Unknown", 23034, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "NaturalRareMonstersExtraAbyssalModifier" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 23034 &&
            mod.Value == 1 &&
            mod.XpRelevance == ModXpRelevance.Danger);
    }

    [Fact]
    public void NormalizeAll_MapsTranscendedPacksAndIrradiated()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_19757", "Unknown", 19757, 12),
            new("Stat_22617", "ContentFlag", 22617, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "TranscendedMonsterPacks" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 19757 &&
            mod.Value == 12 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.Contains(normalized, mod =>
            mod.ModName == "Irradiated" &&
            mod.ModGroup == "ContentFlag" &&
            mod.StatId == 22617 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
    }

    [Fact]
    public void NormalizeAll_MapsBeastMonsterPacks()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_19754", "Unknown", 19754, 13),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "BeastMonsterPacks" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 19754 &&
            mod.Value == 13 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
    }

    [Fact]
    public void NormalizeAll_MapsPowerfulMapBossContentFlag()
    {
        var mods = new List<GameMapMod>
        {
            new("TabletSourceFlag24561", "Internal", 24561, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "PowerfulMapBoss" &&
            mod.ModGroup == "ContentFlag" &&
            mod.StatId == 24561 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
    }

    [Fact]
    public void NormalizeAll_MapsOverseerBossTabletStats()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_21736", "Unknown", 21736, 1),
            new("Stat_22315", "Unknown", 22315, 22),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "MapBossAdditionalModifier" &&
            mod.ModGroup == "AtlasPassive" &&
            mod.StatId == 21736 &&
            mod.Value == 1 &&
            mod.XpRelevance == ModXpRelevance.Danger);
        Assert.Contains(normalized, mod =>
            mod.ModName == "MapBossWaystoneQuantity" &&
            mod.ModGroup == "AtlasPassive" &&
            mod.StatId == 22315 &&
            mod.Value == 22 &&
            mod.XpRelevance == ModXpRelevance.Neutral);
    }

    [Fact]
    public void NormalizeAll_MapsFortressShrineAdditionalEffect()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_5469", "Unknown", 5469, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "ShrineRandomAdditionalEffect" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 5469 &&
            mod.XpRelevance == ModXpRelevance.Neutral);
    }

    [Fact]
    public void NormalizeAll_MapsMireDeliriumTabletAndBiomeStats()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_11675", "Unknown", 11675, 1),
            new("Stat_12925", "Unknown", 12925, 9),
            new("Stat_15155", "Unknown", 15155, 60),
            new("Stat_15157", "Unknown", 15157, -28),
            new("Stat_21667", "Unknown", 21667, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "DeliriumFogNeverDissipates" &&
            mod.ModGroup == "ContentFlag" &&
            mod.StatId == 11675 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.Contains(normalized, mod =>
            mod.ModName == "DeliriumDifficulty" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 12925 &&
            mod.Value == 9 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.Contains(normalized, mod =>
            mod.ModName == "MonstersMoreLife" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 15155 &&
            mod.Value == 60 &&
            mod.XpRelevance == ModXpRelevance.Danger);
        Assert.Contains(normalized, mod =>
            mod.ModName == "MonstersLessDamage" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 15157 &&
            mod.Value == -28 &&
            mod.XpRelevance == ModXpRelevance.Neutral);
        Assert.Contains(normalized, mod =>
            mod.ModName == "DeliriumMirror" &&
            mod.ModGroup == "ContentFlag" &&
            mod.StatId == 21667 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
    }

    [Fact]
    public void NormalizeAll_MapsIncursionTempleStatsAndHidesInternalCompanions()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_5593", "Unknown", 5593, 104),
            new("Stat_19768", "Unknown", 19768, 156),
            new("Stat_24604", "Unknown", 24604, 146),
            new("Stat_24605", "Unknown", 24605, 252),
            new("Stat_24607", "Unknown", 24607, 104),
            new("Stat_24608", "Unknown", 24608, 77),
            new("Stat_24609", "Unknown", 24609, 19),
            new("Stat_24677", "Unknown", 24677, 72),
            new("Stat_24704", "Unknown", 24704, 54),
            new("Stat_24861", "Unknown", 24861, 23),
            new("Stat_24862", "Unknown", 24862, 30),
            new("Stat_24863", "Unknown", 24863, 8),
            new("Stat_24874", "Unknown", 24874, 1),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleMonsterExperience" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 5593 &&
            mod.Value == 104 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);
        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleRareMonsterEffectiveness" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24604 &&
            mod.Value == 146 &&
            mod.XpRelevance == ModXpRelevance.Neutral);
        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleHumanoidMonsterEffectiveness" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24605 &&
            mod.Value == 252);
        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleUniqueMonsterEffectiveness" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24607 &&
            mod.Value == 104);
        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleMonsterItemRarity" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24608 &&
            mod.Value == 77);
        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleConstructMonsterEffectiveness" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24609 &&
            mod.Value == 19);
        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleChestItemRarity" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24677 &&
            mod.Value == 72);
        Assert.Contains(normalized, mod =>
            mod.ModName == "TempleNormalMonsterEffectiveness" &&
            mod.ModGroup == "MapMod" &&
            mod.StatId == 24704 &&
            mod.Value == 54);
        Assert.Contains(normalized, mod =>
            mod.ModName == "AdditionalUnchainedBeast" &&
            mod.ModGroup == "ContentFlag" &&
            mod.StatId == 24874 &&
            mod.XpRelevance == ModXpRelevance.XpDirect);

        Assert.Contains(normalized, mod => mod.ModName == "TempleInternal19768" && mod.ModGroup == "Internal");
        Assert.Contains(normalized, mod => mod.ModName == "TempleModifierEffectInternal24861" && mod.ModGroup == "Internal");
        Assert.Contains(normalized, mod => mod.ModName == "TempleModifierEffectInternal24862" && mod.ModGroup == "Internal");
        Assert.Contains(normalized, mod => mod.ModName == "TempleModifierEffectInternal24863" && mod.ModGroup == "Internal");
    }

    [Fact]
    public void NormalizeAll_HidesScaledRarityAndUnknownInternalCompanions()
    {
        var mods = new List<GameMapMod>
        {
            new("Stat_3456", "Unknown", 3456, 1033),
            new("Stat_10122", "Unknown", 10122, 6000),
        };

        var normalized = MapStatCatalog.NormalizeAll(mods);

        Assert.All(normalized, mod => Assert.Equal("Internal", mod.ModGroup));
        Assert.Contains(normalized, mod => mod.ModName == "InternalStat3456");
        Assert.Contains(normalized, mod => mod.ModName == "ScaledRarityInternal");
    }
}
