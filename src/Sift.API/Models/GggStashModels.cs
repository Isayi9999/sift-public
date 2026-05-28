using System.Text.Json.Serialization;

namespace Sift.API.Models;

public class GggStashTabListResponse
{
    [JsonPropertyName("stashes")]
    public List<GggStashTab> Stashes { get; set; } = [];
}

public class GggStashTab
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("index")]
    public int Index { get; set; }

    [JsonPropertyName("colour")]
    public GggStashTabColour? Colour { get; set; }

    [JsonPropertyName("children")]
    public List<GggStashTab>? Children { get; set; }
}

public class GggStashTabColour
{
    [JsonPropertyName("r")]
    public int R { get; set; }

    [JsonPropertyName("g")]
    public int G { get; set; }

    [JsonPropertyName("b")]
    public int B { get; set; }
}

public class GggStashTabContentsResponse
{
    [JsonPropertyName("stash")]
    public GggStashTabDetails? Stash { get; set; }
}

public class GggStashTabDetails
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("items")]
    public List<GggStashItem> Items { get; set; } = [];

    [JsonPropertyName("children")]
    public List<GggStashTabDetails>? Children { get; set; }
}

public class GggStashItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("typeLine")]
    public string TypeLine { get; set; } = string.Empty;

    [JsonPropertyName("baseType")]
    public string? BaseType { get; set; }

    [JsonPropertyName("frameType")]
    public int FrameType { get; set; }

    [JsonPropertyName("ilvl")]
    public int ItemLevel { get; set; }

    [JsonPropertyName("identified")]
    public bool Identified { get; set; } = true;

    [JsonPropertyName("corrupted")]
    public bool? Corrupted { get; set; }

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = string.Empty;

    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    [JsonPropertyName("w")]
    public int W { get; set; }

    [JsonPropertyName("h")]
    public int H { get; set; }

    [JsonPropertyName("stackSize")]
    public int? StackSize { get; set; }

    [JsonPropertyName("maxStackSize")]
    public int? MaxStackSize { get; set; }

    [JsonPropertyName("explicitMods")]
    public List<string>? ExplicitMods { get; set; }

    [JsonPropertyName("implicitMods")]
    public List<string>? ImplicitMods { get; set; }

    [JsonPropertyName("sockets")]
    public List<GggStashItemSocket>? Sockets { get; set; }

    [JsonPropertyName("properties")]
    public List<GggStashItemProperty>? Properties { get; set; }

    [JsonPropertyName("requirements")]
    public List<GggStashItemProperty>? Requirements { get; set; }
}

public class GggStashItemSocket
{
    [JsonPropertyName("group")]
    public int Group { get; set; }

    [JsonPropertyName("attr")]
    public string? Attr { get; set; }
}

public class GggStashItemProperty
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("values")]
    public List<List<object>>? Values { get; set; }
}
