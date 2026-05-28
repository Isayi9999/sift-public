namespace Sift.Core.Models;

public record PriceEstimate
{
    public required string Source { get; init; }
    public required double ChaosValue { get; init; }
    public double? DivineValue { get; init; }
    public int? ListingCount { get; init; }
    public string? DetailsUrl { get; init; }
    public DateTimeOffset FetchedAt { get; init; }
    public double[]? SparklineData { get; init; }
    public double? TotalChange { get; init; }
}
