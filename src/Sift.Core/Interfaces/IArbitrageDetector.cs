using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IArbitrageDetector
{
    List<ArbitrageOpportunity> FindArbitrageLoops(
        ExchangeRateMatrix matrix,
        int maxHops = 4,
        double minProfitPercent = 0.5,
        int maxResults = 50,
        CancellationToken ct = default);

    Task<IReadOnlyList<CurrencyMomentum>> GetMomentumRankingAsync(
        string league, CancellationToken ct = default);
}
