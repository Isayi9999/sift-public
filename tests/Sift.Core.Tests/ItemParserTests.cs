using Sift.Core.Models;
using Sift.Core.Parsing;
using Xunit;

namespace Sift.Core.Tests;

public class ItemParserTests
{
    private readonly ItemParser _parser = new();

    [Fact]
    public void Parse_RareBodyArmour_ParsesCorrectly()
    {
        var text = """
            Item Class: Body Armours
            Rarity: Rare
            Tempest Shell
            Runic Vestment
            --------
            Quality: +20%
            Armour: 312
            Energy Shield: 85
            --------
            Requirements:
            Level: 62
            --------
            Item Level: 75
            --------
            +45 to maximum Life
            +32% to Fire Resistance
            +28% to Cold Resistance
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Equal("Tempest Shell", item.Name);
        Assert.Equal("Runic Vestment", item.TypeLine);
        Assert.Equal(ItemRarity.Rare, item.Rarity);
        Assert.Equal("Body Armours", item.ItemClass);
        Assert.Equal(75, item.ItemLevel);
        Assert.Equal(20, item.Quality);
        Assert.Equal(312, item.Armour);
        Assert.Equal(85, item.EnergyShield);
        Assert.Equal(62, item.RequiredLevel);
        Assert.False(item.IsCorrupted);
        Assert.True(item.IsIdentified);
        Assert.Equal(3, item.ExplicitMods.Count);
        Assert.Contains("+45 to maximum Life", item.ExplicitMods);
    }

    [Fact]
    public void Parse_UniqueItem_ParsesCorrectly()
    {
        var text = """
            Item Class: Body Armours
            Rarity: Unique
            Kaom's Heart
            Glorious Plate
            --------
            Armour: 553
            --------
            Requirements:
            Level: 68
            --------
            Item Level: 80
            --------
            +500 to maximum Life
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Equal("Kaom's Heart", item.Name);
        Assert.Equal("Glorious Plate", item.TypeLine);
        Assert.Equal(ItemRarity.Unique, item.Rarity);
        Assert.Equal(553, item.Armour);
    }

    [Fact]
    public void Parse_CorruptedUniqueItem_KeepsRuneAndMutatedMods()
    {
        var text = """
            Item Class: Gloves
            Rarity: Unique
            Plaguefinger
            Gauze Wraps
            --------
            Quality: +20% (augmented)
            Evasion Rating: 14 (augmented)
            Energy Shield: 11 (augmented)
            --------
            Requires: Level 50
            --------
            Sockets: S S
            --------
            Item Level: 82
            --------
            8% increased Attack Speed (rune)
            20% increased Magnitude of Damaging Ailments you inflict (rune)
            --------
            47% increased Evasion and Energy Shield
            6% increased Attack Speed
            All Damage from Hits Contributes to Poison Magnitude
            10% increased Magnitude of Poison you inflict (mutated)
            --------
            Ulcers, scabs, and pocks, the third army makes its claim.
            --------
            Corrupted
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Equal(ItemRarity.Unique, item.Rarity);
        Assert.True(item.IsCorrupted);
        Assert.Equal(82, item.ItemLevel);
        Assert.Contains("20% increased Magnitude of Damaging Ailments you inflict (rune)", item.ExplicitMods);
        Assert.Contains("10% increased Magnitude of Poison you inflict (mutated)", item.ExplicitMods);
        Assert.DoesNotContain("Ulcers, scabs, and pocks, the third army makes its claim.", item.ExplicitMods);
    }

    [Fact]
    public void Parse_UniqueItem_RemovesTrailingFlavourLinesInSameSection()
    {
        var text = """
            Item Class: Body Armours
            Rarity: Unique
            Hyrri's Ire
            Zodiac Leather
            --------
            Quality: +20%
            Evasion Rating: 1215
            --------
            Requirements:
            Level: 65
            --------
            Item Level: 82
            --------
            Evasion Rating is doubled if you have not been Hit Recently
            Hyrri loosed a barrage of arrows,
            tipped with a poisoned hatred
            only oppression can ferment.
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Single(item.ExplicitMods);
        Assert.Contains("Evasion Rating is doubled if you have not been Hit Recently", item.ExplicitMods);
        Assert.DoesNotContain("Hyrri loosed a barrage of arrows,", item.ExplicitMods);
        Assert.DoesNotContain("tipped with a poisoned hatred", item.ExplicitMods);
        Assert.DoesNotContain("only oppression can ferment.", item.ExplicitMods);
    }

    [Fact]
    public void Parse_CorruptedItem_SetsCorruptedFlag()
    {
        var text = """
            Item Class: Amulets
            Rarity: Rare
            Havoc Choker
            Jade Amulet
            --------
            Requirements:
            Level: 48
            --------
            Item Level: 72
            --------
            +15% to all Elemental Resistances
            --------
            +30 to Dexterity
            +55 to maximum Life
            --------
            Corrupted
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.True(item.IsCorrupted);
    }

    [Fact]
    public void Parse_UnidentifiedItem_SetsUnidentifiedFlag()
    {
        var text = """
            Item Class: Body Armours
            Rarity: Rare
            Runic Vestment
            Runic Vestment
            --------
            Armour: 200
            --------
            Item Level: 70
            --------
            Unidentified
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.False(item.IsIdentified);
    }

    [Fact]
    public void Parse_NullInput_ReturnsNull()
    {
        Assert.Null(_parser.Parse(null!));
    }

