namespace Sift.Data.Entities;

public class ZoneVisitEntity
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public required string ZoneName { get; set; }
    public int AreaLevel { get; set; }
    public int PlayerLevel { get; set; }
    public long InstanceId { get; set; }
    public long EntryXp { get; set; }
    public long? ExitXp { get; set; }
    public int Deaths { get; set; }
    public bool Completed { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset EnteredAt { get; set; }
    public DateTimeOffset? ExitedAt { get; set; }
}
