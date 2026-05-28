using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ISpreadEstimator
{
    SpreadEstimate Estimate(ExchangeRate rate);

    double EstimateTotalSpread(ArbitrageOpportunity opportunity, ExchangeRateMatrix matrix);
}
