namespace Sift.Data.Entities;

public class StashScanEntity
{
    public int Id { get; set; }
    public required string League { get; set; }
    public required string TabId { get; set; }
    public required string ItemHash { get; set; }
    public DateTimeOffset LastScanned { get; set; }
}
