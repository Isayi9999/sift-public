namespace Sift.Core.Models;

public record CurrencyExchangeStrategyOptions
{
    public string HaveCurrency { get; init; } = "Divine Orb";

    public double MinimumChaosValue { get; init; } = 0.1;

    public double EdgeBufferPercent { get; init; } = 3.0;

    public int MaxResults { get; init; } = 80;
}

public record CurrencyExchangePlan
{
    public required string WantCurrency { get; init; }

    public required string HaveCurrency { get; init; }

    public required double WantChaosValue { get; init; }

    public required double HaveChaosValue { get; init; }

    public required double FairHavePerWant { get; init; }

    public required string FairRatio { get; init; }

    public required string BuyThresholdOperator { get; init; }

    public required string BuyThresholdRatio { get; init; }

    public required string SellThresholdOperator { get; init; }

    public required string SellThresholdRatio { get; init; }

    public TrendSignal Signal { get; init; } = TrendSignal.Hold;

    public double TrendScore { get; init; }

    public double SevenDayChangePercent { get; init; }

    public string? WantIcon { get; init; }

    public string? HaveIcon { get; init; }

    public DateTimeOffset PricedAt { get; init; } = DateTimeOffset.UtcNow;
}

public record CurrencyExchangeOfferResult
{
    public required string WantCurrency { get; init; }

    public required string HaveCurrency { get; init; }

    public required string MarketRatio { get; init; }

    public required double MarketHavePerWant { get; init; }

    public required double FairHavePerWant { get; init; }

    public required double EdgePercent { get; init; }

    public required double EdgeBufferPercent { get; init; }

    public int? Stock { get; init; }

    public bool ShouldBuy => EdgePercent <= -EdgeBufferPercent;
}
