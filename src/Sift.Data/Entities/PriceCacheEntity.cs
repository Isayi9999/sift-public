namespace Sift.Data.Entities;

public class PriceCacheEntity
{
    public int Id { get; set; }
    public required string League { get; set; }
    public required string Category { get; set; }
    public required string ItemName { get; set; }
    public double ChaosValue { get; set; }
    public double? DivineValue { get; set; }
    public int? ListingCount { get; set; }
    public string? DetailsId { get; set; }
    public string? Icon { get; set; }
    public string? SparklineJson { get; set; }
    public double? TotalChange { get; set; }
    public string? NinjaId { get; set; }
    public string? NinjaCategory { get; set; }
    public string? PrimaryCurrency { get; set; }
    public string? SecondaryCurrency { get; set; }
    public double? ExaltedPerDivine { get; set; }
    public double? ChaosPerDivine { get; set; }
    public double? PrimaryValue { get; set; }
    public double? VolumePrimaryValue { get; set; }
    public string? MaxVolumeCurrency { get; set; }
    public double? MaxVolumeRate { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}
