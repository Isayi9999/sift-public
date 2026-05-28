using System.Text.Json.Serialization;

namespace Sift.API.Models;

public class GggTradeSearchRequest
{
    [JsonPropertyName("query")]
    public required GggTradeSearchQuery Query { get; set; }

    [JsonPropertyName("sort")]
    public GggTradeSort? Sort { get; set; }
}

public class GggTradeSearchQuery
{
    [JsonPropertyName("status")]
    public GggTradeStatus? Status { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("stats")]
    public List<GggTradeStatGroup>? Stats { get; set; }

    [JsonPropertyName("filters")]
    public GggTradeFilters? Filters { get; set; }
}

public class GggTradeStatus
{
    [JsonPropertyName("option")]
    public string Option { get; set; } = "online";
}

public class GggTradeStatGroup
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "and";

    [JsonPropertyName("value")]
    public GggTradeStatValue? Value { get; set; }

    [JsonPropertyName("filters")]
    public List<GggTradeStatFilter> Filters { get; set; } = [];
}

public class GggTradeStatFilter
{
    [JsonPropertyName("id")]
    public required string Id { get; set; }

    [JsonPropertyName("value")]
    public GggTradeStatValue? Value { get; set; }
}

public class GggTradeStatValue
{
    [JsonPropertyName("min")]
    public double? Min { get; set; }

    [JsonPropertyName("max")]
    public double? Max { get; set; }

    [JsonPropertyName("weight")]
    public double? Weight { get; set; }
}

public class GggTradeFilters
{
    [JsonPropertyName("type_filters")]
    public GggTradeTypeFilters? TypeFilters { get; set; }

    [JsonPropertyName("equipment_filters")]
    public GggTradeEquipmentFilters? EquipmentFilters { get; set; }

    [JsonPropertyName("socket_filters")]
    public GggTradeSocketFilters? SocketFilters { get; set; }

    [JsonPropertyName("misc_filters")]
    public GggTradeMiscFilters? MiscFilters { get; set; }

    [JsonPropertyName("map_filters")]
    public GggTradeMapFilters? MapFilters { get; set; }

    [JsonPropertyName("trade_filters")]
    public GggTradeTradeFilters? TradeFilters { get; set; }
}

public class GggTradeTradeFilters
{
    [JsonPropertyName("filters")]
    public GggTradeTradeFilterValues? Filters { get; set; }
}

public class GggTradeTradeFilterValues
{
    [JsonPropertyName("sale_type")]
    public GggTradeOption? SaleType { get; set; }
}

public class GggTradeSocketFilters
{
    [JsonPropertyName("filters")]
    public GggTradeSocketFilterValues? Filters { get; set; }
}

public class GggTradeSocketFilterValues
{
    [JsonPropertyName("sockets")]
    public GggTradeStatValue? Sockets { get; set; }
}

public class GggTradeMiscFilters
{
    [JsonPropertyName("filters")]
    public GggTradeMiscFilterValues? Filters { get; set; }
}

public class GggTradeMiscFilterValues
{
    [JsonPropertyName("corrupted")]
    public GggTradeOption? Corrupted { get; set; }

    [JsonPropertyName("gem_level")]
    public GggTradeStatValue? GemLevel { get; set; }

    [JsonPropertyName("quality")]
    public GggTradeStatValue? Quality { get; set; }

    [JsonPropertyName("fractured_item")]
    public GggTradeOption? Fractured { get; set; }
}

public class GggTradeMapFilters
{
    [JsonPropertyName("filters")]
    public GggTradeMapFilterValues? Filters { get; set; }
}

public class GggTradeMapFilterValues
{
    [JsonPropertyName("map_tier")]
    public GggTradeStatValue? MapTier { get; set; }
}

public class GggTradeTypeFilters
{
    [JsonPropertyName("filters")]
    public GggTradeTypeFilterValues? Filters { get; set; }
}

public class GggTradeTypeFilterValues
{
    [JsonPropertyName("ilvl")]
    public GggTradeStatValue? ItemLevel { get; set; }

    [JsonPropertyName("category")]
    public GggTradeOption? Category { get; set; }

    [JsonPropertyName("rarity")]
    public GggTradeOption? Rarity { get; set; }
}

public class GggTradeEquipmentFilters
{
    [JsonPropertyName("filters")]
    public GggTradeEquipmentFilterValues? Filters { get; set; }
}

public class GggTradeEquipmentFilterValues
{
    [JsonPropertyName("ar")]
    public GggTradeStatValue? Armour { get; set; }

    [JsonPropertyName("ev")]
    public GggTradeStatValue? Evasion { get; set; }

    [JsonPropertyName("es")]
    public GggTradeStatValue? EnergyShield { get; set; }

    [JsonPropertyName("rune_sockets")]
    public GggTradeStatValue? RuneSockets { get; set; }
}

public class GggTradeOption
{
    [JsonPropertyName("option")]
    public object? Option { get; set; }
}

public class GggTradeSort
{
    [JsonPropertyName("price")]
    public string Price { get; set; } = "asc";
}

public class GggTradeSearchResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("result")]
    public List<string> Result { get; set; } = [];
}

public class GggTradeFetchResponse
{
    [JsonPropertyName("result")]
    public List<GggTradeFetchResult> Result { get; set; } = [];
}

public class GggTradeFetchResult
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("listing")]
    public GggTradeListing? Listing { get; set; }

    [JsonPropertyName("item")]
    public GggTradeItem? Item { get; set; }
}

public class GggTradeListing
{
    [JsonPropertyName("indexed")]
    public string? Indexed { get; set; }

    [JsonPropertyName("account")]
    public GggTradeAccount? Account { get; set; }

    [JsonPropertyName("price")]
    public GggTradePrice? Price { get; set; }
}

public class GggTradeAccount
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("lastCharacterName")]
    public string? LastCharacterName { get; set; }
}

public class GggTradePrice
{
    [JsonPropertyName("amount")]
    public double Amount { get; set; }

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string? Type { get; set; }
}

public class GggTradeItem
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("typeLine")]
    public string? TypeLine { get; set; }

    [JsonPropertyName("icon")]
    public string? Icon { get; set; }
}

public class GggTradeStatsResponse
{
    [JsonPropertyName("result")]
    public List<GggTradeStatsCategory> Result { get; set; } = [];
}

public class GggTradeStatsCategory
{
    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("entries")]
    public List<GggTradeStatsEntry> Entries { get; set; } = [];
}

public class GggTradeStatsEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;
}

public class GggTradeStaticResponse
{
    [JsonPropertyName("result")]
    public List<GggTradeStaticCategory> Result { get; set; } = [];
}

public class GggTradeStaticCategory
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string? Label { get; set; }

    [JsonPropertyName("entries")]
    public List<GggTradeStaticEntry>? Entries { get; set; }
}

public class GggTradeStaticEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("image")]
    public string? Image { get; set; }
}

public class RePoEBaseItem
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("item_class")]
    public string? ItemClass { get; set; }

    [JsonPropertyName("properties")]
    public Dictionary<string, System.Text.Json.JsonElement>? Properties { get; set; }
}
