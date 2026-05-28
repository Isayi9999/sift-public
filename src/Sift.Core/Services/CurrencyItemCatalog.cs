using Sift.Core.Interfaces;

namespace Sift.Core.Services;

public static class CurrencyItemCatalog
{
    private static readonly string[] CandidatePrefixes =
    [
        "Currency",
        "Omen",
        "omen_",
        "DistilledEmotion",
        "AbyssalBenchTicket",
        "ExpeditionVendorCurrencyFaction",
        "Rune",
        "rune_",
        "SoulCore",
        "soul_core"
    ];

    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["CurrencyUpgradeToMagic"] = "Orb of Transmutation",
        ["CurrencyUpgradeToMagic2"] = "Greater Orb of Transmutation",
        ["CurrencyUpgradeToMagic3"] = "Perfect Orb of Transmutation",

        ["CurrencyAddModToMagic"] = "Orb of Augmentation",
        ["CurrencyAddModToMagic2"] = "Greater Orb of Augmentation",
        ["CurrencyAddModToMagic3"] = "Perfect Orb of Augmentation",

        ["CurrencyUpgradeMagicToRare"] = "Regal Orb",
        ["CurrencyUpgradeMagicToRare2"] = "Greater Regal Orb",
        ["CurrencyUpgradeMagicToRare3"] = "Perfect Regal Orb",
        ["CurrencyUpgradeMagicToRare3_"] = "Perfect Regal Orb",
        ["CurrencyUpgradeMagicToRareShard"] = "Regal Shard",

        ["CurrencyAddModToRare"] = "Exalted Orb",
        ["CurrencyAddModToRare2"] = "Greater Exalted Orb",
        ["CurrencyAddModToRare3"] = "Perfect Exalted Orb",

        ["CurrencyRerollRare"] = "Chaos Orb",
        ["CurrencyRerollRare2"] = "Greater Chaos Orb",
        ["CurrencyRerollRare3"] = "Perfect Chaos Orb",

        ["CurrencyUpgradeToRare"] = "Orb of Alchemy",
        ["CurrencyUpgradeToMagicShard"] = "Transmutation Shard",
        ["CurrencyCorrupt"] = "Vaal Orb",
        ["CurrencyRemoveMod"] = "Orb of Annulment",
        ["CurrencyFractureRare"] = "Fracturing Orb",
        ["CurrencyUpgradeRandomly"] = "Orb of Chance",
        ["CurrencyModValues"] = "Divine Orb",
        ["CurrencyDuplicate"] = "Mirror of Kalandra",
        ["CurrencyHinekorasLock"] = "Hinekora's Lock",
        ["CurrencyWeaponQuality"] = "Blacksmith's Whetstone",
        ["CurrencyMagicQuality"] = "Arcanist's Etcher",
        ["CurrencyArmourQuality"] = "Armourer's Scrap",
        ["CurrencyGemQuality"] = "Gemcutter's Prism",
        ["CurrencyRerollSocketNumbers3"] = "Lesser Jeweller's Orb",
        ["CurrencyRerollSocketNumbers4"] = "Greater Jeweller's Orb",
        ["CurrencyRerollSocketNumbers5"] = "Perfect Jeweller's Orb",
        ["CurrencyAddSkillGemSocket3"] = "Lesser Jeweller's Orb",
        ["CurrencyAddSkillGemSocket4"] = "Greater Jeweller's Orb",
        ["CurrencyAddSkillGemSocket5"] = "Perfect Jeweller's Orb",
        ["CurrencyAddEquipmentSocket"] = "Artificer's Orb",
        ["CurrencyAddEquipmentSocketShard"] = "Artificer's Shard",
        ["CurrencyIdentification"] = "Scroll of Wisdom",
        ["CurrencyAfflictionShard"] = "Simulacrum Splinter",
        ["CurrencyBreachShard"] = "Breach Splinter",
        ["CurrencyBreachShard_"] = "Simulacrum Splinter",
        ["CurrencyBreachShard__"] = "Breach Splinter",
        ["CurrencyRitualShard"] = "Petition Splinter",
        ["CurrencyRitualSplinter"] = "Petition Splinter",
        ["CurrencyRitualSplinter_"] = "Petition Splinter",
        ["CurrencyExpeditionShard"] = "Runic Splinter",
        ["CurrencyRefreshExpedition"] = "Exotic Coinage",
        ["CurrencyUpgradeRandomlyShard"] = "Chance Shard",
        ["CurrencyFlaskQuality"] = "Glassblower's Bauble",
        ["CurrencyRhoaFeather"] = "Albino Rhoa Feather",
        ["GoldCoin"] = "Gold",

