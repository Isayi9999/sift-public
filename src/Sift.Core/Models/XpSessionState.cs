namespace Sift.Core.Models;

public record XpSessionState
{
    public required string CharacterName { get; init; }
    public string? SessionLabel { get; init; }
    public int Level { get; init; }
    public long SessionStartXp { get; init; }
    public long CurrentXp { get; init; }
    public long XpGainedThisSession { get; init; }
    public double XpPerHour { get; init; }
    public double MappingXpPerHour { get; init; }
    public DateTimeOffset SessionStart { get; init; }
    public TimeSpan Elapsed { get; init; }
    public int Deaths { get; init; }
    public double PercentToNextLevel { get; init; }
    public TimeSpan? EstimatedTimeToLevel { get; init; }
}
