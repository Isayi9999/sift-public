using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IPricingDataService
{
    Task InitializeAsync(string league, CancellationToken ct = default);
    Task<PriceEstimate?> GetEstimateAsync(ParsedItem item, string league, CancellationToken ct = default);
}