        ["ExpeditionVendorCurrencyFaction1"] = "Broken Circle Artifact",
        ["ExpeditionVendorCurrencyFaction2"] = "Black Scythe Artifact",
        ["ExpeditionVendorCurrencyFaction3"] = "Order Artifact",
        ["ExpeditionVendorCurrencyFaction4"] = "Sun Artifact",

        ["AbyssalBenchTicketWeaponLow"] = "Gnawed Jawbone",
        ["AbyssalBenchTicketWeapon"] = "Preserved Jawbone",
        ["AbyssalBenchTicketWeaponHigh"] = "Ancient Jawbone",
        ["AbyssalBenchTicketArmourLow"] = "Gnawed Rib",
        ["AbyssalBenchTicketArmour"] = "Preserved Rib",
        ["AbyssalBenchTicketArmourHigh"] = "Ancient Rib",
        ["AbyssalBenchTicketJewelleryLow"] = "Gnawed Collarbone",
        ["AbyssalBenchTicketJewellery"] = "Preserved Collarbone",
        ["AbyssalBenchTicketJewelleryHigh"] = "Ancient Collarbone",
        ["AbyssalBenchTicketJewel"] = "Preserved Cranium",
        ["AbyssalBenchTicketWaystone"] = "Preserved Vertebrae",

