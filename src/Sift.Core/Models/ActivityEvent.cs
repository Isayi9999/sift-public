namespace Sift.Core.Models;

public abstract record ActivityEvent(DateTimeOffset Timestamp)
{
    public record ZoneChange(DateTimeOffset Timestamp, string ZoneName, string? PreviousZone, long XpGainedInPreviousZone = 0)
        : ActivityEvent(Timestamp);

    public record Death(DateTimeOffset Timestamp, string? Zone, long XpLost)
        : ActivityEvent(Timestamp);

    public record LevelUp(DateTimeOffset Timestamp, int NewLevel)
        : ActivityEvent(Timestamp);

    public record MapCompleted(DateTimeOffset Timestamp, string ZoneName)
        : ActivityEvent(Timestamp);

    public record CurrencyDelta(DateTimeOffset Timestamp, int ZoneVisitId)
        : ActivityEvent(Timestamp);

    public record SessionStart(DateTimeOffset Timestamp, string CharacterName, string? SessionLabel = null)
        : ActivityEvent(Timestamp);

    public record SessionEnd(DateTimeOffset Timestamp, long TotalXpGained, TimeSpan Duration)
        : ActivityEvent(Timestamp);
}
