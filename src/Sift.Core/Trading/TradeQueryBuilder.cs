using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Trading;

public class TradeQueryBuilder : ITradeQueryBuilder
{
    public TradeQuery Build(PriceCheckContext context, IReadOnlyList<StatFilter> statFilters)
    {
        var item = context.Item;
        return item.Rarity switch
        {
            ItemRarity.Unique => BuildUniqueQuery(context, statFilters),
            ItemRarity.Currency => BuildCurrencyQuery(item, context.League),
            ItemRarity.Gem => BuildGemQuery(item, context.League),
            ItemRarity.DivinationCard => BuildDivCardQuery(item, context.League),
            _ when item.MapTier.HasValue => BuildWaystoneQuery(context, statFilters),
            _ => BuildRareQuery(context, statFilters)
        };
    }

    private static TradeQuery BuildUniqueQuery(PriceCheckContext context, IReadOnlyList<StatFilter> statFilters)
    {
        var item = context.Item;
        return new TradeQuery
        {
            League = context.League,
            Name = item.Name,
            Type = item.TypeLine,
            Filters = BuildItemFilters(context),
            Stats = statFilters
        };
    }

    private static TradeQuery BuildCurrencyQuery(ParsedItem item, string league)
    {
        return new TradeQuery
        {
            League = league,
            Type = item.Name,
            Category = "currency"
        };
    }

    private static TradeQuery BuildGemQuery(ParsedItem item, string league)
    {
        return new TradeQuery
        {
            League = league,
            Type = item.Name,
            Category = "gem",
            Filters = new TradeQueryFilters
            {
                GemLevel = item.GemLevel.HasValue ? new MinMax(Min: item.GemLevel.Value) : null,
                GemQuality = item.Quality.HasValue && item.Quality.Value > 0 ? new MinMax(Min: item.Quality.Value) : null
            }
        };
    }

    private static TradeQuery BuildDivCardQuery(ParsedItem item, string league)
    {
        return new TradeQuery
        {
            League = league,
            Type = item.Name,
            Category = "card"
        };
    }

    private static TradeQuery BuildWaystoneQuery(PriceCheckContext context, IReadOnlyList<StatFilter> statFilters)
    {
        var item = context.Item;
        return new TradeQuery
        {
            League = context.League,
            Type = item.TypeLine,
            Category = "map",
            Filters = BuildItemFilters(
                context,
                mapTier: item.MapTier.HasValue ? new MinMax(Min: item.MapTier.Value, Max: item.MapTier.Value) : null),
            Stats = statFilters
        };
    }

    private static TradeQuery BuildRareQuery(PriceCheckContext context, IReadOnlyList<StatFilter> statFilters)
    {
        var item = context.Item;

        string? rarityFilter = null;
        if (context.MatchRarity)
        {
            rarityFilter = item.Rarity switch
            {
                ItemRarity.Normal => "nonunique",
                ItemRarity.Magic => "magic",
                ItemRarity.Rare => "rare",
                _ => null
            };
        }

        var baseType = context.MatchBaseType ? context.ResolvedBaseType : null;

        return new TradeQuery
        {
            League = context.League,
            Type = baseType,
            Category = MapItemClassToCategory(item.ItemClass),
            Filters = BuildItemFilters(context, rarityFilter),
            Stats = statFilters
        };
    }

    private static TradeQueryFilters? BuildItemFilters(
        PriceCheckContext context,
        string? rarity = null,
        MinMax? mapTier = null)
    {
        var filters = new TradeQueryFilters
        {
            ItemLevel = BuildItemLevelFilter(context),
            Armour = BuildNumericFilter(context.ArmourEnabled, context.ArmourMin, context.ArmourOperator),
            Evasion = BuildNumericFilter(context.EvasionEnabled, context.EvasionMin, context.EvasionOperator),
            EnergyShield = BuildNumericFilter(context.EnergyShieldEnabled, context.EnergyShieldMin, context.EnergyShieldOperator),
            Sockets = BuildNumericFilter(context.SocketsEnabled, context.SocketsMin, context.SocketsOperator),
            Corrupted = context.Corrupted switch
            {
                CorruptedFilter.Yes => true,
                CorruptedFilter.No => false,
                _ => null
            },
            Rarity = rarity,
            MapTier = mapTier
        };

        return HasAnyFilter(filters) ? filters : null;
    }

    private static MinMax? BuildItemLevelFilter(PriceCheckContext context)
    {
        if (!context.ItemLevelEnabled || context.ItemLevelMin is not { } itemLevel)
            return null;

        return BuildNumericFilter(true, itemLevel, context.ItemLevelOperator);
    }

    private static MinMax? BuildNumericFilter(bool enabled, int? value, FilterOperator op)
    {
        if (!enabled || value is not { } numericValue)
            return null;

        return op switch
        {
            FilterOperator.Max => new MinMax(Max: numericValue),
            FilterOperator.Exact => new MinMax(Min: numericValue, Max: numericValue),
            _ => new MinMax(Min: numericValue)
        };
    }

    private static bool HasAnyFilter(TradeQueryFilters filters) =>
        filters.ItemLevel is not null
        || filters.Armour is not null
        || filters.Evasion is not null
        || filters.EnergyShield is not null
        || filters.Sockets is not null
        || filters.Corrupted is not null
        || filters.GemLevel is not null
        || filters.GemQuality is not null
        || filters.Quality is not null
        || filters.MapTier is not null
        || filters.Rarity is not null
        || filters.Fractured is not null;

    internal static string? MapItemClassToCategory(string? itemClass) => itemClass?.ToLowerInvariant() switch
    {
        "boots" => "armour.boots",
        "body armours" => "armour.chest",
        "helmets" => "armour.helmet",
        "gloves" => "armour.gloves",
        "shields" => "armour.shield",
        "quivers" => "armour.quiver",
        "rings" => "accessory.ring",
        "amulets" => "accessory.amulet",
        "belts" => "accessory.belt",
        "one hand swords" => "weapon.onesword",
        "two hand swords" => "weapon.twosword",
        "one hand axes" => "weapon.oneaxe",
        "two hand axes" => "weapon.twoaxe",
        "one hand maces" => "weapon.onemace",
        "two hand maces" => "weapon.twomace",
        "bows" => "weapon.bow",
        "staves" => "weapon.staff",
        "wands" => "weapon.wand",
        "daggers" => "weapon.dagger",
        "claws" => "weapon.claw",
        "sceptres" => "weapon.sceptre",
        "crossbows" => "weapon.crossbow",
        "foci" => "armour.focus",
        "jewels" => "jewel",
        "waystones" => "map",
        "stackable currency" => "currency",
        "skill gems" => "gem",
        "support gems" => "gem",
        "divination cards" => "card",
        _ => null
    };
}