        ["RuneFireLesser"] = "Lesser Desert Rune",
        ["RuneFire"] = "Desert Rune",
        ["RuneFireGreater"] = "Greater Desert Rune",
        ["RuneColdLesser"] = "Lesser Glacial Rune",
        ["RuneCold"] = "Glacial Rune",
        ["RuneColdGreater"] = "Greater Glacial Rune",
        ["RuneLightningLesser"] = "Lesser Storm Rune",
        ["RuneLightning"] = "Storm Rune",
        ["RuneLightningGreater"] = "Greater Storm Rune",
        ["RuneEnhanceLesser"] = "Lesser Iron Rune",
        ["RuneEnhance"] = "Iron Rune",
        ["RuneEnhanceGreater"] = "Greater Iron Rune",
        ["RuneLifeLesser"] = "Lesser Body Rune",
        ["RuneLife"] = "Body Rune",
        ["RuneLifeGreater"] = "Greater Body Rune",
        ["RuneManaLesser"] = "Lesser Mind Rune",
        ["RuneMana"] = "Mind Rune",
        ["RuneManaGreater"] = "Greater Mind Rune",
        ["RuneLifeRecoveryLesser"] = "Lesser Rebirth Rune",
        ["RuneLifeRecovery"] = "Rebirth Rune",
        ["RuneLifeRecoveryGreater"] = "Greater Rebirth Rune",
        ["RuneManaRecoveryLesser"] = "Lesser Inspiration Rune",
        ["RuneManaRecovery"] = "Inspiration Rune",
        ["RuneManaRecoveryGreater"] = "Greater Inspiration Rune",
        ["RuneStunLesser"] = "Lesser Stone Rune",
        ["RuneStun"] = "Stone Rune",
        ["RuneStunGreater"] = "Greater Stone Rune",
        ["RuneAccuracyLesser"] = "Lesser Vision Rune",
        ["RuneAccuracy"] = "Vision Rune",
        ["RuneAccuracyGreater"] = "Greater Vision Rune",
        ["RuneStrengthLesser"] = "Lesser Robust Rune",
        ["RuneStrength"] = "Robust Rune",
        ["RuneStrengthGreater"] = "Greater Robust Rune",
        ["RuneDexterityLesser"] = "Lesser Adept Rune",
        ["RuneDexterity"] = "Adept Rune",
        ["RuneDexterityGreater"] = "Greater Adept Rune",
        ["RuneIntelligenceLesser"] = "Lesser Resolve Rune",
        ["RuneIntelligence"] = "Resolve Rune",
        ["RuneIntelligenceGreater"] = "Greater Resolve Rune",
        ["RunePhysicalLesser"] = "Lesser Tempered Rune",
        ["RunePhysical"] = "Tempered Rune",
        ["RunePhysicalGreater"] = "Greater Tempered Rune",
        ["RuneSpecial1"] = "Greater Rune of Leadership",
        ["RuneSpecial2"] = "Greater Rune of Tithing",
        ["RuneSpecial3"] = "Greater Rune of Alacrity",
        ["RuneSpecial4"] = "Greater Rune of Nobility",
        ["RuneSpecial5"] = "Hedgewitch Assandra's Rune of Wisdom",
        ["RuneSpecial6"] = "Saqawal's Rune of the Sky",
        ["RuneSpecial7"] = "Fenumus' Rune of Agony",
        ["RuneSpecial8"] = "Farrul's Rune of Grace",
        ["RuneSpecial9"] = "Farrul's Rune of the Chase",
        ["RuneSpecial10"] = "Craiceann's Rune of Warding",
        ["RuneSpecial11"] = "Saqawal's Rune of Memory",
        ["RuneSpecial12"] = "Saqawal's Rune of Erosion",
        ["RuneSpecial13"] = "Farrul's Rune of the Hunt",
        ["RuneSpecial14"] = "Craiceann's Rune of Recovery",
        ["RuneSpecial15"] = "Courtesan Mannan's Rune of Cruelty",
        ["RuneSpecial16"] = "Thane Grannell's Rune of Mastery",
        ["RuneSpecial17"] = "Fenumus' Rune of Spinning",
        ["RuneSpecial18"] = "Countess Seske's Rune of Archery",
        ["RuneSpecial19"] = "Thane Girt's Rune of Wildness",
        ["RuneSpecial20"] = "Fenumus' Rune of Draining",
        ["RuneSpecial21"] = "Thane Myrk's Rune of Summer",
        ["RuneSpecial22"] = "Lady Hestra's Rune of Winter",
        ["RuneSpecial23"] = "Thane Leld's Rune of Spring",
        ["RuneSpecial24"] = "The Greatwolf's Rune of Claws",
        ["RuneSpecial25"] = "The Greatwolf's Rune of Willpower",

