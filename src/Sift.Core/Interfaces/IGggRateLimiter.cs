namespace Sift.Core.Interfaces;

public enum RequestPriority
{
    Low = 0,
    Normal = 1,
    High = 2
}

public record RateLimitTierInfo(int Used, int Limit, int PeriodSeconds);

public record RateLimitStatus(int Used, int Limit, int PeriodSeconds, bool IsThrottled, DateTimeOffset? BlockedUntil = null)
{
    public IReadOnlyList<RateLimitTierInfo> Tiers { get; init; } = [];
}

public record RuleRateLimitStatus(
    string RuleName,
    string FriendlyLabel,
    string RequestContext,
    int Used,
    int Limit,
    int PeriodSeconds,
    bool IsThrottled,
    DateTimeOffset? BlockedUntil,
    IReadOnlyList<RateLimitTierInfo> Tiers);

public interface IGggRateLimiter
{
    Task AcquireAsync(RequestPriority priority = RequestPriority.Normal, CancellationToken cancellationToken = default);
    RateLimitStatus CurrentStatus { get; }
    event Action<RateLimitStatus>? StatusChanged;
    IReadOnlyDictionary<string, RuleRateLimitStatus> RuleStatuses { get; }
    event Action<RuleRateLimitStatus>? RuleStatusChanged;
}