    [Fact]
    public void Parse_EmptyInput_ReturnsNull()
    {
        Assert.Null(_parser.Parse(""));
        Assert.Null(_parser.Parse("   "));
    }

    [Fact]
    public void Parse_NonItemText_ReturnsNull()
    {
        Assert.Null(_parser.Parse("just some random text"));
        Assert.Null(_parser.Parse("Hello world\nThis is not an item"));
    }

    [Fact]
    public void Parse_Jewellery_NoDefenseProps()
    {
        var text = """
            Item Class: Rings
            Rarity: Rare
            Doom Knot
            Ruby Ring
            --------
            Requirements:
            Level: 45
            --------
            Item Level: 68
            --------
            +20 to Strength
            +35 to maximum Life
            +25% to Fire Resistance
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Equal("Rings", item.ItemClass);
        Assert.Null(item.Armour);
        Assert.Null(item.Evasion);
        Assert.Null(item.EnergyShield);
        Assert.Equal(3, item.ExplicitMods.Count);
    }

    [Fact]
    public void Parse_ImplicitAndExplicitMods_SeparatedCorrectly()
    {
        var text = """
            Item Class: Amulets
            Rarity: Rare
            Havoc Choker
            Jade Amulet
            --------
            Requirements:
            Level: 48
            --------
            +15% to all Elemental Resistances
            --------
            Item Level: 72
            --------
            +30 to Dexterity
            +55 to maximum Life
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Single(item.ImplicitMods);
        Assert.Equal("+15% to all Elemental Resistances", item.ImplicitMods[0]);
        Assert.Equal(2, item.ExplicitMods.Count);
        Assert.Contains("+30 to Dexterity", item.ExplicitMods);
        Assert.Contains("+55 to maximum Life", item.ExplicitMods);
    }

    [Fact]
    public void Parse_QualityExtraction_ParsesPercentValue()
    {
        var text = """
            Item Class: Body Armours
            Rarity: Normal
            Simple Robe
            Simple Robe
            --------
            Quality: +15%
            Armour: 50
            --------
            Item Level: 10
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Equal(15, item.Quality);
    }

    [Fact]
    public void Parse_AdvancedCopyFormat_StripsModifierMetadataAndTagsTypedMods()
    {
        var text = """
            Item Class: Crossbows
            Rarity: Rare
            Glyph Core
            Cannonade Crossbow
            --------
            Quality: +20% (augmented)
            Physical Damage: 28-108 (augmented)
            Elemental Damage: 73-94 (cold), 6-190 (lightning)
            Critical Hit Chance: 5.00%
            Attacks per Second: 1.80 (augmented)
            Reload Time: 0.69 (augmented)
            --------
            Requires: Level 59, 58 Str, 58 Dex
            --------
            Sockets: S S 
            --------
            Item Level: 66
            --------
            Adds 2 to 60 Lightning Damage (rune)
            --------
            { Implicit Modifier }
            Grenade Skills Fire an additional Projectile
            --------
            { Prefix Modifier "Shocking" (Tier: 4) — Damage, Elemental, Lightning, Attack }
            Adds 4(1-8) to 130(128-162) Lightning Damage
            { Prefix Modifier "Polar" (Tier: 3) — Damage, Elemental, Cold, Attack }
            Adds 73(60-80) to 94(92-121) Cold Damage
            { Desecrated Prefix Modifier "Amanamu's" (Tier: 1) — Damage }
            117(101-121)% increased Grenade Damage
            29(20-30)% increased Grenade Duration
            { Suffix Modifier "of the Goliath" (Tier: 3) — Attribute }
            +25(25-27) to Strength
            { Suffix Modifier "of the Drought" (Tier: 2) — Mana, Physical, Attack }
            Leeches 7.39(7-7.9)% of Physical Damage as Mana
            { Suffix Modifier "of Ease" (Tier: 4) — Attack, Speed }
            9(8-10)% increased Attack Speed
            """;

        var item = _parser.Parse(text);

        Assert.NotNull(item);
        Assert.Equal("Crossbows", item.ItemClass);
        Assert.Equal(ItemRarity.Rare, item.Rarity);
        Assert.Equal("Glyph Core", item.Name);
        Assert.Equal("Cannonade Crossbow", item.TypeLine);
        Assert.Equal(66, item.ItemLevel);
        Assert.Equal(59, item.RequiredLevel);
        Assert.Equal(2, item.Sockets);
        Assert.Equal(20, item.Quality);
        Assert.Contains("Grenade Skills Fire an additional Projectile (implicit)", item.ImplicitMods);
        Assert.Contains("Adds 2 to 60 Lightning Damage (rune)", item.ExplicitMods);
        Assert.Contains("Adds 4(1-8) to 130(128-162) Lightning Damage", item.ExplicitMods);
        Assert.Contains("Adds 73(60-80) to 94(92-121) Cold Damage", item.ExplicitMods);
        Assert.Contains("117(101-121)% increased Grenade Damage (desecrated)", item.ExplicitMods);
        Assert.Contains("29(20-30)% increased Grenade Duration (desecrated)", item.ExplicitMods);
        Assert.Contains("+25(25-27) to Strength", item.ExplicitMods);
        Assert.Contains("Leeches 7.39(7-7.9)% of Physical Damage as Mana", item.ExplicitMods);
        Assert.Contains("9(8-10)% increased Attack Speed", item.ExplicitMods);
        Assert.DoesNotContain(item.ImplicitMods.Concat(item.ExplicitMods), mod => mod.StartsWith('{'));
    }
}
