using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Parsing;
using Xunit;

namespace Sift.Core.Tests;

public class StashItemConverterTests
{
    [Theory]
    [InlineData(ItemRarity.Normal)]
    [InlineData(ItemRarity.Magic)]
    [InlineData(ItemRarity.Rare)]
    [InlineData(ItemRarity.Unique)]
    [InlineData(ItemRarity.Gem)]
    [InlineData(ItemRarity.Currency)]
    [InlineData(ItemRarity.DivinationCard)]
    public void ToParserItem_MapsRarityCorrectly(ItemRarity rarity)
    {
        var stashItem = CreateStashItem(rarity: rarity);

        var parsed = StashItemConverter.ToParserItem(stashItem);

        Assert.Equal(rarity, parsed.Rarity);
    }

    [Fact]
    public void ToParserItem_MapsBasicFields()
    {
        var item = CreateStashItem(
            name: "Kaom's Heart",
            typeLine: "Glorious Plate",
            rarity: ItemRarity.Unique,
            itemLevel: 80,
            corrupted: true);

        var parsed = StashItemConverter.ToParserItem(item);

        Assert.Equal("Kaom's Heart", parsed.Name);
        Assert.Equal("Glorious Plate", parsed.TypeLine);
        Assert.Equal(80, parsed.ItemLevel);
        Assert.True(parsed.IsCorrupted);
        Assert.True(parsed.IsIdentified);
    }

    [Fact]
    public void ToParserItem_ExtractsGemLevel()
    {
        var item = CreateStashItem(
            name: "Lightning Bolt",
            typeLine: "Lightning Bolt",
            rarity: ItemRarity.Gem,
            properties: [new StashItemProperty("Level", "15")]);

        var parsed = StashItemConverter.ToParserItem(item);

        Assert.Equal(15, parsed.GemLevel);
    }

    [Fact]
    public void ToParserItem_ExtractsQuality()
    {
        var item = CreateStashItem(
            properties: [new StashItemProperty("Quality", "+20%")]);

        var parsed = StashItemConverter.ToParserItem(item);

        Assert.Equal(20, parsed.Quality);
    }

    [Fact]
    public void ToParserItem_ExtractsMapTier()
    {
        var item = CreateStashItem(
            properties: [new StashItemProperty("Map Tier", "12")]);

        var parsed = StashItemConverter.ToParserItem(item);

        Assert.Equal(12, parsed.MapTier);
    }

    [Fact]
    public void ToParserItem_MapsMods()
    {
        var item = CreateStashItem(
            explicitMods: ["+50 to maximum Life", "+30% to Fire Resistance"],
            implicitMods: ["+15% to all Elemental Resistances"]);

        var parsed = StashItemConverter.ToParserItem(item);

        Assert.Equal(2, parsed.ExplicitMods.Count);
        Assert.Single(parsed.ImplicitMods);
        Assert.Contains("+50 to maximum Life", parsed.ExplicitMods);
        Assert.Contains("+15% to all Elemental Resistances", parsed.ImplicitMods);
    }

    [Fact]
    public void ToParserItem_MapsStackSize()
    {
        var item = CreateStashItem(stackSize: 42);

        var parsed = StashItemConverter.ToParserItem(item);

        Assert.Equal(42, parsed.StackSize);
    }

    [Fact]
    public void ToParserItem_MapsSockets()
    {
        var item = CreateStashItem(sockets: 3);

        var parsed = StashItemConverter.ToParserItem(item);

        Assert.Equal(3, parsed.Sockets);
    }

    [Fact]
    public void BuildPseudoClipboardText_ContainsRarityLine()
    {
        var item = CreateStashItem(rarity: ItemRarity.Rare);

        var text = StashItemConverter.BuildPseudoClipboardText(item);

        Assert.Contains("Rarity: Rare", text);
    }

    [Fact]
    public void BuildPseudoClipboardText_ContainsItemName()
    {
        var item = CreateStashItem(name: "Doom Knot", typeLine: "Ruby Ring");

        var text = StashItemConverter.BuildPseudoClipboardText(item);

        Assert.Contains("Doom Knot", text);
        Assert.Contains("Ruby Ring", text);
    }

    [Fact]
    public void BuildPseudoClipboardText_ContainsMods()
    {
        var item = CreateStashItem(
            explicitMods: ["+50 to maximum Life"]);

        var text = StashItemConverter.BuildPseudoClipboardText(item);

        Assert.Contains("+50 to maximum Life", text);
    }

    [Fact]
    public void BuildPseudoClipboardText_ContainsCorrupted()
    {
        var item = CreateStashItem(corrupted: true);

        var text = StashItemConverter.BuildPseudoClipboardText(item);

        Assert.Contains("Corrupted", text);
    }

    [Fact]
    public void BuildPseudoClipboardText_OmitsCorruptedWhenNotCorrupted()
    {
        var item = CreateStashItem(corrupted: false);

        var text = StashItemConverter.BuildPseudoClipboardText(item);

        Assert.DoesNotContain("Corrupted", text);
    }

    [Fact]
    public void BuildPseudoClipboardText_ContainsItemLevel()
    {
        var item = CreateStashItem(itemLevel: 75);

        var text = StashItemConverter.BuildPseudoClipboardText(item);

        Assert.Contains("Item Level: 75", text);
    }

    private static StashItem CreateStashItem(
        string name = "Test Item",
        string typeLine = "Test Item",
        ItemRarity rarity = ItemRarity.Normal,
        int itemLevel = 1,
        bool corrupted = false,
        bool identified = true,
        int? stackSize = null,
        int? sockets = null,
        IReadOnlyList<string>? explicitMods = null,
        IReadOnlyList<string>? implicitMods = null,
        IReadOnlyList<StashItemProperty>? properties = null)
    {
        return new StashItem
        {
            Id = "test-id",
            Name = name,
            TypeLine = typeLine,
            Rarity = rarity,
            ItemLevel = itemLevel,
            Corrupted = corrupted,
            Identified = identified,
            StackSize = stackSize,
            Sockets = sockets,
            ExplicitMods = explicitMods ?? [],
            ImplicitMods = implicitMods ?? [],
            Properties = properties ?? [],
            Requirements = []
        };
    }
}
