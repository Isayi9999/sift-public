using System.Net;
using Sift.API.GggApi;
using Xunit;

namespace Sift.API.Tests;

public class RateLimitHandlerTests
{
    private static RateLimitHandler CreateHandler(MockHttpMessageHandler innerHandler)
    {
        var limiter = new GggRateLimiter();
        var handler = new RateLimitHandler(limiter) { InnerHandler = innerHandler };
        return handler;
    }

    [Fact]
    public async Task SendAsync_PassesThrough429WithoutRetry()
    {
        var limiter = new GggRateLimiter();
        var innerHandler = new MockHttpMessageHandler(request =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.Add("Retry-After", "1");
            return response;
        });

        var handler = new RateLimitHandler(limiter) { InnerHandler = innerHandler };
        var client = new HttpClient(handler);

        var result = await client.GetAsync("https://example.com/test");

        Assert.Equal(HttpStatusCode.TooManyRequests, result.StatusCode);
        Assert.Equal(1, innerHandler.CallCount);
    }

    [Fact]
    public async Task SendAsync_PassesThroughSuccessResponse()
    {
        var innerHandler = new MockHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK));

        var handler = CreateHandler(innerHandler);
        var client = new HttpClient(handler);

        var result = await client.GetAsync("https://example.com/test");

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(1, innerHandler.CallCount);
    }

    [Fact]
    public async Task SendAsync_FeedsHeadersToLimiter()
    {
        var limiter = new GggRateLimiter();
        var innerHandler = new MockHttpMessageHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Headers.Add("X-Rate-Limit-Rules", "account");
            response.Headers.Add("X-Rate-Limit-account", "45:60:60");
            response.Headers.Add("X-Rate-Limit-account-State", "10:60:0");
            return response;
        });

        var handler = new RateLimitHandler(limiter) { InnerHandler = innerHandler };
        var client = new HttpClient(handler);

        await client.GetAsync("https://example.com/test");

        Assert.Equal(10, limiter.CurrentStatus.Used);
        Assert.Equal(45, limiter.CurrentStatus.Limit);
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
        public int CallCount { get; private set; }

        public MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(_handler(request));
        }
    }
}
