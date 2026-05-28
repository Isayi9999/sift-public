namespace Sift.Core.Models;

public record CharacterSummary(string Name, string Class, int Level, long Experience, string League);

public record CharacterDetail(
    string Name, string Class, int Level, long Experience,
    string League, bool Dead,
    IReadOnlyList<CharacterItem> Equipment,
    IReadOnlyList<CharacterItem> Skills,
    IReadOnlyList<CharacterItem> Jewels)
{
    public CharacterDetail(string name, string @class, int level, long experience, string league, bool dead)
        : this(name, @class, level, experience, league, dead, [], [], [])
    {
    }
}

public record CharacterItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string TypeLine { get; init; }
    public string BaseType { get; init; } = string.Empty;
    public string InventoryId { get; init; } = string.Empty;
    public string Rarity { get; init; } = string.Empty;
    public int ItemLevel { get; init; }
    public bool Identified { get; init; } = true;
    public bool Corrupted { get; init; }
    public string Icon { get; init; } = string.Empty;
    public int X { get; init; }
    public int Y { get; init; }
    public int W { get; init; }
    public int H { get; init; }
    public int? StackSize { get; init; }
    public IReadOnlyList<string> ImplicitMods { get; init; } = [];
    public IReadOnlyList<string> ExplicitMods { get; init; } = [];
    public IReadOnlyList<string> RuneMods { get; init; } = [];
    public IReadOnlyList<string> CraftedMods { get; init; } = [];
    public IReadOnlyList<string> FracturedMods { get; init; } = [];
    public IReadOnlyList<string> DesecratedMods { get; init; } = [];
    public IReadOnlyList<string> EnchantMods { get; init; } = [];
    public IReadOnlyList<string> UtilityMods { get; init; } = [];
    public IReadOnlyList<CharacterItemProperty> Properties { get; init; } = [];
    public IReadOnlyList<CharacterItemProperty> Requirements { get; init; } = [];
    public IReadOnlyList<CharacterItemSocket> Sockets { get; init; } = [];
    public IReadOnlyList<CharacterItem> SocketedItems { get; init; } = [];
}

public record CharacterItemProperty(string Name, string? Value);

public record CharacterItemSocket(int Group, string? Type, string? Item, string? Attr);
