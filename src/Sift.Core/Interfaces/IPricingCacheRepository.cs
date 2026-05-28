using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IPricingCacheRepository
{
    Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(string league, PricingCategory category, CancellationToken ct = default);
    Task SaveEntriesAsync(string league, PricingCategory category, IReadOnlyList<CachedPriceEntry> entries, CancellationToken ct = default);
    Task<DateTimeOffset?> GetLastFetchTimeAsync(string league, PricingCategory category, CancellationToken ct = default);
}

public record CachedPriceEntry
{
    public required string Name { get; init; }
    public required double ChaosValue { get; init; }
    public double? DivineValue { get; init; }
    public int? ListingCount { get; init; }
    public string? DetailsId { get; init; }
    public string? Icon { get; init; }
    public double[]? SparklineData { get; init; }
    public double? TotalChange { get; init; }
    public string? NinjaId { get; init; }
    public string? NinjaCategory { get; init; }
    public string? PrimaryCurrency { get; init; }
    public string? SecondaryCurrency { get; init; }
    public double? ExaltedPerDivine { get; init; }
    public double? ChaosPerDivine { get; init; }
    public double? PrimaryValue { get; init; }
    public double? VolumePrimaryValue { get; init; }
    public string? MaxVolumeCurrency { get; init; }
    public double? MaxVolumeRate { get; init; }
}
