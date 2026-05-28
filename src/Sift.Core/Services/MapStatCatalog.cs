using Sift.Core.Interfaces;

namespace Sift.Core.Services;

public static class MapStatCatalog
{
    private static readonly Dictionary<int, (string Name, string Group)> KnownStats = new()
    {
        [1932] = ("ContentCounter1932", "Internal"),
        [24170] = ("ContentCounter24170", "Internal"),
        [19661] = ("TabletContentFlag19661", "Internal"),
        [20232] = ("TabletContentFlag20232", "Internal"),
        [4327] = ("TabletInternal4327", "Internal"),
        [4812] = ("TabletInternal4812", "Internal"),
        [6122] = ("TabletInternal6122", "Internal"),
        [6260] = ("TabletSourceFlag6260", "Internal"),
        [10123] = ("TabletRareMonsterSource10123", "Internal"),
        [3456] = ("InternalStat3456", "Internal"),
        [10122] = ("ScaledRarityInternal", "Internal"),
        [24561] = ("PowerfulMapBoss", "ContentFlag"),
        [22615] = ("TabletSourceFlag22615", "Internal"),
        [22049] = ("SacredSpiritSource22049", "Internal"),
        [22617] = ("Irradiated", "ContentFlag"),
        [24480] = ("MonsterEffectiveness", "MapMod"),

        [12830] = ("AbyssBossChance", "AtlasPassive"),
        [21736] = ("MapBossAdditionalModifier", "AtlasPassive"),
        [22315] = ("MapBossWaystoneQuantity", "AtlasPassive"),
        [24484] = ("AbyssOverrunNearbyMapChance", "AtlasPassive"),
        [24498] = ("AdditionalAbyssPit", "AtlasPassive"),
        [24615] = ("AbyssBossChanceKeystone", "Internal"),
        [24673] = ("WaystoneModsApplyToAbyssDepths", "AtlasPassive"),
        [8227] = ("AbyssDifficultyRewardPerPit", "MapMod"),
        [23638] = ("AbyssPitsAlwaysHaveRewards", "MapMod"),
        [23034] = ("NaturalRareMonstersExtraAbyssalModifier", "MapMod"),

        [5485] = ("BreachMonsterDamageTaken", "AtlasPassive"),
        [5258] = ("BreachMonsterDensity", "AtlasPassive"),
        [12480] = ("BreachClaspedHands", "AtlasPassive"),
        [12861] = ("BreachAdditionalRareMonsters", "AtlasPassive"),
        [12862] = ("BreachMagicMonsters", "AtlasPassive"),
        [12883] = ("BreachOpenCloseSpeed", "AtlasPassive"),
        [14629] = ("BreachChestSplinterQuantity", "AtlasPassive"),
        [14630] = ("BreachSplinterQuantity", "AtlasPassive"),
        [17277] = ("BreachClaspedHandsDoubleSplinterChance", "AtlasPassive"),
        [20255] = ("BreachClaspedHands", "AtlasPassive"),
        [20256] = ("BreachClaspedHandsGuardedMagicPackChance", "AtlasPassive"),
        [20259] = ("BreachHandsInflictWakingNightmare", "AtlasPassive"),
        [24169] = ("BreachPresence", "ContentFlag"),
        [21667] = ("DeliriumMirror", "ContentFlag"),

        [15174] = ("RitualAltars", "ContentFlag"),
        [24214] = ("AdditionalSummoningCircle", "ContentFlag"),
        [13207] = ("RitualRareMonsterModifier", "AtlasPassive"),
        [13209] = ("RitualIncreasedTribute", "AtlasPassive"),
        [13269] = ("RitualReducedRerollCost", "AtlasPassive"),
        [16685] = ("RitualReducedDeferCost", "AtlasPassive"),
        [20655] = ("RitualMonstersMagicChance", "AtlasPassive"),

        [12868] = ("DeliriumUniqueBossChance", "AtlasPassive"),
        [12805] = ("DeliriumSplinterStackSize", "AtlasPassive"),
        [12880] = ("DeliriumBossSplinterAmount", "AtlasPassive"),
        [11675] = ("DeliriumFogNeverDissipates", "ContentFlag"),
        [12925] = ("DeliriumDifficulty", "MapMod"),
        [20265] = ("DeliriumMirrorDifficultyScalingDoubled", "AtlasPassive"),
        [20709] = ("SimulacrumSplinters", "AtlasPassive"),
        [20710] = ("DeliriumMirrorTimerPauseSeconds", "AtlasPassive"),
        [20711] = ("DeliriumFracturingMirrors", "AtlasPassive"),
        [20732] = ("DeliriumBossLife", "AtlasPassive"),
        [24714] = ("DeliriumMagicMonsterAdditionalModifierChance", "AtlasPassive"),
        [24715] = ("DeliriumMagicMonsterRarity", "AtlasPassive"),
        [24716] = ("DeliriumCurrencyStolenByBoss", "AtlasPassive"),
        [24717] = ("DeliriumStolenCurrencyDuplicateChance", "AtlasPassive"),
        [24718] = ("DeliriumRareMonsterDemons", "AtlasPassive"),
        [24719] = ("DeliriumDemonRareMonsterQuantity", "AtlasPassive"),
        [24720] = ("DeliriumDemonRareMonsterExperience", "AtlasPassive"),

        [13515] = ("ExpeditionExplosiveRadius", "AtlasPassive"),
        [13632] = ("ExpeditionLogbookQuantity", "AtlasPassive"),
        [13763] = ("ExpeditionRemnantAdditionalPrefix", "AtlasPassive"),
        [13764] = ("ExpeditionExplosivePlacementRange", "AtlasPassive"),
        [13793] = ("ExpeditionRunicMonsterMarkers", "AtlasPassive"),
        [13797] = ("ExpeditionArtifactQuantity", "AtlasPassive"),
        [13798] = ("ExpeditionExoticCoinageQuantity", "AtlasPassive"),
        [13801] = ("ExpeditionChestMarkers", "AtlasPassive"),
        [16688] = ("ExpeditionDetonationChainTravelSpeed", "AtlasPassive"),
        [20257] = ("ExpeditionRemnantAdditionalSuffix", "AtlasPassive"),
        [20258] = ("ExtremeArchaeology", "AtlasPassive"),
        [20452] = ("ExpeditionChestDespawnSeconds", "AtlasPassive"),
        [20453] = ("ExpeditionRareMonsters", "AtlasPassive"),
        [20454] = ("ExpeditionRemnantEffect", "AtlasPassive"),
        [20666] = ("ExpeditionLogbookImplicitModifiers", "AtlasPassive"),
        [22930] = ("ExpeditionLogbookLevel", "AtlasPassive"),

        [15585] = ("CoalescedCorruptionSpawnChance", "MapMod"),
        [5469] = ("ShrineRandomAdditionalEffect", "MapMod"),
        [19757] = ("TranscendedMonsterPacks", "MapMod"),
        [19754] = ("BeastMonsterPacks", "MapMod"),
        [21755] = ("CorruptionAmalgamationsStrongVarieties", "MapMod"),
        [21775] = ("CorruptionAmalgamationsScaleWithCoalesces", "MapMod"),
        [21776] = ("CorruptionCoalescenceDifficultyPerMerge", "ContentFlag"),
        [21777] = ("CorruptionCoalescenceRewardPerMerge", "ContentFlag"),
        [21778] = ("CorruptionCoalescenceItemRarityPerMerge", "ContentFlag"),
        [20197] = ("MountingGreed", "MapMod"),
        [21737] = ("WaystonePrefixModifierEffect", "MapMod"),
        [21738] = ("WaystoneSuffixModifierEffect", "MapMod"),
        [22321] = ("MonsterLevelOfArea", "MapMod"),
        [12692] = ("CorruptionMergeRadius", "MapMod"),
        [15155] = ("MonstersMoreLife", "MapMod"),
        [15156] = ("MonstersLessLife", "MapMod"),
        [15157] = ("MonstersLessDamage", "MapMod"),
        [15158] = ("MonstersMoreDamage", "MapMod"),

        [5593] = ("TempleMonsterExperience", "MapMod"),
        [19768] = ("TempleInternal19768", "Internal"),
        [24604] = ("TempleRareMonsterEffectiveness", "MapMod"),
        [24605] = ("TempleHumanoidMonsterEffectiveness", "MapMod"),
        [24607] = ("TempleUniqueMonsterEffectiveness", "MapMod"),
        [24608] = ("TempleMonsterItemRarity", "MapMod"),
        [24609] = ("TempleConstructMonsterEffectiveness", "MapMod"),
        [24677] = ("TempleChestItemRarity", "MapMod"),
        [24704] = ("TempleNormalMonsterEffectiveness", "MapMod"),
        [24861] = ("TempleModifierEffectInternal24861", "Internal"),
        [24862] = ("TempleModifierEffectInternal24862", "Internal"),
        [24863] = ("TempleModifierEffectInternal24863", "Internal"),
        [24874] = ("AdditionalUnchainedBeast", "ContentFlag"),
    };

