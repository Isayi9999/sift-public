using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Parsing;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CraftingItemAnalyzerTests
{
    private readonly ItemParser _parser = new();

    [Fact]
    public void AnalyzeItem_RareAmulet_DetectsAllExplicitMods()
    {
        var data = new StubDataService();
        data.Base = new CraftingBaseItem
        {
            Id = "Metadata/Items/Amulets/Amulet9",
            Name = "Amber Amulet",
            ItemClass = "Amulet",
            Tags = ["amulet", "jewellery", "default"],
        };

        data.PrefixPool =
        [
            new ModDefinition
            {
                ModId = "SpellDamage7", Name = "Wizard's", SlotType = ModSlotType.Prefix,
                Group = "SpellDamage", RequiredLevel = 56, Tier = 3,
                Text = "(24-28)% increased Spell Damage",
                Stats = [new StatRange("spell_damage_+%", 24, 28)],
            },
            new ModDefinition
            {
                ModId = "Spirit5", Name = "of Focus", SlotType = ModSlotType.Prefix,
                Group = "Spirit", RequiredLevel = 55, Tier = 3,
                Text = "+(33-39) to Spirit",
                Stats = [new StatRange("additional_spirit", 33, 39)],
            },
            new ModDefinition
            {
                ModId = "GemLevel1", Name = "of Spells", SlotType = ModSlotType.Prefix,
                Group = "GemLevel", RequiredLevel = 50, Tier = 1,
                Text = "+3 to Level of all Spell Skills",
                Stats = [new StatRange("gem_level_+_all_spell", 3, 3)],
            },
        ];
        data.SuffixPool =
        [
            new ModDefinition
            {
                ModId = "Accuracy6", Name = "of Precision", SlotType = ModSlotType.Suffix,
                Group = "Accuracy", RequiredLevel = 56, Tier = 3,
                Text = "+(271-320) to [Accuracy|Accuracy Rating]",
                Stats = [new StatRange("accuracy_rating", 271, 320)],
            },
            new ModDefinition
            {
                ModId = "CastSpeed5", Name = "of Casting", SlotType = ModSlotType.Suffix,
                Group = "CastSpeed", RequiredLevel = 56, Tier = 3,
                Text = "(24-27)% increased Cast Speed",
                Stats = [new StatRange("cast_speed_+%", 24, 27)],
            },
            new ModDefinition
            {
                ModId = "ManaOnKill3", Name = "of Restoration", SlotType = ModSlotType.Suffix,
                Group = "ManaOnKill", RequiredLevel = 50, Tier = 2,
                Text = "Recover (1-2)% of maximum Mana on Kill",
                Stats = [new StatRange("mana_on_kill_%", 1, 2)],
            },
        ];

        var analyzer = new CraftingItemAnalyzer(_parser, data);
        var itemText = """
            Item Class: Amulets
            Rarity: Rare
            Vortex Medallion
            Amber Amulet
            --------
            Quality (Caster Modifiers): +20% (augmented)
            --------
            Requires: Level 60
            --------
            Item Level: 80
            --------
            Allocates Aspiring Genius (enchant)
            --------
            +8 to Strength (implicit)
            --------
            26% increased Spell Damage
            +296 to Accuracy Rating
            +37 to Spirit
            +3 to Level of all Spell Skills
            26% increased Cast Speed
            Recover 2% of maximum Mana on Kill (desecrated)
            --------
            Sanctified
            """;

        var result = analyzer.AnalyzeItem(itemText);

        Assert.NotNull(result);
        Assert.Equal("Amber Amulet", result.BaseName);
        Assert.Equal(80, result.ItemLevel);

        var allMods = result.Prefixes.Count + result.Suffixes.Count;
        Assert.Equal(6, allMods);

        Assert.Equal(3, result.Prefixes.Count);
        Assert.Contains(result.Prefixes, m => m.Definition.Group == "SpellDamage");
        Assert.Contains(result.Prefixes, m => m.Definition.Group == "Spirit");
        Assert.Contains(result.Prefixes, m => m.Definition.Group == "GemLevel");

        Assert.Equal(3, result.Suffixes.Count);
        Assert.Contains(result.Suffixes, m => m.Definition.Group == "Accuracy");
        Assert.Contains(result.Suffixes, m => m.Definition.Group == "CastSpeed");
        Assert.Contains(result.Suffixes, m => m.Definition.Group == "ManaOnKill");

        Assert.True(result.HasDesecrateMod);
        Assert.False(result.HasCraftedModifier);
        Assert.True(result.Suffixes.Single(m => m.Definition.Group == "ManaOnKill").IsDesecrated);
    }

    [Fact]
    public void AnalyzeItem_SkipsEnchantAndImplicitAnnotations()
    {
        var data = new StubDataService();
        data.Base = new CraftingBaseItem
        {
            Id = "Metadata/Items/Amulets/Amulet9",
            Name = "Amber Amulet",
            ItemClass = "Amulet",
            Tags = ["amulet"],
        };
        data.PrefixPool =
        [
            new ModDefinition
            {
                ModId = "Life5", Name = "Hale", SlotType = ModSlotType.Prefix,
                Group = "Life", RequiredLevel = 44, Tier = 5,
                Text = "+(50-59) to maximum Life",
                Stats = [new StatRange("base_maximum_life", 50, 59)],
            },
        ];

        var analyzer = new CraftingItemAnalyzer(_parser, data);
        var itemText = """
            Item Class: Amulets
            Rarity: Rare
            Test Amulet
            Amber Amulet
            --------
            Item Level: 80
            --------
            Allocates Aspiring Genius (enchant)
            --------
            +8 to Strength (implicit)
            --------
            +55 to maximum Life
            """;

        var result = analyzer.AnalyzeItem(itemText);

        Assert.NotNull(result);

        Assert.Single(result.Prefixes);
        Assert.Equal("Life", result.Prefixes[0].Definition.Group);
    }

    [Fact]
    public void AnalyzeItem_CraftedAnnotation_UsesCraftedSlotNotDesecrateSlot()
    {
        var data = new StubDataService();
        data.Base = new CraftingBaseItem
        {
            Id = "Metadata/Items/Amulets/Amulet9",
            Name = "Amber Amulet",
            ItemClass = "Amulet",
            Tags = ["amulet"],
        };
        data.PrefixPool =
        [
            new ModDefinition
            {
                ModId = "Life5", Name = "Hale", SlotType = ModSlotType.Prefix,
                Group = "Life", RequiredLevel = 44, Tier = 5,
                Text = "+(50-59) to maximum Life",
                Stats = [new StatRange("base_maximum_life", 50, 59)],
            },
        ];

        var analyzer = new CraftingItemAnalyzer(_parser, data);
        var itemText = """
            Item Class: Amulets
            Rarity: Rare
            Test Amulet
            Amber Amulet
            --------
            Item Level: 80
            --------
            +55 to maximum Life (crafted)
            """;

        var result = analyzer.AnalyzeItem(itemText);

        Assert.NotNull(result);
        Assert.True(result.HasCraftedModifier);
        Assert.False(result.HasDesecrateMod);
        Assert.True(result.Prefixes[0].IsCrafted);
        Assert.False(result.Prefixes[0].IsDesecrated);
    }

    [Theory]
    [InlineData("+(5-8) to [Strength|Strength]", "+8 to Strength")]
    [InlineData("(24-28)% increased Spell Damage", "26% increased Spell Damage")]
    [InlineData("+(271-320) to [Accuracy|Accuracy Rating]", "+296 to Accuracy Rating")]
    [InlineData("Recover (1-2)% of maximum Mana on Kill", "Recover 2% of maximum Mana on Kill")]
    [InlineData("+(33-39) to Spirit", "+37 to Spirit")]
    [InlineData("(24-27)% increased Cast Speed", "26% increased Cast Speed")]
    [InlineData("+3 to Level of all Spell Skills", "+3 to Level of all Spell Skills")]
    public void NormalizeModText_MatchesRePoEAndClipboardFormats(string repoeText, string clipboardText)
    {

        var method = typeof(CraftingItemAnalyzer).GetMethod("NormalizeModText",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);

        var repoeNorm = (string)method.Invoke(null, [repoeText])!;
        var clipNorm = (string)method.Invoke(null, [clipboardText])!;

        Assert.Equal(repoeNorm, clipNorm);
    }

    [Fact]
    public void AnalyzeItem_DetectsLichExclusiveDesecrateMod()
    {
        var data = new StubDataService();
        data.Base = new CraftingBaseItem
        {
            Id = "Metadata/Items/Amulets/Amulet9",
            Name = "Amber Amulet",
            ItemClass = "Amulet",
            Tags = ["amulet"],
        };
        data.LichMods =
        [
            new ModDefinition
            {
                ModId = "lich_ama_p20", Name = "Amanamu Spirit", SlotType = ModSlotType.Prefix,
                Group = "LichSpirit", RequiredLevel = 65, Tier = 1,
                Text = "+(35-50) to Spirit",
                Stats = [new StatRange("additional_spirit", 35, 50)],
                IsLichExclusive = true, LichType = "Amanamu",
            },
        ];

        var analyzer = new CraftingItemAnalyzer(_parser, data);
        var itemText = """
            Item Class: Amulets
            Rarity: Rare
            Test Amulet
            Amber Amulet
            --------
            Item Level: 80
            --------
            +42 to Spirit (desecrated)
            """;

        var result = analyzer.AnalyzeItem(itemText);

        Assert.NotNull(result);
        Assert.Single(result.Prefixes);
        Assert.True(result.Prefixes[0].Definition.IsLichExclusive);
        Assert.True(result.HasDesecrateMod);
        Assert.True(result.Prefixes[0].IsDesecrated);
    }

    private class StubDataService : ICraftingDataService
    {
        public CraftingBaseItem? Base { get; set; }
        public List<ModDefinition> PrefixPool { get; set; } = [];
        public List<ModDefinition> SuffixPool { get; set; } = [];
        public List<ModDefinition> LichMods { get; set; } = [];

        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
        public List<ModDefinition> GetEligibleMods(CraftableItem item, ModSlotType slotType, int? minModLevel = null) =>
            slotType == ModSlotType.Prefix ? PrefixPool : SuffixPool;
        public List<ModDefinition> GetModPool(string baseItemId, int itemLevel, ModSlotType? slotType = null, int? minModLevel = null) =>
            [..PrefixPool, ..SuffixPool];
        public CurrencyDefinition? GetCurrency(string currencyId) => null;
        public List<CurrencyDefinition> GetCurrencyTiers(CurrencyMechanic mechanic) => [];
        public List<OmenDefinition> GetOmens() => [];
        public List<OmenDefinition> GetOmensForCurrency(string currencyName) => [];
        public OmenDefinition? GetOmenByEffect(OmenEffect effect) => null;
        public decimal GetMarketPrice(string itemName) => 1m;
        public List<CraftingBaseItem> GetCraftableBases() => Base is not null ? [Base] : [];
        public CraftingBaseItem? GetBaseItem(string baseItemId) =>
            Base?.Id == baseItemId ? Base : null;
        public CraftingBaseItem? FindBaseItem(string baseName, string itemClass) =>
            Base?.Name.Equals(baseName, StringComparison.OrdinalIgnoreCase) == true ? Base : null;
        public CraftingBaseItem? FindBaseItemBySubstring(string text, string itemClass) => null;
        public List<EssenceDefinition> GetEssences() => [];
        public List<AnointmentDefinition> GetAnointments() => [];
        public List<EssenceDefinition> FindEssenceForMod(string modGroup, string? itemClass = null) => [];
        public List<ModDefinition> GetDesecratableModPool(CraftableItem item, ModSlotType slotType) => [];
        public List<ModDefinition> GetLichModsForItem(CraftableItem item) => LichMods;
        public List<ModDefinition> GetEssenceModsForItem(CraftableItem item) => [];
        public int TotalModCount => PrefixPool.Count + SuffixPool.Count;
        public DateTime? LastUpdated => DateTime.UtcNow;
        public bool IsInitialized => true;
        public bool HasMarketPrices => true;
        public Task UpdateMarketPricesAsync(string league, CancellationToken ct = default) => Task.CompletedTask;
    }
}
