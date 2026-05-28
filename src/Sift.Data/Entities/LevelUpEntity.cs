namespace Sift.Data.Entities;

public class LevelUpEntity
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public int Level { get; set; }
    public long Experience { get; set; }
    public DateTimeOffset Timestamp { get; set; }
}
