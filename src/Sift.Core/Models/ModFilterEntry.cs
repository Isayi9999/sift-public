namespace Sift.Core.Models;

public enum FilterOperator
{
    Min,
    Max,
    Exact
}

public class ModFilterEntry
{
    public string StatId { get; set; } = string.Empty;
    public string ModText { get; set; } = string.Empty;
    public double? Value { get; set; }
    public bool Enabled { get; set; } = true;
    public FilterOperator Operator { get; set; } = FilterOperator.Min;

    public StatFilter ToStatFilter() => Operator switch
    {
        FilterOperator.Min => new StatFilter(StatId, Value.HasValue ? new MinMax(Min: Value.Value) : null),
        FilterOperator.Max => new StatFilter(StatId, Value.HasValue ? new MinMax(Max: Value.Value) : null),
        FilterOperator.Exact => new StatFilter(StatId, Value.HasValue ? new MinMax(Min: Value.Value, Max: Value.Value) : null),
        _ => new StatFilter(StatId)
    };

    private static readonly string[] DefenseKeywords = ["armour", "evasion", "energy shield"];

    public bool IsDefenseMod =>
        DefenseKeywords.Any(k => ModText.Contains(k, StringComparison.OrdinalIgnoreCase));

    public bool IsRuneMod =>
        ModText.EndsWith("(rune)", StringComparison.OrdinalIgnoreCase);

    public bool UsesStatThreshold =>
        !ModText.Contains("Charm Slot", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] ResistanceKeywords = ["fire resistance", "cold resistance", "lightning resistance"];

    public bool IsResistanceMod =>
        ResistanceKeywords.Any(k => ModText.Contains(k, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] AttributeKeywords = ["to strength", "to dexterity", "to intelligence"];

    public bool IsAttributeMod =>
        AttributeKeywords.Any(k => ModText.Contains(k, StringComparison.OrdinalIgnoreCase));
}

public record PriceCheckContext
{
    public required ParsedItem Item { get; init; }
    public required string League { get; init; }
    public List<ModFilterEntry> ModFilters { get; init; } = [];
    public bool ItemLevelEnabled { get; set; }
    public int? ItemLevelMin { get; set; }
    public FilterOperator ItemLevelOperator { get; set; } = FilterOperator.Min;
    public bool ArmourEnabled { get; set; }
    public int? ArmourMin { get; set; }
    public FilterOperator ArmourOperator { get; set; } = FilterOperator.Min;
    public bool EvasionEnabled { get; set; }
    public int? EvasionMin { get; set; }
    public FilterOperator EvasionOperator { get; set; } = FilterOperator.Min;
    public bool EnergyShieldEnabled { get; set; }
    public int? EnergyShieldMin { get; set; }
    public FilterOperator EnergyShieldOperator { get; set; } = FilterOperator.Min;
    public bool SocketsEnabled { get; set; }
    public int? SocketsMin { get; set; }
    public FilterOperator SocketsOperator { get; set; } = FilterOperator.Min;
    public CorruptedFilter Corrupted { get; set; } = CorruptedFilter.Any;
    public bool WeightedResistances { get; set; }
    public bool WeightedAttributes { get; set; }
    public bool InstantBuyout { get; set; } = true;
    public bool MatchRarity { get; set; }
    public bool MatchBaseType { get; set; }
    public string? ResolvedBaseType { get; init; }
    public BaseItemDefenses? BaseDefenses { get; init; }
    public PriceEstimate? Estimate { get; init; }
    public string? EstimateError { get; init; }
}

public enum CorruptedFilter
{
    Any,
    Yes,
    No
}
