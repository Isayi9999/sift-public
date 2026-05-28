using System.Net;
using System.Text;
using Sift.API.GggApi;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Xunit;

namespace Sift.API.Tests;

public class GggTradeApiClientTests
{
    [Fact]
    public async Task SearchAsync_ReturnsQueryIdAndResults()
    {
        var json = """
            {
                "id": "abc123",
                "total": 50,
                "result": ["id1", "id2", "id3"]
            }
            """;

        var client = CreateClient(HttpStatusCode.OK, json);
        var query = new TradeQuery
        {
            League = "Standard",
            Name = "Kaom's Heart",
            Type = "Glorious Plate"
        };

        var result = await client.SearchAsync(query);

        Assert.Equal("abc123", result.QueryId);
        Assert.Equal(50, result.Total);
        Assert.Equal(3, result.ResultIds.Count);
    }

    [Fact]
    public async Task FetchListingsAsync_ReturnsListings()
    {
        var json = """
            {
                "result": [
                    {
                        "id": "id1",
                        "listing": {
                            "indexed": "2024-01-01T00:00:00Z",
                            "account": { "name": "Player1", "lastCharacterName": "Char1" },
                            "price": { "amount": 10, "currency": "divine", "type": "~price" }
                        },
                        "item": { "name": "Kaom's Heart", "typeLine": "Glorious Plate" }
                    }
                ]
            }
            """;

        var client = CreateClient(HttpStatusCode.OK, json);
        var result = await client.FetchListingsAsync("abc123", ["id1"]);

        Assert.Single(result);
        Assert.Equal("id1", result[0].Id);
        Assert.Equal(10, result[0].Price.Amount);
        Assert.Equal("divine", result[0].Price.Currency);
        Assert.Equal("Player1", result[0].AccountName);
    }

    [Fact]
    public async Task FetchListingsAsync_EmptyIds_ReturnsEmpty()
    {
        var client = CreateClient(HttpStatusCode.OK, "{}");
        var result = await client.FetchListingsAsync("abc123", []);

        Assert.Empty(result);
    }

