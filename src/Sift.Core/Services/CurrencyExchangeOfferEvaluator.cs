using System.Globalization;
using Sift.Core.Models;

namespace Sift.Core.Services;

public static class CurrencyExchangeOfferEvaluator
{
    public static bool TryParseMarketRatio(string text, out double havePerWant)
    {
        havePerWant = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var cleaned = text.Trim().Replace(" ", "");
        var parts = cleaned.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 1)
        {
            return TryParseNumber(parts[0], out havePerWant) && havePerWant > 0;
        }

        if (parts.Length != 2)
            return false;

        if (!TryParseNumber(parts[0], out var wantAmount) ||
            !TryParseNumber(parts[1], out var haveAmount) ||
            wantAmount <= 0 ||
            haveAmount <= 0)
            return false;

        havePerWant = haveAmount / wantAmount;
        return double.IsFinite(havePerWant) && havePerWant > 0;
    }

    public static CurrencyExchangeOfferResult Evaluate(
        CurrencyExchangePlan plan,
        string marketRatioText,
        int? stock,
        double edgeBufferPercent)
    {
        if (!TryParseMarketRatio(marketRatioText, out var marketHavePerWant))
            throw new ArgumentException("Invalid market ratio.", nameof(marketRatioText));

        var edgePercent = ((marketHavePerWant / plan.FairHavePerWant) - 1.0) * 100.0;

        return new CurrencyExchangeOfferResult
        {
            WantCurrency = plan.WantCurrency,
            HaveCurrency = plan.HaveCurrency,
            MarketRatio = CurrencyExchangeStrategyService.FormatMarketRatio(marketHavePerWant),
            MarketHavePerWant = marketHavePerWant,
            FairHavePerWant = plan.FairHavePerWant,
            EdgePercent = edgePercent,
            EdgeBufferPercent = Math.Max(0.0, edgeBufferPercent),
            Stock = stock
        };
    }

    private static bool TryParseNumber(string text, out double value)
    {
        text = text.Trim();
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
        {
            return true;
        }

        return double.TryParse(text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
