using Sift.Core.Interfaces;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class JuiceScoreCalculatorTests
{
    [Fact]
    public void Multiplier_EmptyModList_Returns1()
    {
        Assert.Equal(1.0, JuiceScoreCalculator.CalculateMultiplier([]));
    }

    [Fact]
    public void Multiplier_NullModList_Returns1()
    {
        Assert.Equal(1.0, JuiceScoreCalculator.CalculateMultiplier(null!));
    }

    [Fact]
    public void Calculate_EmptyModList_ReturnsZero()
    {
        Assert.Equal(0.0, JuiceScoreCalculator.Calculate([]));
    }

    [Fact]
    public void Multiplier_ExperienceGained100_Returns2x()
    {
        // 100% exp gained -> weight 1.0 -> multiplier = 1 + 100*1.0/100 = 2.0
        var mods = new List<GameMapMod>
        {
            new("ExperienceGained", "MapMod", Value: 100, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(2.0, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_ExperienceGained50_Returns1_5x()
    {
        // 50% exp gained -> 1 + 50*1.0/100 = 1.5
        var mods = new List<GameMapMod>
        {
            new("ExperienceGained", "MapMod", Value: 50, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.5, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_ExperienceGained164_Returns2_64x()
    {
        // 164% exp -> 1 + 164*1.0/100 = 2.64
        var mods = new List<GameMapMod>
        {
            new("ExperienceGained", "MapMod", Value: 164, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(2.64, JuiceScoreCalculator.CalculateMultiplier(mods), 4);
    }

    [Fact]
    public void Multiplier_TempleMonsterExperience_UsesDirectXpWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("TempleMonsterExperience", "MapMod", Value: 104, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(2.04, JuiceScoreCalculator.CalculateMultiplier(mods), 4);
    }

    [Fact]
    public void Multiplier_PackSize40_Returns1_32()
    {
        // PackSize weight = 0.8, so 1 + 40*0.8/100 = 1.32
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 40, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.32, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_TwoMods_Compound()
    {
        // PackSize:40 -> 1.32, Quantity:20 -> 1 + 20*0.2/100 = 1.04
        // Compound: 1.32 * 1.04 = 1.3728
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 40, XpRelevance: ModXpRelevance.XpDirect),
            new("Quantity", "MapMod", Value: 20, XpRelevance: ModXpRelevance.XpDirect),
        };
        Assert.Equal(1.3728, JuiceScoreCalculator.CalculateMultiplier(mods), 4);
    }

    [Fact]
    public void Multiplier_ContentFlagMod_UsesFlat15Percent()
    {
        // AreaCorrupted -> flat 1.15x
        var mods = new List<GameMapMod>
        {
            new("AreaCorrupted", "ContentFlag", Value: 0, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.15, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_TwoContentFlags_Compound()
    {
        // AreaCorrupted * RitualAltars = 1.15 * 1.15 = 1.3225
        var mods = new List<GameMapMod>
        {
            new("AreaCorrupted", "ContentFlag", Value: 0, XpRelevance: ModXpRelevance.XpDirect),
            new("RitualAltars", "ContentFlag", Value: 0, XpRelevance: ModXpRelevance.XpDirect),
        };
        Assert.Equal(1.3225, JuiceScoreCalculator.CalculateMultiplier(mods), 4);
    }

    [Fact]
    public void Multiplier_OnlyXpDirectModsContribute()
    {
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 40, XpRelevance: ModXpRelevance.XpDirect),
            new("MonsterSpeed", "MapMod", Value: 17, XpRelevance: ModXpRelevance.Danger),
            new("Quantity", "MapMod", Value: 20, XpRelevance: ModXpRelevance.Neutral),
        };
        // Only PackSize: 1.32
        Assert.Equal(1.32, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_UnknownXpDirectMod_Ignored()
    {
        var mods = new List<GameMapMod>
        {
            new("SomeUnknownMod", "MapMod", Value: 100, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.0, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_WaystonesFound_ZeroWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("WaystonesFound", "MapMod", Value: 50, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.0, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_DuplicateRareMonsters_UsesCountWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("DuplicateRareMonsters", "AtlasPassive", Value: 1, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.005, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_MonsterPacks_UsesPackCountWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("MonsterPacks", "AtlasPassive", Value: 6, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.048, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_MagicPackSize_UsesMagicPackWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("MagicPackSize", "AtlasPassive", Value: 20, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(1.01, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_EnlighteningShrineStats_UseShrineWeights()
    {
        var mods = new List<GameMapMod>
        {
            new("EnlighteningShrineChance", "AtlasPassive", Value: 100, XpRelevance: ModXpRelevance.XpDirect),
            new("EnlighteningShrineEffect", "AtlasPassive", Value: 100, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.0404, JuiceScoreCalculator.CalculateMultiplier(mods), 4);
    }

    [Fact]
    public void Multiplier_EssenceChance_UsesContentChanceWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("EssenceChance", "AtlasPassive", Value: 40, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.008, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_CleansedMonsterPacks_UsesPackCountWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("CleansedMonsterPacks", "MapMod", Value: 24, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.192, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_TranscendedMonsterPacks_UsesPackCountWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("TranscendedMonsterPacks", "MapMod", Value: 12, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.096, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_BeastMonsterPacks_UsesPackCountWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("BeastMonsterPacks", "MapMod", Value: 13, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.104, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_EssenceMinionMagicChance_UsesLowMagicWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("EssenceMinionMagicChance", "AtlasPassive", Value: 30, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.003, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_RandomExtraContentChance_UsesContentChanceWeight()
    {
        var mods = new List<GameMapMod>
        {
            new("RandomExtraContentChance", "AtlasPassive", Value: 40, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.008, JuiceScoreCalculator.CalculateMultiplier(mods));
    }

    [Fact]
    public void Multiplier_EcologicalShiftMonsterPacks_CanReducePositiveJuice()
    {
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 100, XpRelevance: ModXpRelevance.XpDirect),
            new("EcologicalShiftMonsterPacks", "AtlasPassive", Value: -20, XpRelevance: ModXpRelevance.XpDirect)
        };

        Assert.Equal(1.512, JuiceScoreCalculator.CalculateMultiplier(mods), 4);
    }

    [Fact]
    public void Calculate_JuiceScoreIsMultiplierMinus1Times100()
    {
        // PackSize:40 -> multiplier = 1.32 -> score = 32
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 40, XpRelevance: ModXpRelevance.XpDirect)
        };
        Assert.Equal(32.0, JuiceScoreCalculator.Calculate(mods), 1);
    }

    [Fact]
    public void Multiplier_HighJuice_RazedFields()
    {
        // Real-world: multiplicative compounding
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 43, XpRelevance: ModXpRelevance.XpDirect),              // 1 + 43*0.8/100 = 1.344
            new("MagicMonsters", "MapMod", Value: 249, XpRelevance: ModXpRelevance.XpDirect),         // 1 + 249*0.05/100 = 1.1245
            new("RareMonsters", "MapMod", Value: 95, XpRelevance: ModXpRelevance.XpDirect),           // 1 + 95*0.03/100 = 1.0285
            new("ExperienceGained", "MapMod", Value: 164, XpRelevance: ModXpRelevance.XpDirect),      // 1 + 164*1.0/100 = 2.64
            new("AreaCorrupted", "ContentFlag", Value: 0, XpRelevance: ModXpRelevance.XpDirect),      // 1.15
            new("AdditionalMonsterPacks", "MapMod", Value: 20, XpRelevance: ModXpRelevance.XpDirect), // 1 + 20*0.8/100 = 1.16
            new("SimulacrumSplinters", "MapMod", Value: 50, XpRelevance: ModXpRelevance.XpDirect),    // 1 + 50*0.05/100 = 1.025
            new("DeliriumDifficulty", "MapMod", Value: 40, XpRelevance: ModXpRelevance.XpDirect),     // 1 + 40*0.15/100 = 1.06
            // Danger (ignored):
            new("ExtraFireDamage", "MapMod", Value: 44, XpRelevance: ModXpRelevance.Danger),
            new("MonsterSpeed", "MapMod", Value: 17, XpRelevance: ModXpRelevance.Danger),
        };
        // 1.344 * 1.1245 * 1.0285 * 2.64 * 1.15 * 1.16 * 1.025 * 1.06 ~= 5.64
        var mult = JuiceScoreCalculator.CalculateMultiplier(mods);
        Assert.InRange(mult, 5.0, 6.5); // reasonable range: heavily juiced map ~= 5-6x base
        Assert.True(mult > 1.0);
    }
}

public class MapRunSummaryJuiceTests
{
    [Fact]
    public void JuiceMultiplier_DelegatesToCalculator()
    {
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 40, XpRelevance: ModXpRelevance.XpDirect)
        };
        var summary = new MapRunSummary("TestMap", 79, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, mods);
        Assert.Equal(1.32, summary.JuiceMultiplier);
    }

    [Fact]
    public void AdjustedXpPerHour_NoMods_EqualsRawXpPerHour()
    {
        var summary = new MapRunSummary("TestMap", 79, 1, 1, 1_000_000, 3600.0, 0, DateTimeOffset.UtcNow, []);
        Assert.Equal(summary.XpPerHour, summary.AdjustedXpPerHour);
    }

    [Fact]
    public void AdjustedXpPerHour_100PercentExpGained_Halves()
    {
        // 100% exp gained -> multiplier = 2.0 -> adjusted = XP/hr / 2
        var mods = new List<GameMapMod>
        {
            new("ExperienceGained", "MapMod", Value: 100, XpRelevance: ModXpRelevance.XpDirect)
        };
        var summary = new MapRunSummary("TestMap", 79, 1, 1, 2_000_000, 3600.0, 0, DateTimeOffset.UtcNow, mods);
        // XP/hr = 2,000,000. Adjusted = 2,000,000 / 2.0 = 1,000,000
        Assert.Equal(1_000_000.0, summary.AdjustedXpPerHour, 0.1);
    }

    [Fact]
    public void AdjustedXpPerHour_ZeroSeconds_ReturnsZero()
    {
        var mods = new List<GameMapMod>
        {
            new("PackSize", "MapMod", Value: 40, XpRelevance: ModXpRelevance.XpDirect)
        };
        var summary = new MapRunSummary("TestMap", 79, 1, 1, 1_000_000, 0, 0, DateTimeOffset.UtcNow, mods);
        Assert.Equal(0.0, summary.AdjustedXpPerHour);
    }

    [Fact]
    public void AdjustedXpPerHour_DiminishingReturns()
    {
        // 50% exp -> multiplier 1.5 -> adj = XP / 1.5
        // 150% exp -> multiplier 2.5 -> adj = XP / 2.5
        // The 100% increase from 50 to 150 should not double the divisor
        var mods50 = new List<GameMapMod>
        {
            new("ExperienceGained", "MapMod", Value: 50, XpRelevance: ModXpRelevance.XpDirect)
        };
        var mods150 = new List<GameMapMod>
        {
            new("ExperienceGained", "MapMod", Value: 150, XpRelevance: ModXpRelevance.XpDirect)
        };
        var s50 = new MapRunSummary("Map", 79, 1, 1, 3_000_000, 3600.0, 0, DateTimeOffset.UtcNow, mods50);
        var s150 = new MapRunSummary("Map", 79, 1, 1, 5_000_000, 3600.0, 0, DateTimeOffset.UtcNow, mods150);

        // 50%: 3M/hr / 1.5 = 2M adjusted
        Assert.Equal(2_000_000.0, s50.AdjustedXpPerHour, 0.1);
        // 150%: 5M/hr / 2.5 = 2M adjusted
        Assert.Equal(2_000_000.0, s150.AdjustedXpPerHour, 0.1);
    }
}
