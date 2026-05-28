namespace Sift.Core.Models;

public sealed record CurrencyMarketPulseSnapshot
{
    public required string League { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
    public double? ChaosPerExalted { get; init; }
    public double? ChaosPerDivine { get; init; }
    public double? ExaltedPerDivine { get; init; }
    public required IReadOnlyList<CurrencyMarketPulseItem> Items { get; init; }
}

public sealed record CurrencyMarketPulseItem
{
    public required string CurrencyName { get; init; }
    public required string Group { get; init; }
    public required string Note { get; init; }
    public required int SortRank { get; init; }
    public double? ChaosValue { get; init; }
    public double? ExaltedValue { get; init; }
    public double? DivineValue { get; init; }
    public string? Icon { get; init; }
    public double RocPercent { get; init; }
    public double Roc24hPercent { get; init; }
    public double VolatilityPercent { get; init; }
    public bool IsAccelerating { get; init; }
    public double CompositeScore { get; init; }
    public TrendSignal? Signal { get; init; }
    public string? Reasoning { get; init; }
    public double[]? SparklineData { get; init; }
    public bool HasData => ChaosValue is > 0;
    public bool HasSparkline => SparklineData is { Length: >= 2 };
}
