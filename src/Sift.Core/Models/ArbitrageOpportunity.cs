namespace Sift.Core.Models;

public record ArbitrageOpportunity
{
    public required IReadOnlyList<string> Path { get; init; }

    public required IReadOnlyList<double> Rates { get; init; }

    public required double ProductOfRates { get; init; }

    public double ProfitPercent => (ProductOfRates - 1.0) * 100.0;

    public int HopCount => Path.Count - 1;

    public required string Source { get; init; }

    public DateTimeOffset DetectedAt { get; init; } = DateTimeOffset.UtcNow;
}

public record CurrencyMomentum
{
    public required string CurrencyName { get; init; }
    public required double ChaosValue { get; init; }

    public required double TotalChangePercent { get; init; }

    public double[]? SparklineData { get; init; }

    public string? Icon { get; init; }
}