        ["SoulCoreStrength"] = "Soul Core of Atmohua",
        ["SoulCoreLight"] = "Soul Core of Azcapa",
        ["SoulCoreDexterity"] = "Soul Core of Cholotl",
        ["SoulCoreEnlighten"] = "Soul Core of Citaqualotl",
        ["SoulCoreMaxLife"] = "Soul Core of Jiquani",
        ["SoulCoreBleed"] = "Soul Core of Opiloti",
        ["SoulCoreIgnite"] = "Soul Core of Puhuarte",
        ["SoulCoreSpeed"] = "Soul Core of Quipolatl",
        ["SoulCoreChaos"] = "Soul Core of Tacati",
        ["SoulCoreCrit"] = "Soul Core of Ticaba",
        ["SoulCoreElemental"] = "Soul Core of Topotante",
        ["SoulCoreFreeze"] = "Soul Core of Tzamoto",
        ["SoulCoreShock"] = "Soul Core of Xopec",
        ["SoulCoreMaxMana"] = "Soul Core of Zalatl",
        ["SoulCoreIntelligence"] = "Soul Core of Zantipi",
        ["SoulCoreSpecial1"] = "Hayoxi's Soul Core of Heatproofing",
        ["SoulCoreSpecial2"] = "Zalatl's Soul Core of Insulation",
        ["SoulCoreSpecial3"] = "Topotante's Soul Core of Dampening",
        ["SoulCoreSpecial4"] = "Atmohua's Soul Core of Retreat",
        ["SoulCoreSpecial5"] = "Quipolatl's Soul Core of Flow",
        ["SoulCoreSpecial6"] = "Tzamoto's Soul Core of Ferocity",
        ["SoulCoreSpecial7"] = "Uromoti's Soul Core of Attenuation",
        ["SoulCoreSpecial8"] = "Opiloti's Soul Core of Assault",
        ["SoulCoreSpecial9"] = "Guatelitzi's Soul Core of Endurance",
        ["SoulCoreSpecial10"] = "Xopec's Soul Core of Power",
        ["SoulCoreSpecial11"] = "Estazunti's Soul Core of Convalescence",
        ["SoulCoreSpecial12"] = "Tacati's Soul Core of Affliction",
        ["SoulCoreSpecial13"] = "Cholotl's Soul Core of War",
        ["SoulCoreSpecial14"] = "Citaqualotl's Soul Core of Foulness",
        ["SoulCoreSpecial15"] = "Xipocado's Soul Core of Dominion",
        ["TalismanBear"] = "Bear Idol",
        ["TalismanBoar"] = "Boar Idol",
        ["TalismanCat"] = "Cat Idol",
        ["TalismanFox"] = "Fox Idol",
        ["TalismanMonkey"] = "Primate Idol",
        ["TalismanOwl"] = "Owl Idol",
        ["TalismanOx"] = "Ox Idol",
        ["TalismanRabbit"] = "Rabbit Idol",
        ["TalismanSnake"] = "Snake Idol",
        ["TalismanStag"] = "Stag Idol",
        ["TalismanWolf"] = "Wolf Idol",
        ["TalismanSpecial1"] = "Idol of Sirrius",
        ["TalismanSpecial2"] = "Idol of Thruldana",
        ["TalismanSpecial3"] = "Idol of Grold",
        ["TalismanSpecial4"] = "Idol of Eeshta",
        ["TalismanSpecial5"] = "Idol of Egrin",
        ["TalismanSpecial6"] = "Idol of Maxarius",
        ["TalismanSpecial7"] = "Idol of Ralakesh",
        ["AmanamusGaze"] = "Amanamu's Gaze",
        ["KurgalsGaze"] = "Kurgal's Gaze",
        ["TecrodsGaze"] = "Tecrod's Gaze",
        ["UlamansGaze"] = "Ulaman's Gaze",
        ["ThesisOfBlood"] = "Guatelitzi's Thesis",
        ["ThesisOfExperiments"] = "Quipolatl's Thesis",
        ["ThesisOfSacrifice"] = "Citaqualotl's Thesis",
        ["ThesisOfSouls"] = "Jiquani's Thesis",

        ["CurrencyJewelleryQualityLife"] = "Flesh Catalyst",
        ["CurrencyJewelleryQualityMana"] = "Neural Catalyst",
        ["CurrencyJewelleryQualityDefences"] = "Carapace Catalyst",
        ["CurrencyJewelleryQualityPhysical"] = "Uul-Netol's Catalyst",
        ["CurrencyJewelleryQualityFire"] = "Xoph's Catalyst",
        ["CurrencyJewelleryQualityCold"] = "Tul's Catalyst",
        ["CurrencyJewelleryQualityLightning"] = "Esh's Catalyst",
        ["CurrencyJewelleryQualityChaos"] = "Chayula's Catalyst",
        ["CurrencyJewelleryQualityAttack"] = "Reaver Catalyst",
        ["CurrencyJewelleryQualityCaster"] = "Sibilant Catalyst",
        ["CurrencyJewelleryQualitySpeed"] = "Skittering Catalyst",
        ["CurrencyJewelleryQualityAttribute"] = "Adaptive Catalyst",

