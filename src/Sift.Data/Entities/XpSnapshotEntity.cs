namespace Sift.Data.Entities;

public class XpSnapshotEntity
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public long Experience { get; set; }
    public int Level { get; set; }
    public string? Zone { get; set; }
    public DateTimeOffset Timestamp { get; set; }
}
