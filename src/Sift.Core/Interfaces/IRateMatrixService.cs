using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IRateMatrixService
{
    Task<ExchangeRateMatrix> BuildMatrixAsync(string league, CancellationToken ct = default);
}
