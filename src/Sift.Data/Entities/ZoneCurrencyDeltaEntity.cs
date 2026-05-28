namespace Sift.Data.Entities;

public class ZoneCurrencyDeltaEntity
{
    public int Id { get; set; }
    public int ZoneVisitId { get; set; }
    public required string ItemId { get; set; }
    public required string DisplayName { get; set; }
    public int QuantityDelta { get; set; }
}
