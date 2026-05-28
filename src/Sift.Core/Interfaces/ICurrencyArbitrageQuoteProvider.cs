using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICurrencyArbitrageQuoteProvider
{
    Task<CurrencyArbitrageQuote?> GetQuoteAsync(
        string league,
        PricingCategory category,
        CachedPriceEntry entry,
        CancellationToken ct = default);
}
