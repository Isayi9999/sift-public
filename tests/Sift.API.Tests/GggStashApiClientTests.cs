using System.Net;
using System.Text;
using System.Text.Json;
using Sift.API.GggApi;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Xunit;

namespace Sift.API.Tests;

public class GggStashApiClientTests
{
    [Fact]
    public async Task GetTabsAsync_DeserializesTabList()
    {
        var json = """
            {
                "stashes": [
                    {
                        "id": "tab1",
                        "name": "Currency",
                        "type": "CurrencyStash",
                        "index": 0,
                        "colour": { "r": 255, "g": 128, "b": 0 }
                    },
                    {
                        "id": "tab2",
                        "name": "Dump",
                        "type": "NormalStash",
                        "index": 1
                    }
                ]
            }
            """;

        var client = CreateClient(HttpStatusCode.OK, json);
        var tabs = await client.GetTabsAsync("Standard");

        Assert.Equal(2, tabs.Count);
        Assert.Equal("tab1", tabs[0].Id);
        Assert.Equal("Currency", tabs[0].Name);
        Assert.Equal("CurrencyStash", tabs[0].Type);
        Assert.Equal("#FF8000", tabs[0].Colour);
        Assert.Equal("tab2", tabs[1].Id);
        Assert.Null(tabs[1].Colour);
    }

    [Fact]
    public async Task GetTabsAsync_DeserializesFolderWithChildren()
    {
        var json = """
            {
                "stashes": [
                    {
                        "id": "folder1",
                        "name": "My Folder",
                        "type": "Folder",
                        "index": 0,
                        "children": [
                            {
                                "id": "child1",
                                "name": "Child Tab",
                                "type": "NormalStash",
                                "index": 0
                            }
                        ]
                    }
                ]
            }
            """;

        var client = CreateClient(HttpStatusCode.OK, json);
        var tabs = await client.GetTabsAsync("Standard");

        Assert.Single(tabs);
        Assert.Single(tabs[0].Children);
        Assert.Equal("child1", tabs[0].Children[0].Id);
    }

    [Fact]
    public async Task GetTabContentsAsync_DeserializesItems()
    {
        var json = """
            {
                "stash": {
                    "id": "tab1",
                    "name": "Currency",
                    "type": "CurrencyStash",
                    "items": [
                        {
                            "id": "item1",
                            "name": "",
                            "typeLine": "Chaos Orb",
                            "frameType": 5,
                            "ilvl": 1,
                            "identified": true,
                            "icon": "https://example.com/chaos.png",
                            "x": 0,
                            "y": 0,
                            "w": 1,
                            "h": 1,
                            "stackSize": 50,
                            "maxStackSize": 100
                        },
                        {
                            "id": "item2",
                            "name": "Tempest Shell",
                            "typeLine": "Runic Vestment",
                            "baseType": "Runic Vestment",
                            "frameType": 2,
                            "ilvl": 75,
                            "identified": true,
                            "icon": "https://example.com/armour.png",
                            "x": 2,
                            "y": 0,
                            "w": 2,
                            "h": 3,
                            "explicitMods": ["+50 to maximum Life", "+30% to Fire Resistance"],
                            "implicitMods": ["+15% to all Resistances"]
                        }
                    ]
                }
            }
            """;

        var client = CreateClient(HttpStatusCode.OK, json);
        var contents = await client.GetTabContentsAsync("Standard", "tab1");

        Assert.Equal("tab1", contents.Id);
        Assert.Equal(2, contents.Items.Count);

        var currency = contents.Items[0];
        Assert.Equal("item1", currency.Id);
        Assert.Equal("Chaos Orb", currency.Name);
        Assert.Equal(ItemRarity.Currency, currency.Rarity);
        Assert.Equal(50, currency.StackSize);

        var rare = contents.Items[1];
        Assert.Equal("item2", rare.Id);
        Assert.Equal("Tempest Shell", rare.Name);
        Assert.Equal("Runic Vestment", rare.TypeLine);
        Assert.Equal(ItemRarity.Rare, rare.Rarity);
        Assert.Equal(75, rare.ItemLevel);
        Assert.Equal(2, rare.ExplicitMods.Count);
        Assert.Single(rare.ImplicitMods);
    }

    [Fact]
    public async Task GetTabContentsAsync_MapsFrameTypes()
    {
        var items = new[]
        {
            (frameType: 0, expected: ItemRarity.Normal),
            (frameType: 1, expected: ItemRarity.Magic),
            (frameType: 2, expected: ItemRarity.Rare),
            (frameType: 3, expected: ItemRarity.Unique),
            (frameType: 4, expected: ItemRarity.Gem),
            (frameType: 5, expected: ItemRarity.Currency),
            (frameType: 6, expected: ItemRarity.DivinationCard)
        };

        foreach (var (frameType, expected) in items)
        {
            var json = $$"""
                {
                    "stash": {
                        "id": "t1", "name": "Tab", "type": "Normal",
                        "items": [{
                            "id": "i1", "typeLine": "Test", "frameType": {{frameType}},
                            "ilvl": 1, "identified": true, "icon": "", "x": 0, "y": 0, "w": 1, "h": 1
                        }]
                    }
                }
                """;

            var client = CreateClient(HttpStatusCode.OK, json);
            var contents = await client.GetTabContentsAsync("Standard", "t1");

            Assert.Equal(expected, contents.Items[0].Rarity);
        }
    }

