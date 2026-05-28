using System.Net;
using Sift.API.GggApi;
using Sift.Core.Interfaces;
using Xunit;

namespace Sift.API.Tests;

public class GggRateLimiterTests
{
    private static HttpResponseMessage CreateResponseWithHeaders(
        int maxHits, int periodSeconds, int currentHits, string rule = "account")
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("X-Rate-Limit-Rules", rule);
        response.Headers.Add($"X-Rate-Limit-{rule}", $"{maxHits}:{periodSeconds}:60");
        response.Headers.Add($"X-Rate-Limit-{rule}-State", $"{currentHits}:{periodSeconds}:0");
        return response;
    }

    [Fact]
    public void UpdateFromHeaders_ParsesRulesCorrectly()
    {
        var limiter = new GggRateLimiter();
        var response = CreateResponseWithHeaders(45, 60, 12);

        limiter.UpdateFromHeaders(response);

        Assert.Equal(12, limiter.CurrentStatus.Used);
        Assert.Equal(45, limiter.CurrentStatus.Limit);
        Assert.Equal(60, limiter.CurrentStatus.PeriodSeconds);
    }

    [Fact]
    public void UpdateFromHeaders_NoHeaders_NoException()
    {
        var limiter = new GggRateLimiter();
        var response = new HttpResponseMessage(HttpStatusCode.OK);

        limiter.UpdateFromHeaders(response);

        Assert.Equal(0, limiter.CurrentStatus.Used);
        Assert.Equal(30, limiter.CurrentStatus.Limit);
    }

    [Fact]
    public void UpdateFromHeaders_MultipleRules_TracksTightest()
    {
        var limiter = new GggRateLimiter();
        var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("X-Rate-Limit-Rules", "account,ip");
        response.Headers.Add("X-Rate-Limit-account", "45:60:60");
        response.Headers.Add("X-Rate-Limit-account-State", "40:60:0");
        response.Headers.Add("X-Rate-Limit-ip", "300:60:60");
        response.Headers.Add("X-Rate-Limit-ip-State", "5:60:0");

        limiter.UpdateFromHeaders(response);

        Assert.Equal(40, limiter.CurrentStatus.Used);
        Assert.Equal(45, limiter.CurrentStatus.Limit);
    }

    [Fact]
    public void UpdateFromHeaders_MultiTierRule()
    {
        var limiter = new GggRateLimiter();
        var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("X-Rate-Limit-Rules", "account");
        response.Headers.Add("X-Rate-Limit-account", "45:60:60,240:120:900");
        response.Headers.Add("X-Rate-Limit-account-State", "10:60:0,50:120:0");

        limiter.UpdateFromHeaders(response);

        Assert.Equal(10, limiter.CurrentStatus.Used);
        Assert.Equal(45, limiter.CurrentStatus.Limit);
    }

    [Fact]
    public async Task AcquireAsync_UnderLimit_ReturnsImmediately()
    {
        var limiter = new GggRateLimiter();
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 5));

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await limiter.AcquireAsync(RequestPriority.Normal, cts.Token);

        Assert.Equal(6, limiter.CurrentStatus.Used);
    }

    [Fact]
    public async Task AcquireAsync_HighPriority_AllowsMoreRequests()
    {
        var limiter = new GggRateLimiter();

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(40, 60, 30));

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        await limiter.AcquireAsync(RequestPriority.High, cts.Token);
        Assert.Equal(31, limiter.CurrentStatus.Used);
    }

    [Fact]
    public async Task AcquireAsync_LowPriority_ThrottlesEarlier()
    {
        var limiter = new GggRateLimiter();

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(40, 60, 25));

        var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => limiter.AcquireAsync(RequestPriority.Low, cts.Token));
    }

    [Fact]
    public async Task AcquireAsync_DefaultLimits_BeforeHeaders()
    {
        var limiter = new GggRateLimiter();

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await limiter.AcquireAsync(RequestPriority.Normal, cts.Token);

        Assert.Equal(1, limiter.CurrentStatus.Used);
        Assert.Equal(30, limiter.CurrentStatus.Limit);
    }

    [Fact]
    public async Task AcquireAsync_RespectsMinSpacing()
    {
        var limiter = new GggRateLimiter();
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 0));

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var start = DateTimeOffset.UtcNow;

        await limiter.AcquireAsync(RequestPriority.High, cts.Token);
        await limiter.AcquireAsync(RequestPriority.High, cts.Token);
        await limiter.AcquireAsync(RequestPriority.High, cts.Token);

        var elapsed = DateTimeOffset.UtcNow - start;

        Assert.True(elapsed >= TimeSpan.FromMilliseconds(400),
            $"Expected >= 400ms spacing, got {elapsed.TotalMilliseconds}ms");
        Assert.Equal(3, limiter.CurrentStatus.Used);
    }

    [Fact]
    public async Task StatusChanged_FiresOnAcquire_BeforeHeaders()
    {

        var limiter = new GggRateLimiter();

        RateLimitStatus? received = null;
        limiter.StatusChanged += s => received = s;

        await limiter.AcquireAsync(RequestPriority.Normal, CancellationToken.None);

        Assert.NotNull(received);
        Assert.Equal(1, received.Used);
    }

    [Fact]
    public async Task AcquireAsync_WithHeaders_DoesNotFireStatusChanged()
    {

        var limiter = new GggRateLimiter();
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 5));

        RateLimitStatus? received = null;
        limiter.StatusChanged += s => received = s;

        await limiter.AcquireAsync(RequestPriority.Normal, CancellationToken.None);

        Assert.Null(received);
    }

    [Fact]
    public void StatusChanged_FiresOnHeaderUpdate()
    {
        var limiter = new GggRateLimiter();

        RateLimitStatus? received = null;
        limiter.StatusChanged += s => received = s;

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 20));

        Assert.NotNull(received);
        Assert.Equal(20, received.Used);
        Assert.Equal(45, received.Limit);
    }

    [Fact]
    public async Task UpdateFromHeaders_ResetsRequestCount()
    {
        var limiter = new GggRateLimiter();
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 0));

        await limiter.AcquireAsync(RequestPriority.High, CancellationToken.None);
        await limiter.AcquireAsync(RequestPriority.High, CancellationToken.None);
        Assert.Equal(2, limiter.CurrentStatus.Used);

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 10));
        Assert.Equal(10, limiter.CurrentStatus.Used);
    }

    [Fact]
    public async Task AcquireAsync_ConcurrentCallers_SerializeCorrectly()
    {
        var limiter = new GggRateLimiter();
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 0));

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var tasks = Enumerable.Range(0, 5)
            .Select(_ => limiter.AcquireAsync(RequestPriority.High, cts.Token))
            .ToList();

        await Task.WhenAll(tasks);

        Assert.Equal(5, limiter.CurrentStatus.Used);
    }

    [Fact]
    public void DifferentContexts_PreservedAcrossUpdates()
    {
        var limiter = new GggRateLimiter();

        var tradeResponse = CreateResponseWithHeaders(45, 60, 12, "account");
        limiter.UpdateFromHeaders(tradeResponse, "trade-search");

        var stashResponse = CreateResponseWithHeaders(30, 60, 5, "account");
        limiter.UpdateFromHeaders(stashResponse, "stash");

        var statuses = limiter.RuleStatuses;
        Assert.Equal(2, statuses.Count);
        Assert.True(statuses.ContainsKey("trade-search"));
        Assert.True(statuses.ContainsKey("stash"));
        Assert.Equal(12, statuses["trade-search"].Used);
        Assert.Equal(5, statuses["stash"].Used);
    }

    [Fact]
    public void SameRuleName_SameContext_UpdatesInPlace()
    {
        var limiter = new GggRateLimiter();

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 10, "account"), "stash");
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 20, "account"), "stash");

        var statuses = limiter.RuleStatuses;
        Assert.Single(statuses);
        Assert.Equal(20, statuses["stash"].Used);
    }

    [Fact]
    public void StaleRule_PrunedAfterTwicePeriod()
    {
        var limiter = new GggRateLimiter();

        var response1 = new HttpResponseMessage(HttpStatusCode.OK);
        response1.Headers.Add("X-Rate-Limit-Rules", "stale-rule");
        response1.Headers.Add("X-Rate-Limit-stale-rule", "10:1:60");
        response1.Headers.Add("X-Rate-Limit-stale-rule-State", "5:1:0");
        limiter.UpdateFromHeaders(response1, "test");

        Assert.Single(limiter.RuleStatuses);

        Thread.Sleep(2100);

        var response2 = CreateResponseWithHeaders(45, 60, 1, "other-rule");
        limiter.UpdateFromHeaders(response2, "other");

        Assert.DoesNotContain("test", limiter.RuleStatuses.Keys);
        Assert.Contains("other", limiter.RuleStatuses.Keys);
    }

    [Fact]
    public void CurrentStatus_AggregatesTightestAcrossContexts()
    {
        var limiter = new GggRateLimiter();

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 10, "account"), "stash");
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(20, 60, 18, "account"), "character");

        Assert.Equal(18, limiter.CurrentStatus.Used);
        Assert.Equal(20, limiter.CurrentStatus.Limit);
    }

    [Theory]
    [InlineData("https://www.pathofexile.com/api/trade2/search/poe2/Standard", "trade-search")]
    [InlineData("https://www.pathofexile.com/api/trade2/fetch/abc123", "trade-fetch")]
    [InlineData("https://www.pathofexile.com/api/stash/abc", "stash")]
    [InlineData("https://api.pathofexile.com/character/poe2", "character")]
    [InlineData("https://www.pathofexile.com/api/something-else", "api")]
    public void DeriveContext_MapsUriPatterns(string url, string expected)
    {
        var result = RateLimitHandler.DeriveContext(new Uri(url));
        Assert.Equal(expected, result);
    }

    [Fact]
    public void DeriveContext_NullUri_ReturnsApi()
    {
        Assert.Equal("api", RateLimitHandler.DeriveContext(null));
    }

    [Fact]
    public void RuleStatusChanged_FiresWithCorrectData()
    {
        var limiter = new GggRateLimiter();
        RuleRateLimitStatus? received = null;
        limiter.RuleStatusChanged += s => received = s;

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 20, "account"), "trade-search");

        Assert.NotNull(received);
        Assert.Equal("trade-search", received.RuleName);
        Assert.Equal("Trade Search", received.FriendlyLabel);
        Assert.Equal("trade-search", received.RequestContext);
        Assert.Equal(20, received.Used);
        Assert.Equal(45, received.Limit);
    }

    [Fact]
    public void RuleStatuses_GroupsByContext_ShowsTightest()
    {
        var limiter = new GggRateLimiter();

        var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("X-Rate-Limit-Rules", "account,ip");
        response.Headers.Add("X-Rate-Limit-account", "45:60:60");
        response.Headers.Add("X-Rate-Limit-account-State", "12:60:0");
        response.Headers.Add("X-Rate-Limit-ip", "300:60:60");
        response.Headers.Add("X-Rate-Limit-ip-State", "5:60:0");

        limiter.UpdateFromHeaders(response, "trade-search");

        var statuses = limiter.RuleStatuses;
        Assert.Single(statuses);
        Assert.Equal("Trade Search", statuses["trade-search"].FriendlyLabel);
        Assert.Equal(12, statuses["trade-search"].Used);
        Assert.Equal(45, statuses["trade-search"].Limit);
    }

    [Fact]
    public void SharedRuleNames_DifferentEndpoints_ShowSeparately()
    {
        var limiter = new GggRateLimiter();

        // Stash: account rule with 45/60s limit
        var stashResponse = CreateResponseWithHeaders(45, 60, 5, "account");
        limiter.UpdateFromHeaders(stashResponse, "stash");

        // Character: account rule with 3/10s limit
        var charResponse = CreateResponseWithHeaders(3, 10, 1, "account");
        limiter.UpdateFromHeaders(charResponse, "character");

        var statuses = limiter.RuleStatuses;
        Assert.Equal(2, statuses.Count);
        Assert.Equal("Stash", statuses["stash"].FriendlyLabel);
        Assert.Equal("Character", statuses["character"].FriendlyLabel);
        // Each context shows its own limit independently
        Assert.Equal(5, statuses["stash"].Used);
        Assert.Equal(45, statuses["stash"].Limit);
        Assert.Equal(1, statuses["character"].Used);
        Assert.Equal(3, statuses["character"].Limit);
    }

    [Fact]
    public void RuleStatuses_AgeEachEndpointIndependently()
    {
        var limiter = new GggRateLimiter();

        limiter.UpdateFromHeaders(CreateResponseWithHeaders(2, 1, 2, "account"), "character");
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(60, 60, 10, "account"), "trade-search");

        Thread.Sleep(1100);

        var statuses = limiter.RuleStatuses;
        Assert.Equal(0, statuses["character"].Used);
        Assert.Equal(10, statuses["trade-search"].Used);
    }

    [Fact]
    public void RuleStatuses_AgeEachTierByItsOwnWindow()
    {
        var limiter = new GggRateLimiter();
        var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.Add("X-Rate-Limit-Rules", "account");
        response.Headers.Add("X-Rate-Limit-account", "2:1:60,60:60:60");
        response.Headers.Add("X-Rate-Limit-account-State", "2:1:0,10:60:0");

        limiter.UpdateFromHeaders(response, "trade-search");

        Thread.Sleep(1100);

        var status = limiter.RuleStatuses["trade-search"];
        Assert.Contains(status.Tiers, t => t.Limit == 2 && t.PeriodSeconds == 1 && t.Used == 0);
        Assert.Contains(status.Tiers, t => t.Limit == 60 && t.PeriodSeconds == 60 && t.Used == 10);
        Assert.Equal(10, status.Used);
    }

    [Fact]
    public void UnknownContext_GetsTitleCasedLabel()
    {
        var limiter = new GggRateLimiter();
        limiter.UpdateFromHeaders(CreateResponseWithHeaders(45, 60, 5, "some-rule"), "my-new-endpoint");

        var statuses = limiter.RuleStatuses;
        Assert.Equal("My New Endpoint", statuses["my-new-endpoint"].FriendlyLabel);
    }
}
