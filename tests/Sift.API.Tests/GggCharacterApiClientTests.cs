using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Sift.API.GggApi;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Xunit;

namespace Sift.API.Tests;

public class GggCharacterApiClientTests
{
    [Fact]
    public async Task GetCharactersAsync_ServiceUnavailableHtml_ThrowsMaintenanceMessageWithoutHtml()
    {
        var client = CreateClient(HttpStatusCode.ServiceUnavailable, """
            <html><head><title>503 Service Temporarily Unavailable</title></head><body>patching</body></html>
            """);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetCharactersAsync());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        Assert.Contains("temporarily unavailable", ex.Message);
        Assert.Contains("maintenance or patching", ex.Message);
        Assert.Contains("You do not need to be in-game", ex.Message);
        Assert.DoesNotContain("<html", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetCharacterAsync_ServiceUnavailableHtml_ThrowsMaintenanceMessageWithoutHtml()
    {
        var client = CreateClient(HttpStatusCode.ServiceUnavailable, """
            <!DOCTYPE html><html><body>503 Service Temporarily Unavailable</body></html>
            """);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetCharacterAsync("Tester"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        Assert.Contains("temporarily unavailable", ex.Message);
        Assert.DoesNotContain("<!DOCTYPE", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetCharactersAsync_HtmlSuccess_ThrowsReadableMaintenanceMessage()
    {
        var client = CreateClient(HttpStatusCode.OK, """
            <html><body>maintenance page</body></html>
            """);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetCharactersAsync());

        Assert.Contains("maintenance page instead of character data", ex.Message);
        Assert.Contains("You do not need to be in-game", ex.Message);
        Assert.DoesNotContain("<body", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetCharacterAsync_MapsEquipmentItems()
    {
        var client = CreateClient(HttpStatusCode.OK, """
            {
              "character": {
                "name": "Tester",
                "class": "Mercenary",
                "level": 82,
                "experience": 123456,
                "league": "Dawn of the Hunt",
                "dead": false,
                "equipment": [
                  {
                    "id": "item-1",
                    "name": "Foe Needle",
                    "typeLine": "Siege Crossbow",
                    "inventoryId": "Weapon",
                    "frameType": 2,
                    "ilvl": 82,
                    "w": 2,
                    "h": 4,
                    "identified": true,
                    "corrupted": true,
                    "properties": [{ "name": "Physical Damage", "values": [["29-115", 0]] }],
                    "explicitMods": ["Adds 1 to 10 Lightning Damage"],
                    "socketedItems": [
                      { "id": "gem-1", "typeLine": "Galvanic Shards", "inventoryId": "Skill" }
                    ]
                  }
                ]
              }
            }
            """);

        var character = await client.GetCharacterAsync("Tester");

        var item = Assert.Single(character.Equipment);
        Assert.Equal("Weapon", item.InventoryId);
        Assert.Equal("Foe Needle", item.Name);
        Assert.Equal("Siege Crossbow", item.TypeLine);
        Assert.Equal("Rare", item.Rarity);
        Assert.Equal(82, item.ItemLevel);
        Assert.True(item.Corrupted);
        Assert.Contains("Adds 1 to 10 Lightning Damage", item.ExplicitMods);
        Assert.Equal(new CharacterItemProperty("Physical Damage", "29-115"), Assert.Single(item.Properties));
        Assert.Equal("Galvanic Shards", Assert.Single(item.SocketedItems).Name);
    }

    private static GggCharacterApiClient CreateClient(HttpStatusCode statusCode, string body)
    {
        var handler = new MockHttpMessageHandler(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "text/html")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        return new GggCharacterApiClient(
            new MockHttpClientFactory(httpClient),
            new MockOAuthService(),
            new MockOAuthTokenStorage
            {
                Tokens = new OAuthTokens
                {
                    AccessToken = "test-token",
                    ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                    Scopes = ["account:characters"]
                }
            },
            NullLogger<GggCharacterApiClient>.Instance);
    }

    private sealed class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        public MockHttpMessageHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(_response);
    }

    private sealed class MockHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public MockHttpClientFactory(HttpClient client) => _client = client;
        public HttpClient CreateClient(string name) => _client;
    }

    private sealed class MockOAuthService : IOAuthService
    {
        public bool IsAuthorizedForStash => true;
        public bool IsAuthorizedForCharacters => true;
        public Task<bool> StartAuthorizationAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> RefreshTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class MockOAuthTokenStorage : IOAuthTokenStorage
    {
        public OAuthTokens? Tokens { get; set; }
        public OAuthTokens? GetTokens() => Tokens;
        public void SaveTokens(OAuthTokens tokens) => Tokens = tokens;
        public void ClearTokens() => Tokens = null;
        public bool HasValidTokens() => Tokens is not null && Tokens.ExpiresAt > DateTimeOffset.UtcNow;
    }
}
