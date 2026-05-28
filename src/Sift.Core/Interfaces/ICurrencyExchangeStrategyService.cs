using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICurrencyExchangeStrategyService
{
    Task<IReadOnlyList<CurrencyExchangePlan>> GetPlansAsync(
        string league,
        CurrencyExchangeStrategyOptions? options = null,
        CancellationToken ct = default);
}
