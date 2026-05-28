using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ITrendAdvisor
{
    Task<IReadOnlyList<ScoredCurrency>> GetScoredCurrenciesAsync(string league, CancellationToken ct = default);
}
