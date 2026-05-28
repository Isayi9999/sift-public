using System.Text.Json.Serialization;

namespace Sift.API.Models;

public class GggCharacterListResponse
{
    [JsonPropertyName("characters")]
    public List<GggCharacterEntry> Characters { get; set; } = [];
}

public class GggCharacterDetailResponse
{
    [JsonPropertyName("character")]
    public GggCharacterEntry? Character { get; set; }
}

public class GggCharacterEntry
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("class")]
    public string Class { get; set; } = string.Empty;

    [JsonPropertyName("level")]
    public int Level { get; set; }

    [JsonPropertyName("experience")]
    public long Experience { get; set; }

    [JsonPropertyName("league")]
    public string League { get; set; } = string.Empty;

    [JsonPropertyName("dead")]
    public bool Dead { get; set; }

    [JsonPropertyName("equipment")]
    public List<GggCharacterItem>? Equipment { get; set; }

    [JsonPropertyName("skills")]
    public List<GggCharacterItem>? Skills { get; set; }

    [JsonPropertyName("jewels")]
    public List<GggCharacterItem>? Jewels { get; set; }
}

public class GggCharacterItem
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("typeLine")]
    public string TypeLine { get; set; } = string.Empty;

    [JsonPropertyName("baseType")]
    public string? BaseType { get; set; }

    [JsonPropertyName("inventoryId")]
    public string? InventoryId { get; set; }

    [JsonPropertyName("rarity")]
    public string? Rarity { get; set; }

    [JsonPropertyName("frameType")]
    public int? FrameType { get; set; }

    [JsonPropertyName("frameTypeId")]
    public string? FrameTypeId { get; set; }

    [JsonPropertyName("ilvl")]
    public int? ItemLevel { get; set; }

    [JsonPropertyName("itemLevel")]
    public int? DisplayItemLevel { get; set; }

    [JsonPropertyName("identified")]
    public bool Identified { get; set; } = true;

    [JsonPropertyName("corrupted")]
    public bool? Corrupted { get; set; }

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = string.Empty;

    [JsonPropertyName("x")]
    public int? X { get; set; }

    [JsonPropertyName("y")]
    public int? Y { get; set; }

    [JsonPropertyName("w")]
    public int? W { get; set; }

    [JsonPropertyName("h")]
    public int? H { get; set; }

    [JsonPropertyName("stackSize")]
    public int? StackSize { get; set; }

    [JsonPropertyName("implicitMods")]
    public List<string>? ImplicitMods { get; set; }

    [JsonPropertyName("explicitMods")]
    public List<string>? ExplicitMods { get; set; }

    [JsonPropertyName("runeMods")]
    public List<string>? RuneMods { get; set; }

    [JsonPropertyName("craftedMods")]
    public List<string>? CraftedMods { get; set; }

    [JsonPropertyName("fracturedMods")]
    public List<string>? FracturedMods { get; set; }

    [JsonPropertyName("desecratedMods")]
    public List<string>? DesecratedMods { get; set; }

    [JsonPropertyName("enchantMods")]
    public List<string>? EnchantMods { get; set; }

    [JsonPropertyName("utilityMods")]
    public List<string>? UtilityMods { get; set; }

    [JsonPropertyName("properties")]
    public List<GggCharacterItemProperty>? Properties { get; set; }

    [JsonPropertyName("requirements")]
    public List<GggCharacterItemProperty>? Requirements { get; set; }

    [JsonPropertyName("sockets")]
    public List<GggCharacterItemSocket>? Sockets { get; set; }

    [JsonPropertyName("socketedItems")]
    public List<GggCharacterItem>? SocketedItems { get; set; }
}

public class GggCharacterItemProperty
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("values")]
    public List<List<object>>? Values { get; set; }
}

public class GggCharacterItemSocket
{
    [JsonPropertyName("group")]
    public int Group { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("item")]
    public string? Item { get; set; }

    [JsonPropertyName("attr")]
    public string? Attr { get; set; }
}