        ["CurrencyIncursionDoubleCorrupt"] = "Architect's Orb",
        ["CurrencyIncursionDoubleCorruptGem"] = "Crystallised Corruption",
        ["CurrencyIncursionDoubleCorruptGem__"] = "Crystallised Corruption",
        ["CurrencyIncursionModifySoulCore"] = "Core Destabiliser",
        ["CurrencyIncursionCorruptTablet"] = "Ancient Infuser",
        ["CurrencyIncursionMutateUnique"] = "Vaal Cultivation Orb",
        ["CurrencyIncursionExtractAllSocketablesCurrency"] = "Orb of Extraction",
        ["CurrencyIncursionWeaponOrArmourQualityHigh"] = "Vaal Infuser",

        ["CurrencyLesserEssenceLife"] = "Lesser Essence of the Body",
        ["CurrencyEssenceLife"] = "Essence of the Body",
        ["CurrencyGreaterEssenceLife"] = "Greater Essence of the Body",
        ["CurrencyPerfectEssenceLife"] = "Perfect Essence of the Body",
        ["CurrencyLesserEssenceMana"] = "Lesser Essence of the Mind",
        ["CurrencyEssenceMana"] = "Essence of the Mind",
        ["CurrencyGreaterEssenceMana"] = "Greater Essence of the Mind",
        ["CurrencyPerfectEssenceMana"] = "Perfect Essence of the Mind",
        ["CurrencyLesserEssenceDefences"] = "Lesser Essence of Enhancement",
        ["CurrencyEssenceDefences"] = "Essence of Enhancement",
        ["CurrencyGreaterEssenceDefences"] = "Greater Essence of Enhancement",
        ["CurrencyPerfectEssenceDefences"] = "Perfect Essence of Enhancement",
        ["CurrencyLesserEssencePhysical"] = "Lesser Essence of Abrasion",
        ["CurrencyEssencePhysical"] = "Essence of Abrasion",
        ["CurrencyGreaterEssencePhysical"] = "Greater Essence of Abrasion",
        ["CurrencyPerfectEssencePhysical"] = "Perfect Essence of Abrasion",
        ["CurrencyLesserEssenceFire"] = "Lesser Essence of Flames",
        ["CurrencyEssenceFire"] = "Essence of Flames",
        ["CurrencyGreaterEssenceFire"] = "Greater Essence of Flames",
        ["CurrencyPerfectEssenceFire"] = "Perfect Essence of Flames",
        ["CurrencyLesserEssenceCold"] = "Lesser Essence of Ice",
        ["CurrencyEssenceCold"] = "Essence of Ice",
        ["CurrencyGreaterEssenceCold"] = "Greater Essence of Ice",
        ["CurrencyPerfectEssenceCold"] = "Perfect Essence of Ice",
        ["CurrencyLesserEssenceLightning"] = "Lesser Essence of Electricity",
        ["CurrencyEssenceLightning"] = "Essence of Electricity",
        ["CurrencyGreaterEssenceLightning"] = "Greater Essence of Electricity",
        ["CurrencyPerfectEssenceLightning"] = "Perfect Essence of Electricity",
        ["CurrencyLesserEssenceChaos"] = "Lesser Essence of Ruin",
        ["CurrencyEssenceChaos"] = "Essence of Ruin",
        ["CurrencyGreaterEssenceChaos"] = "Greater Essence of Ruin",
        ["CurrencyPerfectEssenceChaos"] = "Perfect Essence of Ruin",
        ["CurrencyLesserEssenceAttack"] = "Lesser Essence of Battle",
        ["CurrencyEssenceAttack"] = "Essence of Battle",
        ["CurrencyGreaterEssenceAttack"] = "Greater Essence of Battle",
        ["CurrencyPerfectEssenceAttack"] = "Perfect Essence of Battle",
        ["CurrencyLesserEssenceCaster"] = "Lesser Essence of Sorcery",
        ["CurrencyEssenceCaster"] = "Essence of Sorcery",
        ["CurrencyGreaterEssenceCaster"] = "Greater Essence of Sorcery",
        ["CurrencyPerfectEssenceCaster"] = "Perfect Essence of Sorcery",
        ["CurrencyLesserEssenceSpeed"] = "Lesser Essence of Haste",
        ["CurrencyEssenceSpeed"] = "Essence of Haste",
        ["CurrencyGreaterEssenceSpeed"] = "Greater Essence of Haste",
        ["CurrencyPerfectEssenceSpeed"] = "Perfect Essence of Haste",
        ["CurrencyLesserEssenceAttribute"] = "Lesser Essence of the Infinite",
        ["CurrencyEssenceAttribute"] = "Essence of the Infinite",
        ["CurrencyGreaterEssenceAttribute"] = "Greater Essence of the Infinite",
        ["CurrencyPerfectEssenceAttribute"] = "Perfect Essence of the Infinite",
        ["CurrencyLesserEssenceAlly"] = "Lesser Essence of Command",
        ["CurrencyEssenceAlly"] = "Essence of Command",
        ["CurrencyGreaterEssenceAlly"] = "Greater Essence of Command",
        ["CurrencyPerfectEssenceAlly"] = "Perfect Essence of Command",
        ["CurrencyLesserEssenceCritical"] = "Lesser Essence of Seeking",
        ["CurrencyEssenceCritical"] = "Essence of Seeking",
        ["CurrencyGreaterEssenceCritical"] = "Greater Essence of Seeking",
        ["CurrencyPerfectEssenceCritical"] = "Perfect Essence of Seeking",
        ["CurrencyLesserEssenceRarity"] = "Lesser Essence of Opulence",
        ["CurrencyEssenceRarity"] = "Essence of Opulence",
        ["CurrencyGreaterEssenceRarity"] = "Greater Essence of Opulence",
        ["CurrencyPerfectEssenceRarity"] = "Perfect Essence of Opulence",
        ["CurrencyLesserEssenceSpeedCaster"] = "Lesser Essence of Alacrity",
        ["CurrencyEssenceSpeedCaster"] = "Essence of Alacrity",
        ["CurrencyGreaterEssenceSpeedCaster"] = "Greater Essence of Alacrity",
        ["CurrencyPerfectEssenceSpeedCaster"] = "Perfect Essence of Alacrity",
        ["CurrencyLesserEssenceColdResist"] = "Lesser Essence of Thawing",
        ["CurrencyEssenceColdResist"] = "Essence of Thawing",
        ["CurrencyGreaterEssenceColdResist"] = "Greater Essence of Thawing",
        ["CurrencyPerfectEssenceColdResist"] = "Perfect Essence of Thawing",
        ["CurrencyLesserEssenceFireResist"] = "Lesser Essence of Insulation",
        ["CurrencyEssenceFireResist"] = "Essence of Insulation",
        ["CurrencyGreaterEssenceFireResist"] = "Greater Essence of Insulation",
        ["CurrencyPerfectEssenceFireResist"] = "Perfect Essence of Insulation",
        ["CurrencyLesserEssenceLightningResist"] = "Lesser Essence of Grounding",
        ["CurrencyEssenceLightningResist"] = "Essence of Grounding",
        ["CurrencyGreaterEssenceLightningResist"] = "Greater Essence of Grounding",
        ["CurrencyPerfectEssenceLightningResist"] = "Perfect Essence of Grounding",