    [Fact]
    public async Task GetTabsAsync_ServerError_Throws()
    {
        var client = CreateClient(HttpStatusCode.InternalServerError, "");

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetTabsAsync("Standard"));
    }

    [Fact]
    public void GggStashModels_Deserialization()
    {
        var json = """
            {
                "stashes": [
                    {
                        "id": "abc",
                        "name": "Tab",
                        "type": "NormalStash",
                        "index": 0,
                        "colour": { "r": 100, "g": 200, "b": 50 }
                    }
                ]
            }
            """;

        var response = JsonSerializer.Deserialize<GggStashTabListResponse>(json);

        Assert.NotNull(response);
        Assert.Single(response.Stashes);
        Assert.Equal("abc", response.Stashes[0].Id);
        Assert.NotNull(response.Stashes[0].Colour);
        Assert.Equal(100, response.Stashes[0].Colour!.R);
        Assert.Equal(200, response.Stashes[0].Colour.G);
        Assert.Equal(50, response.Stashes[0].Colour.B);
    }

    [Fact]
    public async Task GetTabsAsync_SendsBearerToken()
    {
        var json = """{"stashes": []}""";
        var handler = new CapturingHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "my-bearer-token",
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                Scopes = ["account:stashes"]
            }
        };

        var client = new GggStashApiClient(
            new MockHttpClientFactory(httpClient),
            new MockOAuthService(),
            storage);

        await client.GetTabsAsync("Standard");

        Assert.NotNull(handler.LastRequest);
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization?.Scheme);
        Assert.Equal("my-bearer-token", handler.LastRequest.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task GetTabsAsync_NearExpiry_TriggersRefresh()
    {
        var json = """{"stashes": []}""";
        var handler = new MockHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "expiring-token",
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(3),
                Scopes = ["account:stashes"]
            }
        };

        var oauthService = new TrackingOAuthService();

        var client = new GggStashApiClient(
            new MockHttpClientFactory(httpClient),
            oauthService,
            storage);

        await client.GetTabsAsync("Standard");

        Assert.True(oauthService.RefreshWasCalled);
    }

    [Fact]
    public async Task GetTabsAsync_NotNearExpiry_DoesNotRefresh()
    {
        var json = """{"stashes": []}""";
        var handler = new MockHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "fresh-token",
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                Scopes = ["account:stashes"]
            }
        };

        var oauthService = new TrackingOAuthService();

        var client = new GggStashApiClient(
            new MockHttpClientFactory(httpClient),
            oauthService,
            storage);

        await client.GetTabsAsync("Standard");

        Assert.False(oauthService.RefreshWasCalled);
    }

    [Fact]
    public async Task GetTabsAsync_NoTokens_SendsRequestWithoutAuth()
    {
        var json = """{"stashes": []}""";
        var handler = new CapturingHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        var storage = new MockOAuthTokenStorage { Tokens = null };

        var client = new GggStashApiClient(
            new MockHttpClientFactory(httpClient),
            new MockOAuthService(),
            storage);

        await client.GetTabsAsync("Standard");

        Assert.NotNull(handler.LastRequest);
        Assert.Null(handler.LastRequest.Headers.Authorization);
    }

    private static GggStashApiClient CreateClient(HttpStatusCode statusCode, string json)
    {
        var handler = new MockHttpMessageHandler(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        return new GggStashApiClient(
            new MockHttpClientFactory(httpClient),
            new MockOAuthService(),
            new MockOAuthTokenStorage
            {
                Tokens = new OAuthTokens
                {
                    AccessToken = "test-token",
                    ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                    Scopes = ["account:stashes"]
                }
            });
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        public MockHttpMessageHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_response);
    }

    private class CapturingHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        public HttpRequestMessage? LastRequest { get; private set; }

        public CapturingHttpMessageHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(_response);
        }
    }

    private class MockHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public MockHttpClientFactory(HttpClient client) => _client = client;
        public HttpClient CreateClient(string name) => _client;
    }

    private class MockOAuthService : IOAuthService
    {
        public bool IsAuthorizedForStash => true;
        public bool IsAuthorizedForCharacters => true;
        public Task<bool> StartAuthorizationAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(true);
        public Task<bool> RefreshTokenAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }

    private class TrackingOAuthService : IOAuthService
    {
        public bool RefreshWasCalled { get; private set; }
        public bool IsAuthorizedForStash => true;
        public bool IsAuthorizedForCharacters => true;
        public Task<bool> StartAuthorizationAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(true);
        public Task<bool> RefreshTokenAsync(CancellationToken cancellationToken = default)
        {
            RefreshWasCalled = true;
            return Task.FromResult(true);
        }
    }

    private class MockOAuthTokenStorage : IOAuthTokenStorage
    {
        public OAuthTokens? Tokens { get; set; }

        public OAuthTokens? GetTokens() => Tokens;
        public void SaveTokens(OAuthTokens tokens) => Tokens = tokens;
        public void ClearTokens() => Tokens = null;
        public bool HasValidTokens() => Tokens is not null && Tokens.ExpiresAt > DateTimeOffset.UtcNow;
    }
}
