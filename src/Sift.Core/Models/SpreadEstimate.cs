namespace Sift.Core.Models;

public record SpreadEstimate
{
    public required ExchangeRate Rate { get; init; }

    public required double SpreadPercent { get; init; }

    public required LiquidityTier Liquidity { get; init; }

    public double NetProfitPercent(double grossProfitPercent) =>
        grossProfitPercent - SpreadPercent;
}

public enum LiquidityTier
{
    High,
    Medium,
    Low
}