    [Fact]
    public async Task SearchAsync_ServerError_Throws()
    {
        var client = CreateClient(HttpStatusCode.InternalServerError, "");

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.SearchAsync(new TradeQuery { League = "Standard" }));
    }

    [Fact]
    public async Task SearchAsync_WithSession_UsesSessionClient()
    {
        var handler = CreateHandler(HttpStatusCode.OK,
            """{"id": "abc123", "total": 0, "result": []}""");
        var dummyClient = new HttpClient(new MockHttpMessageHandler(HttpStatusCode.OK, "{}"))
            { BaseAddress = new Uri("https://www.pathofexile.com/") };

        var storage = new FakeSessionCookieStorage("test-session-id");
        var client = new GggTradeApiClient(
            new MockHttpClientFactory(dummyClient), storage, () => handler);

        var result = await client.SearchAsync(new TradeQuery { League = "Standard" });

        Assert.NotNull(handler.LastRequest);
        Assert.Equal("abc123", result.QueryId);
    }

    [Fact]
    public async Task SearchAsync_SocketsFilter_UsesPoe2RuneSocketsFilter()
    {
        var handler = CreateHandler(HttpStatusCode.OK,
            """{"id": "abc123", "total": 0, "result": []}""");
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };
        var client = new GggTradeApiClient(
            new MockHttpClientFactory(httpClient),
            new NullSessionCookieStorage());

        await client.SearchAsync(new TradeQuery
        {
            League = "Standard",
            Category = "armour.helmet",
            Filters = new TradeQueryFilters
            {
                Sockets = new MinMax(Min: 2)
            }
        });

        var body = await handler.LastRequest!.Content!.ReadAsStringAsync();

        Assert.Contains("\"equipment_filters\"", body, StringComparison.Ordinal);
        Assert.Contains("\"rune_sockets\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"socket_filters\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"sockets\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_QualityFilter_UsesMiscQualityFilter()
    {
        var handler = CreateHandler(HttpStatusCode.OK,
            """{"id": "abc123", "total": 0, "result": []}""");
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };
        var client = new GggTradeApiClient(
            new MockHttpClientFactory(httpClient),
            new NullSessionCookieStorage());

        await client.SearchAsync(new TradeQuery
        {
            League = "Standard",
            Category = "weapon.crossbow",
            Filters = new TradeQueryFilters
            {
                Quality = new MinMax(Min: 23)
            }
        });

        var body = await handler.LastRequest!.Content!.ReadAsStringAsync();

        Assert.Contains("\"misc_filters\"", body, StringComparison.Ordinal);
        Assert.Contains("\"quality\"", body, StringComparison.Ordinal);
        Assert.Contains("\"min\":23", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_InstantBuyout_UsesSecurableStatus()
    {
        var handler = CreateHandler(HttpStatusCode.OK,
            """{"id": "abc123", "total": 0, "result": []}""");
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };
        var client = new GggTradeApiClient(
            new MockHttpClientFactory(httpClient),
            new NullSessionCookieStorage());

        await client.SearchAsync(new TradeQuery
        {
            League = "Standard",
            Type = "Siege Crossbow",
            InstantBuyout = true
        });

        var body = await handler.LastRequest!.Content!.ReadAsStringAsync();

        Assert.Contains("\"status\"", body, StringComparison.Ordinal);
        Assert.Contains("\"option\":\"securable\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"option\":\"online\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_NonInstantBuyout_UsesOnlineStatus()
    {
        var handler = CreateHandler(HttpStatusCode.OK,
            """{"id": "abc123", "total": 0, "result": []}""");
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };
        var client = new GggTradeApiClient(
            new MockHttpClientFactory(httpClient),
            new NullSessionCookieStorage());

        await client.SearchAsync(new TradeQuery
        {
            League = "Standard",
            Type = "Siege Crossbow",
            InstantBuyout = false
        });

        var body = await handler.LastRequest!.Content!.ReadAsStringAsync();

        Assert.Contains("\"status\"", body, StringComparison.Ordinal);
        Assert.Contains("\"option\":\"online\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"option\":\"securable\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_ExpiredSession_ClearsStorageAndThrows()
    {
        var handler = CreateHandler(HttpStatusCode.Forbidden, "");
        var dummyClient = new HttpClient(new MockHttpMessageHandler(HttpStatusCode.OK, "{}"))
            { BaseAddress = new Uri("https://www.pathofexile.com/") };

        var storage = new FakeSessionCookieStorage("stale-session");
        var client = new GggTradeApiClient(
            new MockHttpClientFactory(dummyClient), storage, () => handler);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.SearchAsync(new TradeQuery { League = "Standard" }));

        Assert.Contains("session expired", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(storage.HasSession());
    }

    [Fact]
    public async Task FetchListingsAsync_ExpiredSession_ClearsStorageAndThrows()
    {
        var handler = CreateHandler(HttpStatusCode.Forbidden, "");
        var dummyClient = new HttpClient(new MockHttpMessageHandler(HttpStatusCode.OK, "{}"))
            { BaseAddress = new Uri("https://www.pathofexile.com/") };

        var storage = new FakeSessionCookieStorage("stale-session");
        var client = new GggTradeApiClient(
            new MockHttpClientFactory(dummyClient), storage, () => handler);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.FetchListingsAsync("abc123", ["id1"]));

        Assert.Contains("session expired", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(storage.HasSession());
    }

    private static GggTradeApiClient CreateClient(HttpStatusCode statusCode, string json)
    {
        var handler = CreateHandler(statusCode, json);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        return new GggTradeApiClient(
            new MockHttpClientFactory(httpClient),
            new NullSessionCookieStorage());
    }

    private static MockHttpMessageHandler CreateHandler(HttpStatusCode statusCode, string json)
    {
        return new MockHttpMessageHandler(statusCode, json);
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _json;
        public HttpRequestMessage? LastRequest { get; private set; }

        public MockHttpMessageHandler(HttpStatusCode statusCode, string json)
        {
            _statusCode = statusCode;
            _json = json;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            var response = new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_json, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }

    private class MockHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public MockHttpClientFactory(HttpClient client) => _client = client;
        public HttpClient CreateClient(string name) => _client;
    }

    private class NullSessionCookieStorage : ISessionCookieStorage
    {
        public string? GetSessionId() => null;
        public void SaveSessionId(string sessionId) { }
        public void Clear() { }
        public bool HasSession() => false;
    }

    private class FakeSessionCookieStorage : ISessionCookieStorage
    {
        private string? _sessionId;
        public FakeSessionCookieStorage(string sessionId) => _sessionId = sessionId;
        public string? GetSessionId() => _sessionId;
        public void SaveSessionId(string sessionId) => _sessionId = sessionId;
        public void Clear() => _sessionId = null;
        public bool HasSession() => _sessionId is not null;
    }
}
