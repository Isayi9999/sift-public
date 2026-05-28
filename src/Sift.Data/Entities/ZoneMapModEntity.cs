namespace Sift.Data.Entities;

public class ZoneMapModEntity
{
    public int Id { get; set; }
    public int ZoneVisitId { get; set; }
    public required string ModName { get; set; }
    public required string ModGroup { get; set; }
    public int StatId { get; set; }
    public int Value { get; set; }
}
