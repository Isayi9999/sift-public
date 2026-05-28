namespace Sift.Data.Entities;

public class StashItemEntity
{
    public int Id { get; set; }
    public required string League { get; set; }
    public required string TabId { get; set; }
    public required string TabName { get; set; }
    public required string ItemId { get; set; }
    public required string Name { get; set; }
    public required string TypeLine { get; set; }
    public required string Rarity { get; set; }
    public int? ItemLevel { get; set; }
    public double ChaosValue { get; set; }
    public double? DivineValue { get; set; }
    public required string Source { get; set; }
    public required string Confidence { get; set; }
    public double? MinValue { get; set; }
    public double? MaxValue { get; set; }
    public string? Icon { get; set; }
    public DateTimeOffset ValuedAt { get; set; }
}
