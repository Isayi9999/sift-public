namespace Sift.Core.Models;

public record CurrencyTrend
{
    public required string CurrencyName { get; init; }
    public required double CurrentChaosValue { get; init; }
    public string? Icon { get; init; }

    public required double RocPercent { get; init; }

    public double Roc24hPercent { get; init; }

    public double VolatilityPercent { get; init; }

    public bool IsAccelerating { get; init; }

    public double[]? SparklineData { get; init; }
}

public record ScoredCurrency
{
    public required CurrencyTrend Trend { get; init; }

    public required double CompositeScore { get; init; }

    public required TrendSignal Signal { get; init; }

    public required string Reasoning { get; init; }
}

public enum TrendSignal
{
    StrongBuy,
    Buy,
    Hold,
    Sell,
    StrongSell
}
