namespace Sift.Core.Models;

public record TradeQuery
{
    public required string League { get; init; }
    public string? Name { get; init; }
    public string? Type { get; init; }
    public string? Category { get; init; }
    public TradeQueryFilters? Filters { get; init; }
    public IReadOnlyList<StatFilter> Stats { get; init; } = [];
    public IReadOnlyList<WeightedStatGroup> WeightedGroups { get; init; } = [];
    public bool InstantBuyout { get; init; } = true;
}

public record WeightedStatGroup(IReadOnlyList<string> StatIds, double MinTotal);

public record TradeQueryFilters
{
    public MinMax? ItemLevel { get; init; }
    public MinMax? Armour { get; init; }
    public MinMax? Evasion { get; init; }
    public MinMax? EnergyShield { get; init; }
    public MinMax? Sockets { get; init; }
    public bool? Corrupted { get; init; }
    public MinMax? GemLevel { get; init; }
    public MinMax? GemQuality { get; init; }
    public MinMax? Quality { get; init; }
    public MinMax? MapTier { get; init; }
    public string? Rarity { get; init; }
    public bool? Fractured { get; init; }
}

public record MinMax(double? Min = null, double? Max = null);

public record StatFilter(string Id, MinMax? Value = null);
