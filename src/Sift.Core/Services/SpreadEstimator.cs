using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class SpreadEstimator : ISpreadEstimator
{
    private const double HighVolumeThreshold = 50;
    private const double MediumVolumeThreshold = 10;

    private const double HighLiquiditySpread = 1.0;
    private const double MediumLiquiditySpread = 3.0;
    private const double LowLiquiditySpread = 8.0;

    public SpreadEstimate Estimate(ExchangeRate rate)
    {
        var volume = rate.Volume ?? 0;

        var (spread, tier) = volume switch
        {
            >= HighVolumeThreshold => (HighLiquiditySpread, LiquidityTier.High),
            >= MediumVolumeThreshold => (MediumLiquiditySpread, LiquidityTier.Medium),
            _ => (LowLiquiditySpread, LiquidityTier.Low)
        };

        return new SpreadEstimate
        {
            Rate = rate,
            SpreadPercent = spread,
            Liquidity = tier
        };
    }

    public double EstimateTotalSpread(ArbitrageOpportunity opportunity, ExchangeRateMatrix matrix)
    {
        var totalSpread = 0.0;

        for (var i = 0; i < opportunity.Path.Count - 1; i++)
        {
            var rate = matrix.GetRate(opportunity.Path[i], opportunity.Path[i + 1]);
            if (rate is null) continue;

            var estimate = Estimate(rate);
            totalSpread += estimate.SpreadPercent;
        }

        return totalSpread;
    }
}
