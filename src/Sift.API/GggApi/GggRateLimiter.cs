using Sift.Core.Interfaces;

namespace Sift.API.GggApi;

public class GggRateLimiter : IGggRateLimiter, IDisposable
{
    private readonly SemaphoreSlim _acquireGate = new(1, 1);
    private readonly object _stateLock = new();

    private Dictionary<string, RuleSnapshot> _rules = new();
    private int _requestsSinceSnapshot;
    private DateTimeOffset _snapshotTime = DateTimeOffset.MinValue;
    private DateTimeOffset _lastRequestTime = DateTimeOffset.MinValue;
    private readonly Dictionary<string, DateTimeOffset> _blockedContexts = new();

    private const int DefaultMaxHits = 30;
    private const int DefaultPeriodSeconds = 60;
    private static readonly TimeSpan MinSpacing = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan MaxPollInterval = TimeSpan.FromSeconds(5);

    internal static readonly Dictionary<string, string> ContextLabelMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["trade-search"] = "Trade Search",
        ["trade-fetch"] = "Trade Fetch",
        ["stash"] = "Stash",
        ["character"] = "Character",
        ["api"] = "API",
        ["unknown"] = "API"
    };

    public RateLimitStatus CurrentStatus { get; private set; } = new(0, DefaultMaxHits, DefaultPeriodSeconds, false);
    public event Action<RateLimitStatus>? StatusChanged;
    public event Action<RuleRateLimitStatus>? RuleStatusChanged;

    public IReadOnlyDictionary<string, RuleRateLimitStatus> RuleStatuses
    {
        get
        {
            lock (_stateLock)
            {
                var now = DateTimeOffset.UtcNow;
                PruneStaleRules(now);
                return BuildRuleStatuses(now);
            }
        }
    }

    public async Task AcquireAsync(
        RequestPriority priority = RequestPriority.Normal, CancellationToken cancellationToken = default)
    {
        while (true)
        {
            TimeSpan delay;
            RateLimitStatus? statusUpdate = null;

            await _acquireGate.WaitAsync(cancellationToken);
            try
            {
                lock (_stateLock)
                {
                    delay = CalculateDelay(priority);
                    if (delay <= TimeSpan.Zero)
                    {
                        var sinceLast = DateTimeOffset.UtcNow - _lastRequestTime;
                        if (sinceLast < MinSpacing)
                        {
                            delay = MinSpacing - sinceLast;
                        }
                        else
                        {
                            _requestsSinceSnapshot++;
                            _lastRequestTime = DateTimeOffset.UtcNow;

                            CurrentStatus = ComputeStatus();
                            if (_rules.Count == 0)
                                statusUpdate = CurrentStatus;

                            delay = TimeSpan.FromMilliseconds(-1);
                        }
                    }
                }
            }
            finally
            {
                _acquireGate.Release();
            }

            if (statusUpdate is not null)
                StatusChanged?.Invoke(statusUpdate);

            if (delay < TimeSpan.Zero)
                return;

            if (delay > TimeSpan.Zero)
            {
                var fullDelay = delay;
                var blockedStatus = CurrentStatus with
                {
                    IsThrottled = true,
                    BlockedUntil = DateTimeOffset.UtcNow + fullDelay
                };
                CurrentStatus = blockedStatus;
                StatusChanged?.Invoke(blockedStatus);

                while (fullDelay > TimeSpan.Zero)
                {
                    var chunk = fullDelay > MaxPollInterval ? MaxPollInterval : fullDelay;
                    await Task.Delay(chunk, cancellationToken);
                    fullDelay -= chunk;
                }
                continue;
            }
        }
    }

    internal void NotifyBlocked(TimeSpan duration, string requestContext = "unknown")
    {
        var blockedUntil = DateTimeOffset.UtcNow + duration;
        lock (_stateLock)
        {
            _blockedContexts[requestContext] = blockedUntil;
        }

        var blockedStatus = CurrentStatus with
        {
            IsThrottled = true,
            BlockedUntil = blockedUntil
        };
        CurrentStatus = blockedStatus;
        StatusChanged?.Invoke(blockedStatus);

        Dictionary<string, RuleRateLimitStatus> ruleStatuses;
        lock (_stateLock)
        {
            ruleStatuses = BuildRuleStatuses(DateTimeOffset.UtcNow);
        }
        if (ruleStatuses.TryGetValue(requestContext, out var rs))
            RuleStatusChanged?.Invoke(rs);
    }

    internal void UpdateFromHeaders(HttpResponseMessage response, string requestContext = "unknown")
    {
        if (!response.Headers.TryGetValues("X-Rate-Limit-Rules", out var rulesValues))
            return;

        var rules = rulesValues.FirstOrDefault()?.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (rules is null) return;

        var affectedContexts = new HashSet<string>();
        var ruleUpdates = new List<(string Key, RuleSnapshot Snapshot)>();

        foreach (var rule in rules)
        {
            var trimmedRule = rule.Trim();

            if (!response.Headers.TryGetValues($"X-Rate-Limit-{trimmedRule}", out var limitValues))
                continue;
            if (!response.Headers.TryGetValues($"X-Rate-Limit-{trimmedRule}-State", out var stateValues))
                continue;

            var limits = limitValues.FirstOrDefault()?.Split(',');
            var states = stateValues.FirstOrDefault()?.Split(',');
            if (limits is null || states is null) continue;

            var tiers = new List<RuleTierSnapshot>();
            for (var i = 0; i < Math.Min(limits.Length, states.Length); i++)
            {
                var limitParts = limits[i].Split(':');
                var stateParts = states[i].Split(':');

                if (limitParts.Length >= 2 && stateParts.Length >= 1
                    && int.TryParse(limitParts[0], out var maxHits)
                    && int.TryParse(limitParts[1], out var period)
                    && int.TryParse(stateParts[0], out var currentHits))
                {
                    tiers.Add(new RuleTierSnapshot(trimmedRule, maxHits, period, currentHits));
                }
            }

            if (tiers.Count == 0) continue;

            var compoundKey = $"{requestContext}:{trimmedRule}";
            var longestPeriod = tiers.Max(t => t.PeriodSeconds);
            ruleUpdates.Add((compoundKey, new RuleSnapshot(trimmedRule, requestContext, tiers, DateTimeOffset.UtcNow, longestPeriod)));
            affectedContexts.Add(requestContext);
        }

        if (affectedContexts.Count == 0) return;

        RateLimitStatus statusUpdate;
        Dictionary<string, RuleRateLimitStatus>? ruleStatuses = null;
        lock (_stateLock)
        {
            foreach (var (key, snapshot) in ruleUpdates)
                _rules[key] = snapshot;

            var now = DateTimeOffset.UtcNow;
            PruneStaleRules(now);

            foreach (var ctx in affectedContexts)
                _blockedContexts.Remove(ctx);
            _requestsSinceSnapshot = 0;
            _snapshotTime = now;
            statusUpdate = ComputeStatus();
            CurrentStatus = statusUpdate;
            ruleStatuses = BuildRuleStatuses(now);
        }

        StatusChanged?.Invoke(statusUpdate);

        foreach (var ctx in affectedContexts)
        {
            if (ruleStatuses.TryGetValue(ctx, out var ruleStatus))
                RuleStatusChanged?.Invoke(ruleStatus);
        }
    }

    private TimeSpan CalculateDelay(RequestPriority priority)
    {
        var threshold = priority switch
        {
            RequestPriority.High => 0.90,
            RequestPriority.Normal => 0.75,
            RequestPriority.Low => 0.60,
            _ => 0.75
        };
        var reservedSlots = priority switch
        {
            RequestPriority.High => 0,
            RequestPriority.Normal => 1,
            RequestPriority.Low => 2,
            _ => 1
        };

        var allTiers = _rules.Values.SelectMany(r => r.Tiers).ToList();

        if (allTiers.Count == 0)
        {
            var used = _requestsSinceSnapshot;
            var percentLimit = (int)(DefaultMaxHits * threshold);
            var reserveLimit = DefaultMaxHits - reservedSlots;
            var limit = Math.Min(percentLimit, reserveLimit);
            if (used >= limit)
                return TimeSpan.FromSeconds((double)DefaultPeriodSeconds / DefaultMaxHits);
            return TimeSpan.Zero;
        }

        var maxDelay = TimeSpan.Zero;
        var elapsed = DateTimeOffset.UtcNow - _snapshotTime;

        foreach (var tier in allTiers)
        {
            if (elapsed.TotalSeconds >= tier.PeriodSeconds)
                continue;

            var effectiveHits = tier.CurrentHits + _requestsSinceSnapshot;
            var percentLimit = (int)(tier.MaxHits * threshold);
            var reserveLimit = tier.MaxHits - reservedSlots;
            var limit = Math.Min(percentLimit, reserveLimit);

            if (effectiveHits >= limit)
            {
                var excess = effectiveHits - limit + 1;
                var avgSpacing = (double)tier.PeriodSeconds / tier.MaxHits;
                var estimatedWait = TimeSpan.FromSeconds(excess * avgSpacing);
                var remaining = TimeSpan.FromSeconds(tier.PeriodSeconds) - elapsed;
                var delay = estimatedWait < remaining ? estimatedWait : remaining;
                if (delay > maxDelay)
                    maxDelay = delay;
            }
        }

        return maxDelay;
    }

    private RateLimitStatus ComputeStatus()
    {
        var elapsed = DateTimeOffset.UtcNow - _snapshotTime;
        var allTiers = _rules.Values.SelectMany(r => r.Tiers).ToList();

        if (allTiers.Count == 0)
        {
            return new RateLimitStatus(
                _requestsSinceSnapshot, DefaultMaxHits, DefaultPeriodSeconds, false);
        }

        var tightest = allTiers[0];
        var highestRatio = 0.0;
        var tierInfos = new List<RateLimitTierInfo>();

        foreach (var tier in allTiers)
        {
            var effectiveHits = elapsed.TotalSeconds >= tier.PeriodSeconds
                ? _requestsSinceSnapshot
                : tier.CurrentHits + _requestsSinceSnapshot;

            tierInfos.Add(new RateLimitTierInfo(effectiveHits, tier.MaxHits, tier.PeriodSeconds));

            if (elapsed.TotalSeconds >= tier.PeriodSeconds)
                continue;

            var ratio = (double)effectiveHits / tier.MaxHits;
            if (ratio > highestRatio)
            {
                highestRatio = ratio;
                tightest = tier;
            }
        }

        var used = elapsed.TotalSeconds >= tightest.PeriodSeconds
            ? _requestsSinceSnapshot
            : tightest.CurrentHits + _requestsSinceSnapshot;

        return new RateLimitStatus(
            used, tightest.MaxHits, tightest.PeriodSeconds, highestRatio >= 0.60)
        {
            Tiers = tierInfos
        };
    }

    private Dictionary<string, RuleRateLimitStatus> BuildRuleStatuses(DateTimeOffset now)
    {
        var byContext = _rules.Values.GroupBy(r => r.RequestContext);
        var result = new Dictionary<string, RuleRateLimitStatus>();

        foreach (var group in byContext)
        {
            var context = group.Key;
            var allTiers = group.SelectMany(r => r.Tiers).ToList();
            if (allTiers.Count == 0) continue;

            // For display: use the longest-period tier (overall rate budget).
            // Short burst tiers (e.g. 6/5s) refill quickly — the long tier
            // (e.g. 30/60s) is what users think of as "the limit".
            var display = allTiers.OrderByDescending(t => t.PeriodSeconds).First();
            var tierInfos = new List<RateLimitTierInfo>();
            var highestRatio = 0.0;

            foreach (var tier in allTiers)
            {
                var snapshot = group.First(r => r.Tiers.Contains(tier));
                var effectiveHits = GetAgedHits(snapshot, tier, now);
                tierInfos.Add(new RateLimitTierInfo(effectiveHits, tier.MaxHits, tier.PeriodSeconds));

                var ratio = (double)effectiveHits / tier.MaxHits;
                if (ratio > highestRatio)
                    highestRatio = ratio;
            }

            var displaySnapshot = group.First(r => r.Tiers.Contains(display));
            var used = GetAgedHits(displaySnapshot, display, now);

            var friendlyLabel = ContextLabelMap.TryGetValue(context, out var label)
                ? label
                : TitleCase(context);

            var isThrottled = highestRatio >= 0.60;
            DateTimeOffset? blockedUntil = null;
            if (_blockedContexts.TryGetValue(context, out var until) && until > DateTimeOffset.UtcNow)
            {
                blockedUntil = until;
                isThrottled = true;
            }

            result[context] = new RuleRateLimitStatus(
                context, friendlyLabel, context,
                used, display.MaxHits, display.PeriodSeconds,
                isThrottled, blockedUntil, tierInfos);
        }

        return result;
    }

    private void PruneStaleRules(DateTimeOffset now)
    {
        var staleKeys = _rules
            .Where(kvp => (now - kvp.Value.LastSeen).TotalSeconds > 2 * kvp.Value.LongestPeriod)
            .Select(kvp => kvp.Key)
            .ToList();

        foreach (var key in staleKeys)
            _rules.Remove(key);
    }

    private static int GetAgedHits(RuleSnapshot snapshot, RuleTierSnapshot tier, DateTimeOffset now)
    {
        var elapsed = now - snapshot.LastSeen;
        return elapsed.TotalSeconds >= tier.PeriodSeconds ? 0 : tier.CurrentHits;
    }

    private static string TitleCase(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return rawName;
        var parts = rawName.Split('-', '_');
        return string.Join(" ", parts.Select(p =>
            p.Length == 0 ? p : char.ToUpper(p[0]) + p[1..]));
    }

    public void Dispose() => _acquireGate.Dispose();
}

internal record RuleTierSnapshot(string RuleName, int MaxHits, int PeriodSeconds, int CurrentHits);
internal record RuleSnapshot(string RuleName, string RequestContext, List<RuleTierSnapshot> Tiers, DateTimeOffset LastSeen, int LongestPeriod);
