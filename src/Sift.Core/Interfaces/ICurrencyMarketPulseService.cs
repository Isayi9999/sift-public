using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICurrencyMarketPulseService
{
    Task<CurrencyMarketPulseSnapshot> GetPulseAsync(string league, CancellationToken ct = default);
}
