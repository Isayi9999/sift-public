using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICurrencyArbitrageScanner
{
    Task<CurrencyArbitrageSnapshot> ScanAsync(
        string league,
        CurrencyArbitrageOptions? options = null,
        CancellationToken ct = default);
}
