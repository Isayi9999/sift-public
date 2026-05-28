using Sift.Core.Interfaces;

namespace Sift.Core.Services;

public static class JuiceScoreCalculator
{
    /// <summary>
    /// Flat multiplier for ContentFlag mods (e.g., AreaCorrupted, RitualAltars).
    /// Each contributes a 15% boost to the overall juice multiplier.
    /// </summary>
    public const double ContentFlagMultiplier = 1.15;

    /// <summary>
    /// Weights represent what fraction of a mod's stated percentage translates to XP gain.
    /// A weight of 1.0 means the mod value maps directly to XP (e.g., +100% ExpGained = 2x XP).
    /// A weight of 0.05 means only 5% of the stated value translates (e.g., +249% MagicMonsters ~= +12% XP).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> Weights = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["ExperienceGained"] = 1.0,       // direct XP multiplier
        ["MapBossExperience"] = 0.03,      // boss-only XP; small share of a full map
        ["TempleMonsterExperience"] = 1.0, // direct monster XP multiplier in the Temple of Atziri
        ["PackSize"] = 0.8,               // more mobs ~= proportional XP
        ["AdditionalMonsterPacks"] = 0.8,  // extra packs ~= more mobs
        ["CleansedMonsterPacks"] = 0.8,
        ["TranscendedMonsterPacks"] = 0.8,
        ["BeastMonsterPacks"] = 0.8,
        ["MonsterPacks"] = 0.8,
        ["FaridunMonsterPacks"] = 0.8,
        ["MagicMonsters"] = 0.05,          // magic mobs give slightly more XP than white
        ["RareMonsters"] = 0.03,           // rare mobs worth more but very few
        ["Quantity"] = 0.2,                // affects drops more than XP
        ["SimulacrumSplinters"] = 0.05,    // indirect: more delirium mobs
        ["DeliriumDifficulty"] = 0.15,     // adds delirium mob waves
        ["DeliriumDemonRareMonsterExperience"] = 0.03,
        ["DeliriumFracturingMirrors"] = 0.05,
        ["DeliriumUniqueBossChance"] = 0.03,
        ["DeliriumMirrorTimerPauseSeconds"] = 1.0,
        ["WaystonesFound"] = 0.0,          // no XP impact
        ["MonsterEffectiveness"] = 0.15,
        ["AdditionalAbyss"] = 0.5,
        ["AdditionalAbyssPit"] = 0.5,
        ["AbyssRareMonsters"] = 0.5,
        ["AbyssMonsterSpawnAmount"] = 0.15,
        ["AbyssPitMagicMonsterChance"] = 0.05,
        ["AbyssCrackMagicMonsterChance"] = 0.05,
        ["DuplicateRareMonsters"] = 0.5,
        ["AdditionalStrongbox"] = 0.15,
        ["BreachMonsterDensity"] = 0.15,
        ["BreachMagicMonsters"] = 0.05,
        ["BreachPresence"] = 0.3,
        ["RogueExileChance"] = 0.02,
        ["StrongboxChance"] = 0.02,
        ["ShrineChance"] = 0.02,
        ["SummoningCircleChance"] = 0.02,
        ["RitualMonstersMagicChance"] = 0.05,
        ["RitualMonstersRareChance"] = 0.03,
        ["RitualWildwoodPacks"] = 0.8,
        ["ExpeditionRunicMonsterMarkers"] = 0.1,
        ["ExpeditionRareMonsters"] = 0.03,
        ["StrongboxOpenableTwiceChance"] = 0.02,
        ["StrongboxMagicMonsterPacksChance"] = 0.01,
        ["StrongboxRareMonsterPacksChance"] = 0.01,
        ["MagicPackSize"] = 0.05,
        ["ShrineMagicPacksChance"] = 0.02,
        ["EnlighteningShrineChance"] = 0.02,
        ["EnlighteningShrineEffect"] = 0.02,
        ["EssenceChance"] = 0.02,
        ["EssenceMinionMagicChance"] = 0.01,
        ["RandomExtraContentChance"] = 0.02,
        ["EcologicalShiftMonsterPacks"] = 0.8,
    };

    /// <summary>
    /// Computes the multiplicative juice multiplier for a set of map mods.
    /// Each percentage mod contributes: (1 + value * weight / 100).
    /// Each ContentFlag mod contributes a flat 1.15x factor.
    /// The final multiplier is the product of all individual factors.
    /// Returns a value >= 1.0 (1.0 means no juice).
    /// </summary>
    public static double CalculateMultiplier(IReadOnlyList<GameMapMod>? mods)
    {
        if (mods is null or { Count: 0 })
            return 1.0;

        var multiplier = 1.0;

        foreach (var mod in mods)
        {
            if (mod.XpRelevance != ModXpRelevance.XpDirect)
                continue;

            if (mod.ModGroup == "ContentFlag")
            {
                multiplier *= ContentFlagMultiplier;
            }
            else if (Weights.TryGetValue(mod.ModName, out var weight) && weight > 0)
            {
                multiplier *= 1.0 + mod.Value * weight / 100.0;
            }
        }

        return Math.Max(1.0, multiplier);
    }

    /// <summary>
    /// Convenience: returns the juice score as a percentage above baseline.
    /// A score of 0 means no juice; 100 means mods doubled XP; 200 means tripled, etc.
    /// </summary>
    public static double Calculate(IReadOnlyList<GameMapMod>? mods)
    {
        return (CalculateMultiplier(mods) - 1.0) * 100.0;
    }
}
