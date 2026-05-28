namespace Sift.Core.Models;

public sealed record CurrencyArbitrageOptions
{
    public string StartingCurrency { get; init; } = "Divine Orb";
    public string TargetCurrency { get; init; } = "Divine Orb";
    public double MinProfitPercent { get; init; } = 15.0;
    public double MaxProfitPercent { get; init; } = 1000.0;
    public double MaxRecipeProfitPercent { get; init; } = 75.0;
    public double MinVolume { get; init; } = 1.0;
    public double MaxFillRatio { get; init; } = 0.20;
    public double MaxGoldCost { get; init; } = 100_000.0;
    public double MaxQuoteChangePercent { get; init; } = 35.0;
    public int MaxResults { get; init; } = 30;
    public int MaxItemsToInspect { get; init; } = 120;
    public int MaxConcurrentQuoteRequests { get; init; } = 4;
    public bool IncludeLowVolume { get; init; }
}

public sealed record CurrencyArbitrageSnapshot
{
    public required string League { get; init; }
    public string StartingCurrency { get; init; } = "Divine Orb";
    public string TargetCurrency { get; init; } = "Divine Orb";
    public DateTimeOffset ScannedAt { get; init; }
    public double? ExaltedPerDivine { get; init; }
    public double? ChaosPerDivine { get; init; }
    public int ItemsAvailable { get; init; }
    public int ItemsInspected { get; init; }
    public IReadOnlyList<string> AvailableCurrencies { get; init; } = [];
    public IReadOnlyList<CurrencyArbitrageOpportunity> Opportunities { get; init; } = [];
    public IReadOnlyList<CurrencyArbitrageRecipe> Recipes { get; init; } = [];
}

public sealed record CurrencyArbitrageOpportunity
{
    public required string Id { get; init; }
    public required string ItemName { get; init; }
    public required PricingCategory Category { get; init; }
    public required string RouteKind { get; init; }
    public required string OtherCurrencyName { get; init; }
    public string RouteLabel { get; init; } = "";
    public string? ItemIcon { get; init; }
    public string? DetailsUrl { get; init; }
    public double DivinePrice { get; init; }
    public double OtherPrice { get; init; }
    public double BaselineOtherPerDivine { get; init; }
    public double ImpliedOtherPerDivine { get; init; }
    public double Edge { get; init; }
    public double VolumeDivineLeg { get; init; }
    public double VolumeOtherLeg { get; init; }
    public double VolumeMin { get; init; }
    public double FillRatio { get; init; }
    public double EstimatedGoldCost { get; init; }
    public double DivinePer100KGold { get; init; }
    public double QuoteChangePercent { get; init; }
    public double StartingDivine { get; init; }
    public string StartingCurrencyName { get; init; } = "Divine Orb";
    public string TargetCurrencyName { get; init; } = "Divine Orb";
    public double StartingAmount { get; init; }
    public double EndingAmount { get; init; }
    public double ProfitAmount { get; init; }
    public int ItemQuantity { get; init; }
    public double ProfitRating { get; init; }
    public double ExecutionRating { get; init; }
    public double Overall { get; init; }
    public required string Playbook { get; init; }
    public string Source { get; init; } = "poe.ninja";
    public DateTimeOffset PricedAt { get; init; }

    public double ProfitPercent => Edge * 100.0;
}

public sealed record CurrencyArbitrageRecipe
{
    public required string Id { get; init; }
    public required PricingCategory Category { get; init; }
    public required string LowerTierName { get; init; }
    public required string HigherTierName { get; init; }
    public string? LowerIcon { get; init; }
    public string? HigherIcon { get; init; }
    public double LowerDivinePrice { get; init; }
    public double HigherDivinePrice { get; init; }
    public double CostDivine { get; init; }
    public double ProfitDivine { get; init; }
    public double VolumeMin { get; init; }
    public double ProfitPercent { get; init; }
    public required string Playbook { get; init; }
}

public sealed record CurrencyArbitrageQuote
{
    public double? DivinePerItem { get; init; }
    public double? ExaltedPerItem { get; init; }
    public double? ChaosPerItem { get; init; }
    public double DivineVolume { get; init; }
    public double ExaltedVolume { get; init; }
    public double ChaosVolume { get; init; }
    public double DivineChangePercent { get; init; }
    public double ExaltedChangePercent { get; init; }
    public double ChaosChangePercent { get; init; }
    public string Source { get; init; } = "poe.ninja";
}