    public static GameMapMod Normalize(GameMapMod mod)
    {
        if (mod.StatId > 0 && KnownStats.TryGetValue(mod.StatId, out var known))
            return new GameMapMod(known.Name, known.Group, mod.StatId, mod.Value, ModXpClassification.Classify(known.Name));

        return mod with { XpRelevance = ModXpClassification.Classify(mod.ModName) };
    }

    public static IReadOnlyList<GameMapMod> NormalizeAll(IEnumerable<GameMapMod> mods)
    {
        var source = mods.ToList();
        if (source.Count == 0)
            return [];

        var statIds = source.Select(m => m.StatId).ToHashSet();
        var hasVoidSecretsShrineTablet =
            statIds.Contains(21745) && // Azmeri spirit chance
            statIds.Contains(22477) && // additional rare chests
            statIds.Contains(22527);   // gold found
        var hasAbyssTablet =
            statIds.Contains(6260) ||  // common Abyss tablet source flag
            statIds.Contains(16586) || // rare monsters from Abysses
            statIds.Contains(24448);   // desecrated currency from Abysses
        var hasRitualTablet =
            statIds.Contains(13209) || // increased tribute from sacrificed monsters
            statIds.Contains(13269) || // reduced favour reroll tribute cost
            statIds.Contains(16685) || // reduced defer tribute cost
            statIds.Contains(20655);   // revived monsters magic chance
        var result = new List<GameMapMod>(source.Count);
        var hasAdditionalAbyss = false;
        var hasAdditionalShrine = false;

        foreach (var raw in source)
        {
            var mod = Normalize(raw);

            if (raw.StatId == 6260 && hasAbyssTablet)
            {
                result.Add(mod);
                continue;
            }

            if (hasVoidSecretsShrineTablet && raw.StatId == 21745)
            {
                result.Add(new GameMapMod("AzmeriSpiritChance", "MapMod", raw.StatId, raw.Value, ModXpRelevance.Neutral));
                continue;
            }

            if (raw.StatId is 19661 or 20232)
            {
                if (raw.Value <= 0)
                    continue;

                if (hasVoidSecretsShrineTablet)
                {
                    if (hasAdditionalShrine)
                        continue;

                    hasAdditionalShrine = true;
                    result.Add(new GameMapMod("AdditionalShrine", "ContentFlag", raw.StatId, raw.Value, ModXpRelevance.Neutral));
                    continue;
                }

                if (hasAbyssTablet)
                {
                    if (hasAdditionalAbyss)
                        continue;

                    hasAdditionalAbyss = true;
                    result.Add(new GameMapMod("AdditionalAbyss", "ContentFlag", raw.StatId, raw.Value, ModXpRelevance.XpDirect));
                    continue;
                }
            }

            if (raw.StatId == 7252 && hasRitualTablet && raw.Value > 0)
            {
                result.Add(new GameMapMod("RitualAltars", "ContentFlag", raw.StatId, raw.Value, ModXpRelevance.XpDirect));
                continue;
            }

            if (mod.ModName == "AdditionalAbyss")
            {
                if (mod.Value <= 0 || hasAdditionalAbyss)
                    continue;

                hasAdditionalAbyss = true;
            }
            else if (mod.ModName == "AdditionalShrine")
            {
                if (mod.Value <= 0 || hasAdditionalShrine)
                    continue;

                hasAdditionalShrine = true;
            }

            result.Add(mod);
        }

        return result;
    }
}