        ["CurrencyCorruptedEssenceAbyss"] = "Essence of the Abyss",
        ["CurrencyCorruptedEssenceHysteria"] = "Essence of Hysteria",
        ["CurrencyCorruptedEssenceHysteria__"] = "Essence of Hysteria",
        ["CurrencyCorruptedEssenceDelirium"] = "Essence of Delirium",
        ["CurrencyCorruptedEssenceDelirium_"] = "Essence of Delirium",
        ["CurrencyCorruptedEssenceHorror"] = "Essence of Horror",
        ["CurrencyCorruptedEssenceHorror_"] = "Essence of Horror",
        ["CurrencyCorruptedEssenceInsanity"] = "Essence of Insanity",

        ["DistilledEmotion1"] = "Diluted Liquid Ire",
        ["DistilledEmotion2"] = "Diluted Liquid Guilt",
        ["DistilledEmotion3"] = "Diluted Liquid Greed",
        ["DistilledEmotion4"] = "Liquid Paranoia",
        ["DistilledEmotion5"] = "Liquid Envy",
        ["DistilledEmotion6"] = "Liquid Disgust",
        ["DistilledEmotion7"] = "Liquid Despair",
        ["DistilledEmotion8"] = "Concentrated Liquid Fear",
        ["DistilledEmotion9"] = "Concentrated Liquid Suffering",
        ["DistilledEmotion10"] = "Concentrated Liquid Isolation",
        ["CurrencyDistilledIre"] = "Diluted Liquid Ire",
        ["CurrencyDistilledGuilt"] = "Diluted Liquid Guilt",
        ["CurrencyDistilledGreed"] = "Diluted Liquid Greed",
        ["CurrencyDistilledGreed_"] = "Diluted Liquid Greed",
        ["CurrencyDistilledParanoia"] = "Liquid Paranoia",
        ["CurrencyDistilledEnvy"] = "Liquid Envy",
        ["CurrencyDistilledDisgust"] = "Liquid Disgust",
        ["CurrencyDistilledDespair"] = "Liquid Despair",
        ["CurrencyDistilledFear"] = "Concentrated Liquid Fear",
        ["CurrencyDistilledSuffering"] = "Concentrated Liquid Suffering",
        ["CurrencyDistilledIsolation"] = "Concentrated Liquid Isolation",

