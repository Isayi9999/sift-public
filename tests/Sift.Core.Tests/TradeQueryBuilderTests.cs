using Sift.Core.Models;
using Sift.Core.Trading;
using Xunit;

namespace Sift.Core.Tests;

public class TradeQueryBuilderTests
{
    private readonly TradeQueryBuilder _builder = new();

    [Fact]
    public void Build_UniqueItem_SearchesByNameAndType()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Kaom's Heart",
            TypeLine = "Glorious Plate",
            Rarity = ItemRarity.Unique
        });

        var query = _builder.Build(ctx, []);

        Assert.Equal("Standard", query.League);
        Assert.Equal("Kaom's Heart", query.Name);
        Assert.Equal("Glorious Plate", query.Type);
        Assert.Null(query.Category);
        Assert.Empty(query.Stats);
    }

    [Fact]
    public void Build_RareItem_UsesCategoryNotType()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Tempest Shell",
            TypeLine = "Runic Vestment",
            Rarity = ItemRarity.Rare,
            ItemClass = "Body Armours"
        });

        var query = _builder.Build(ctx, []);

        Assert.Null(query.Name);
        Assert.Null(query.Type);
        Assert.Equal("armour.chest", query.Category);
    }

    [Fact]
    public void Build_RareItem_PassesStatValuesThroughUnchanged()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare
        });

        var stats = new List<StatFilter>
        {
            new("explicit.stat_123", new MinMax(Min: 100))
        };

        var query = _builder.Build(ctx, stats);

        Assert.Equal(100, query.Stats[0].Value?.Min);
    }

    [Fact]
    public void Build_ItemLevelDisabled_NoItemLevelFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            ItemLevel = 75
        }, itemLevelEnabled: false, itemLevelMin: 75);

        var query = _builder.Build(ctx, []);

        Assert.Null(query.Filters?.ItemLevel);
    }

    [Fact]
    public void Build_ItemLevelEnabled_SetsItemLevelFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            ItemLevel = 75
        }, itemLevelEnabled: true, itemLevelMin: 75);

        var query = _builder.Build(ctx, []);

        Assert.Equal(75, query.Filters?.ItemLevel?.Min);
    }

    [Fact]
    public void Build_ItemLevelEnabledWithMax_SetsItemLevelMaxFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            ItemLevel = 5
        }, itemLevelEnabled: true, itemLevelMin: 5, itemLevelOperator: FilterOperator.Max);

        var query = _builder.Build(ctx, []);

        Assert.Null(query.Filters?.ItemLevel?.Min);
        Assert.Equal(5, query.Filters?.ItemLevel?.Max);
    }

    [Fact]
    public void Build_ItemLevelEnabledWithExact_SetsItemLevelExactFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            ItemLevel = 75
        }, itemLevelEnabled: true, itemLevelMin: 75, itemLevelOperator: FilterOperator.Exact);

        var query = _builder.Build(ctx, []);

        Assert.Equal(75, query.Filters?.ItemLevel?.Min);
        Assert.Equal(75, query.Filters?.ItemLevel?.Max);
    }

    [Fact]
    public void Build_UniqueItem_AppliesItemLevelFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Mystic Talons",
            TypeLine = "Nettle Talisman",
            Rarity = ItemRarity.Unique,
            ItemLevel = 5
        }, itemLevelEnabled: true, itemLevelMin: 5, itemLevelOperator: FilterOperator.Max);

        var query = _builder.Build(ctx, []);

        Assert.Equal("Mystic Talons", query.Name);
        Assert.Equal("Nettle Talisman", query.Type);
        Assert.Equal(5, query.Filters?.ItemLevel?.Max);
    }

    [Fact]
    public void Build_EnergyShieldDisabled_NoEsFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            EnergyShield = 200
        }, energyShieldEnabled: false, energyShieldMin: 200);

        var query = _builder.Build(ctx, []);

        Assert.Null(query.Filters?.EnergyShield);
    }

    [Fact]
    public void Build_EnergyShieldEnabled_SetsEsFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            EnergyShield = 200
        }, energyShieldEnabled: true, energyShieldMin: 200);

        var query = _builder.Build(ctx, []);

        Assert.Equal(200, query.Filters?.EnergyShield?.Min);
    }

    [Fact]
    public void Build_ArmourEnabled_SetsArmourFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            Armour = 500
        }, armourEnabled: true, armourMin: 500);

        var query = _builder.Build(ctx, []);

        Assert.Equal(500, query.Filters?.Armour?.Min);
    }

    [Fact]
    public void Build_EvasionEnabled_SetsEvasionFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            Evasion = 300
        }, evasionEnabled: true, evasionMin: 300);

        var query = _builder.Build(ctx, []);

        Assert.Equal(300, query.Filters?.Evasion?.Min);
    }

    [Fact]
    public void Build_SocketsEnabled_SetsSocketFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            Sockets = 2
        }, socketsEnabled: true, socketsMin: 2);

        var query = _builder.Build(ctx, []);

        Assert.Equal(2, query.Filters?.Sockets?.Min);
    }

    [Fact]
    public void Build_EquipmentFilterOperators_SetMinMaxAndExact()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            Armour = 500,
            Evasion = 300,
            EnergyShield = 200,
            Sockets = 2
        },
        armourEnabled: true,
        armourMin: 500,
        armourOperator: FilterOperator.Max,
        evasionEnabled: true,
        evasionMin: 300,
        evasionOperator: FilterOperator.Exact,
        energyShieldEnabled: true,
        energyShieldMin: 200,
        energyShieldOperator: FilterOperator.Max,
        socketsEnabled: true,
        socketsMin: 2,
        socketsOperator: FilterOperator.Exact);

        var query = _builder.Build(ctx, []);

        Assert.Null(query.Filters?.Armour?.Min);
        Assert.Equal(500, query.Filters?.Armour?.Max);
        Assert.Equal(300, query.Filters?.Evasion?.Min);
        Assert.Equal(300, query.Filters?.Evasion?.Max);
        Assert.Null(query.Filters?.EnergyShield?.Min);
        Assert.Equal(200, query.Filters?.EnergyShield?.Max);
        Assert.Equal(2, query.Filters?.Sockets?.Min);
        Assert.Equal(2, query.Filters?.Sockets?.Max);
    }

    [Fact]
    public void Build_RareItem_NoCorruptedFilter()
    {
        var ctx = MakeContext(new ParsedItem
        {
            Name = "Test",
            TypeLine = "Test Base",
            Rarity = ItemRarity.Rare,
            IsCorrupted = true
        });

        var query = _builder.Build(ctx, []);

        Assert.Null(query.Filters?.EnergyShield);
    }

    [Theory]
    [InlineData("Boots", "armour.boots")]
    [InlineData("Body Armours", "armour.chest")]
    [InlineData("Rings", "accessory.ring")]
    [InlineData("Amulets", "accessory.amulet")]
    public void MapItemClassToCategory_KnownClasses(string itemClass, string expected)
    {
        Assert.Equal(expected, TradeQueryBuilder.MapItemClassToCategory(itemClass));
    }

    [Fact]
    public void MapItemClassToCategory_Unknown_ReturnsNull()
    {
        Assert.Null(TradeQueryBuilder.MapItemClassToCategory("Unknown Type"));
    }

    private static PriceCheckContext MakeContext(
        ParsedItem item,
        string league = "Standard",
        bool itemLevelEnabled = false,
        int? itemLevelMin = null,
        FilterOperator itemLevelOperator = FilterOperator.Min,
        bool armourEnabled = false,
        int? armourMin = null,
        FilterOperator armourOperator = FilterOperator.Min,
        bool evasionEnabled = false,
        int? evasionMin = null,
        FilterOperator evasionOperator = FilterOperator.Min,
        bool energyShieldEnabled = false,
        int? energyShieldMin = null,
        FilterOperator energyShieldOperator = FilterOperator.Min,
        bool socketsEnabled = false,
        int? socketsMin = null,
        FilterOperator socketsOperator = FilterOperator.Min)
    {
        return new PriceCheckContext
        {
            Item = item,
            League = league,
            ItemLevelEnabled = itemLevelEnabled,
            ItemLevelMin = itemLevelMin,
            ItemLevelOperator = itemLevelOperator,
            ArmourEnabled = armourEnabled,
            ArmourMin = armourMin,
            ArmourOperator = armourOperator,
            EvasionEnabled = evasionEnabled,
            EvasionMin = evasionMin,
            EvasionOperator = evasionOperator,
            EnergyShieldEnabled = energyShieldEnabled,
            EnergyShieldMin = energyShieldMin,
            EnergyShieldOperator = energyShieldOperator,
            SocketsEnabled = socketsEnabled,
            SocketsMin = socketsMin,
            SocketsOperator = socketsOperator
        };
    }
}
