namespace Sift.Data.Entities;

public class XpSessionEntity
{
    public int Id { get; set; }
    public required string CharacterName { get; set; }
    public required string League { get; set; }
    public string? Label { get; set; }
    public int StartLevel { get; set; }
    public int EndLevel { get; set; }
    public long StartXp { get; set; }
    public long EndXp { get; set; }
    public int Deaths { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
}
