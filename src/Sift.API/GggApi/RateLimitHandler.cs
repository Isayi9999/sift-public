namespace Sift.API.GggApi;

public class RateLimitHandler : DelegatingHandler
{
    private readonly GggRateLimiter _limiter;

    public RateLimitHandler(GggRateLimiter limiter)
    {
        _limiter = limiter;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        _limiter.UpdateFromHeaders(response, DeriveContext(request.RequestUri));
        return response;
    }

    internal static string DeriveContext(Uri? uri)
    {
        if (uri is null) return "api";
        var path = uri.AbsolutePath;
        if (path.Contains("/api/trade2/search/")) return "trade-search";
        if (path.Contains("/api/trade2/fetch/")) return "trade-fetch";
        if (path.Contains("/api/stash/") || path.Contains("/stash/")) return "stash";
        if (path.Contains("/character/")) return "character";
        return "api";
    }
}
