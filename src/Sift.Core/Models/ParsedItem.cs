namespace Sift.Core.Models;

public enum ItemRarity
{
    Normal,
    Magic,
    Rare,
    Unique,
    Currency,
    Gem,
    DivinationCard
}

public record ParsedItem
{
    public required string Name { get; init; }
    public required string TypeLine { get; init; }
    public required ItemRarity Rarity { get; init; }
    public string? ItemClass { get; init; }
    public int? ItemLevel { get; init; }
    public int? Quality { get; init; }
    public bool IsCorrupted { get; init; }
    public bool IsIdentified { get; init; } = true;
    public int? Armour { get; init; }
    public int? Evasion { get; init; }
    public int? EnergyShield { get; init; }
    public int? Sockets { get; init; }
    public int? RequiredLevel { get; init; }
    public int? GemLevel { get; init; }
    public int? MapTier { get; init; }
    public int? StackSize { get; init; }
    public IReadOnlyList<string> ExplicitMods { get; init; } = [];
    public IReadOnlyList<string> ImplicitMods { get; init; } = [];
    public string RawText { get; init; } = string.Empty;
}