        ["CurrencyOmenOnExaltAddPrefixes"] = "Omen of Sinistral Exaltation",
        ["OmenOnExaltAddPrefixes"] = "Omen of Sinistral Exaltation",
        ["CurrencyOmenOnExaltAddSuffixes"] = "Omen of Dextral Exaltation",
        ["OmenOnExaltAddSuffixes"] = "Omen of Dextral Exaltation",
        ["CurrencyOmenOnExaltAddTwoMods"] = "Omen of Greater Exaltation",
        ["OmenOnExaltAddTwoMods"] = "Omen of Greater Exaltation",
        ["OmenOnExaltConsumeQuality"] = "Omen of Catalysing Exaltation",
        ["CurrencyOmenOnLowLifeFullyHeal"] = "Omen of Resurgence",
        ["OmenOnLowLifeFullyHeal"] = "Omen of Resurgence",
        ["CurrencyOmenOnLowLifeRecoverCharges"] = "Omen of Refreshment",
        ["OmenOnLowLifeRecoverCharges"] = "Omen of Refreshment",
        ["OmenSellVendorRandomise"] = "Omen of Bartering",
        ["OmenSellVendorRandomise_"] = "Omen of Bartering",
        ["OmenOnChanceAncientOrb"] = "Omen of the Ancients",
        ["OmenGambleNoGoldCost"] = "Omen of Gambling",
        ["OmenTormentedMonsterReleased"] = "Omen of the Hunt",
        ["OmenOnChaosMapMonsterRarity"] = "Omen of Chaotic Monsters",
        ["OmenOnChaosMapMonsterRarity__"] = "Omen of Chaotic Monsters",
        ["OmenOnChaosMapItemRarity"] = "Omen of Chaotic Rarity",
        ["OmenOnChaosMapPackSize"] = "Omen of Chaotic Quantity",
        ["OmenOnDivineRerollImplicits"] = "Omen of the Blessed",
        ["OmenRogueExileSummonsPartyMember"] = "Omen of Reinforcements",
        ["OmenOnAnnulRemoveAbyssMod"] = "Omen of Light",
        ["OmenOnAnnulRemoveAbyssMod_"] = "Omen of Light",
        ["OmenOnAbyssRerollOptions"] = "Omen of Abyssal Echoes",
        ["OmenOnAbyssRerollOptions_"] = "Omen of Abyssal Echoes",
        ["OmenOnAbyssAddPrefixes"] = "Omen of Sinistral Necromancy",
        ["OmenOnAbyssAddPrefixes_"] = "Omen of Sinistral Necromancy",
        ["OmenOnAbyssAddSuffixes"] = "Omen of Dextral Necromancy",
        ["OmenOnAbyssAddSuffixes_"] = "Omen of Dextral Necromancy",
        ["OmenOnAbyssVeilAllAndCorrupt"] = "Omen of Putrefaction",
        ["OmenOnAbyssGuarenteeLichTypeMod1"] = "Omen of the Sovereign",
        ["OmenOnAbyssGuarenteeLichTypeMod2"] = "Omen of the Liege",
        ["OmenOnAbyssGuarenteeLichTypeMod3"] = "Omen of the Blackblooded",
    };

    public static IReadOnlyDictionary<string, string> KnownNames => Names;

    public static bool TryGetName(string itemId, out string displayName)
    {
        if (Names.TryGetValue(itemId, out displayName!))
            return true;

        var normalized = NormalizeItemId(itemId);
        if (!string.Equals(normalized, itemId, StringComparison.Ordinal) &&
            Names.TryGetValue(normalized, out displayName!))
            return true;

        displayName = null!;
        return false;
    }

    public static string ResolveName(string itemId) =>
        TryGetName(itemId, out var name) ? name : itemId;

    public static bool IsMappedInventoryItemId(string itemId) =>
        TryGetName(itemId, out _);

    public static bool IsTrackedInventoryItemId(string itemId)
    {
        var normalized = NormalizeItemId(itemId);
        return Names.ContainsKey(normalized) ||
               normalized.StartsWith("Currency", StringComparison.Ordinal) ||
               normalized.StartsWith("Omen", StringComparison.Ordinal) ||
               normalized.StartsWith("omen_", StringComparison.Ordinal);
    }

    public static bool IsCandidateInventoryItemId(string itemId)
    {
        var normalized = NormalizeItemId(itemId);
        return Names.ContainsKey(normalized) ||
               CandidatePrefixes.Any(prefix => normalized.StartsWith(prefix, StringComparison.Ordinal));
    }

    public static string NormalizeItemId(string itemId)
    {
        var normalized = itemId;
        while (normalized.EndsWith('_') && !Names.ContainsKey(normalized))
            normalized = normalized[..^1];
        return normalized;
    }
}

public static class InventorySnapshotDiffer
{
    public static IReadOnlyList<GameInventoryDelta> Diff(
        IReadOnlyList<GameInventoryItem>? entry,
        IReadOnlyList<GameInventoryItem>? exit)
    {
        if (entry is null || exit is null)
            return [];

        var before = SumById(entry);
        var after = SumById(exit);

        return before.Keys
            .Concat(after.Keys)
            .Distinct(StringComparer.Ordinal)
            .Select(id =>
            {
                var delta = after.GetValueOrDefault(id) - before.GetValueOrDefault(id);
                return delta == 0 ? null : new GameInventoryDelta(id, ResolveName(id), delta);
            })
            .Where(delta => delta is not null)
            .OrderByDescending(delta => delta!.QuantityDelta)
            .ThenBy(delta => delta!.DisplayName, StringComparer.Ordinal)
            .ToList()!;
    }

    private static Dictionary<string, int> SumById(IReadOnlyList<GameInventoryItem> items)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in items)
            result[item.ItemId] = result.GetValueOrDefault(item.ItemId) + item.StackSize;
        return result;
    }

    private static string ResolveName(string itemId) => CurrencyItemCatalog.ResolveName(itemId);
}
