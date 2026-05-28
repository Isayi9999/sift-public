namespace Sift.Data.Entities;

public class UnknownInventoryItemEntity
{
    public int Id { get; set; }
    public required string CharacterName { get; set; }
    public required string League { get; set; }
    public string? ZoneName { get; set; }
    public int AreaLevel { get; set; }
    public required string ItemId { get; set; }
    public required string DisplayName { get; set; }
    public int StackSize { get; set; }
    public int? LastQuantityDelta { get; set; }
    public int TotalQuantityDelta { get; set; }
    public int ObservationCount { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
}
