namespace Sift.Core.Interfaces;

public record GameXpReading(long Experience, int Level);
public record GameAreaData(string ZoneName, int MonsterLevel, int BaseAreaLevel, long InstanceId = 0);
public record GameMapCompletionReading(long InstanceId, int ObjectiveCount, int ObjectiveCapacity);
public record GameInventoryItem(string ItemId, string DisplayName, int StackSize, bool IsMapped = true);
public record GameInventoryDelta(string ItemId, string DisplayName, int QuantityDelta);
public enum ModXpRelevance { Neutral, XpDirect, Danger }

public static class ModXpClassification
{
    private static readonly HashSet<string> XpDirectMods = new(StringComparer.Ordinal)
    {
        "PackSize", "RareMonsters", "MagicMonsters", "ExperienceGained",
        "MonsterLevelOfArea",
        "MapBossExperience", "TempleMonsterExperience",
        "FaridunMonsterPacks", "AdditionalMonsterPacks", "CleansedMonsterPacks", "TranscendedMonsterPacks", "BeastMonsterPacks", "MonsterPacks", "AbyssCount", "AdditionalAbyss", "AdditionalAbyssPit",
        "AbyssRareMonsters", "AbyssMonsterSpawnAmount", "AbyssPitMagicMonsterChance", "AbyssCrackMagicMonsterChance", "DuplicateRareMonsters", "AdditionalStrongbox",
        "DeliriumMirror", "DeliriumDifficulty", "DeliriumFogNeverDissipates", "DeliriumDemonRareMonsterExperience", "DeliriumFracturingMirrors",
        "DeliriumUniqueBossChance", "DeliriumMirrorTimerPauseSeconds", "SimulacrumSplinters",
        "RogueExileChance", "StrongboxChance", "StrongboxOpenableTwiceChance",
        "StrongboxMagicMonsterPacksChance", "StrongboxRareMonsterPacksChance",
        "MagicPackSize", "ShrineChance", "ShrineMagicPacksChance",
        "EnlighteningShrineChance", "EnlighteningShrineEffect", "EssenceChance", "EssenceMinionMagicChance",
        "RandomExtraContentChance", "EcologicalShiftMonsterPacks",
        "BreachMonsterDensity", "BreachMagicMonsters", "BreachPresence",
        "BreachAdditionalRareMonsters", "BreachClaspedHands",
        "BreachClaspedHandsGuardedMagicPackChance",
        "SummoningCircleChance", "AdditionalSummoningCircle",
        "RitualAltars", "RitualMonstersMagicChance", "RitualMonstersRareChance", "RitualWildwoodPacks",
        "ExpeditionRunicMonsterMarkers", "ExpeditionRareMonsters",
        "AdditionalUnchainedBeast",
        "MonsterEffectiveness",
        "AreaCorrupted", "Irradiated", "PowerfulMapBoss",
    };

    private static readonly HashSet<string> DangerMods = new(StringComparer.Ordinal)
    {
        "MonsterLife", "MonsterDamage", "MonstersMoreLife", "MaxPlayerResistances",
        "MonstersMoreDamage",
        "MonsterElementalResistances", "MonsterSpeed",
        "ExtraColdDamage", "ExtraLightningDamage", "ExtraFireDamage", "ExtraChaosDamage",
        "MonsterPoisonOnHit", "MonstersEvasive", "MonstersArmoured",
        "CooldownRecoveryRate", "MonsterAdditionalProjectiles",
        "ChargesStealing", "FlaskCharges", "MonsterExtraEnergyShield",
        "MonsterCritChance", "MonsterCritDamage", "MonsterAccuracy", "MonsterCurseEffectReduction",
        "MonsterFreezeBuildup", "MonsterFlammability", "MonsterShockChance", "MonsterStunBuildup",
        "MonsterBleedingOnHit",
        "MonsterReducedCritDamage", "PlayerLessRecovery", "MonsterElementalPenetration",
        "MonsterBreakArmour", "MonsterStunThreshold", "MonsterAilmentThreshold",
        "MapBossAdditionalModifier",
        "ShockedGround", "ChilledGround",
        "CurseEnfeeble", "CurseElementalWeakness", "CurseTemporalChains",
        "CorruptionAmalgamationsStrongVarieties",
        "CorruptionAmalgamationsScaleWithCoalesces",
        "NaturalRareMonstersExtraAbyssalModifier",
        "BreachMonsterDamageTaken",
        "BreachHandsInflictWakingNightmare",
        "DeliriumMirrorDifficultyScalingDoubled",
        "DeliriumMagicMonsterAdditionalModifierChance",
        "DeliriumBossLife",
    };

    public static ModXpRelevance Classify(string modName)
    {
        if (XpDirectMods.Contains(modName)) return ModXpRelevance.XpDirect;
        if (DangerMods.Contains(modName)) return ModXpRelevance.Danger;
        return ModXpRelevance.Neutral;
    }
}

public record GameMapMod(string ModName, string ModGroup, int StatId = 0, int Value = 0, ModXpRelevance XpRelevance = ModXpRelevance.Neutral);

public interface IGameMemoryReader : IDisposable
{
    bool IsConnected { get; }
    GameXpReading? ReadXpData();
    GameAreaData? ReadAreaData();
    GameMapCompletionReading? ReadMapCompletion();
    IReadOnlyList<GameMapMod>? ReadMapMods();
    IReadOnlyList<GameInventoryItem>? ReadCachedInventoryItems();
    IReadOnlyList<GameInventoryItem>? ReadInventoryItems();
    Task<bool> TryConnectAsync();
    void Disconnect();
    void InvalidatePlayerCache();
}
