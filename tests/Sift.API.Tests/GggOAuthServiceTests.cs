using System.Net;
using System.Text;
using System.Text.Json;
using Sift.API.GggApi;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Xunit;

namespace Sift.API.Tests;

public class GggOAuthServiceTests
{
    [Fact]
    public void GenerateCodeVerifier_ReturnsBase64UrlString()
    {
        var verifier = GggOAuthService.GenerateCodeVerifier();

        Assert.NotNull(verifier);
        Assert.True(verifier.Length > 40);
        Assert.DoesNotContain("+", verifier);
        Assert.DoesNotContain("/", verifier);
        Assert.DoesNotContain("=", verifier);
    }

    [Fact]
    public void GenerateCodeVerifier_ReturnsDifferentValuesEachCall()
    {
        var v1 = GggOAuthService.GenerateCodeVerifier();
        var v2 = GggOAuthService.GenerateCodeVerifier();

        Assert.NotEqual(v1, v2);
    }

    [Fact]
    public void ComputeCodeChallenge_ReturnsBase64UrlSha256()
    {
        var verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        var challenge = GggOAuthService.ComputeCodeChallenge(verifier);

        Assert.NotNull(challenge);
        Assert.DoesNotContain("+", challenge);
        Assert.DoesNotContain("/", challenge);
        Assert.DoesNotContain("=", challenge);
    }

    [Fact]
    public void ComputeCodeChallenge_IsDeterministic()
    {
        var verifier = GggOAuthService.GenerateCodeVerifier();
        var c1 = GggOAuthService.ComputeCodeChallenge(verifier);
        var c2 = GggOAuthService.ComputeCodeChallenge(verifier);

        Assert.Equal(c1, c2);
    }

    [Fact]
    public void ComputeCodeChallenge_DifferentVerifiersDifferentChallenges()
    {
        var v1 = GggOAuthService.GenerateCodeVerifier();
        var v2 = GggOAuthService.GenerateCodeVerifier();

        Assert.NotEqual(
            GggOAuthService.ComputeCodeChallenge(v1),
            GggOAuthService.ComputeCodeChallenge(v2));
    }

    [Fact]
    public void GenerateRandomString_ReturnsBase64UrlString()
    {
        var result = GggOAuthService.GenerateRandomString(32);

        Assert.NotNull(result);
        Assert.True(result.Length > 0);
        Assert.DoesNotContain("+", result);
        Assert.DoesNotContain("/", result);
        Assert.DoesNotContain("=", result);
    }

    [Fact]
    public async Task RefreshTokenAsync_NoRefreshToken_ReturnsFalse()
    {
        var storage = new MockOAuthTokenStorage();
        var service = CreateService(HttpStatusCode.OK, "{}", storage);

        var result = await service.RefreshTokenAsync();

        Assert.False(result);
    }

    [Fact]
    public async Task RefreshTokenAsync_NoTokens_ReturnsFalse()
    {
        var storage = new MockOAuthTokenStorage { Tokens = null };
        var service = CreateService(HttpStatusCode.OK, "{}", storage);

        var result = await service.RefreshTokenAsync();

        Assert.False(result);
    }

    [Fact]
    public async Task RefreshTokenAsync_Success_SavesNewTokens()
    {
        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "old-token",
                RefreshToken = "refresh-123",
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5),
                Scopes = ["account:stashes"]
            }
        };

        var responseJson = JsonSerializer.Serialize(new
        {
            access_token = "new-token",
            refresh_token = "new-refresh",
            expires_in = 3600,
            scope = "account:stashes account:profile",
            token_type = "bearer"
        });

        var service = CreateService(HttpStatusCode.OK, responseJson, storage);
        var result = await service.RefreshTokenAsync();

        Assert.True(result);
        Assert.NotNull(storage.Tokens);
        Assert.Equal("new-token", storage.Tokens!.AccessToken);
        Assert.Equal("new-refresh", storage.Tokens.RefreshToken);
        Assert.Contains("account:stashes", storage.Tokens.Scopes);
        Assert.Contains("account:profile", storage.Tokens.Scopes);
    }

    [Fact]
    public async Task RefreshTokenAsync_ServerError_ReturnsFalse()
    {
        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "old",
                RefreshToken = "refresh-123",
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-5),
                Scopes = ["account:stashes"]
            }
        };

        var service = CreateService(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""", storage);
        var result = await service.RefreshTokenAsync();

        Assert.False(result);
    }

    [Fact]
    public void IsAuthorizedForStash_ValidTokensWithScope_ReturnsTrue()
    {
        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "token",
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                Scopes = ["account:stashes", "account:profile"]
            }
        };

        var service = CreateService(HttpStatusCode.OK, "{}", storage);

        Assert.True(service.IsAuthorizedForStash);
    }

    [Fact]
    public void IsAuthorizedForStash_ExpiredTokens_ReturnsFalse()
    {
        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "token",
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(-1),
                Scopes = ["account:stashes"]
            }
        };

        var service = CreateService(HttpStatusCode.OK, "{}", storage);

        Assert.False(service.IsAuthorizedForStash);
    }

    [Fact]
    public void IsAuthorizedForStash_MissingScope_ReturnsFalse()
    {
        var storage = new MockOAuthTokenStorage
        {
            Tokens = new OAuthTokens
            {
                AccessToken = "token",
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                Scopes = ["account:profile"]
            }
        };

        var service = CreateService(HttpStatusCode.OK, "{}", storage);

        Assert.False(service.IsAuthorizedForStash);
    }

    [Fact]
    public void IsAuthorizedForStash_NoTokens_ReturnsFalse()
    {
        var storage = new MockOAuthTokenStorage { Tokens = null };
        var service = CreateService(HttpStatusCode.OK, "{}", storage);

        Assert.False(service.IsAuthorizedForStash);
    }

    [Fact]
    public void OAuthTokenResponse_Deserialization()
    {
        var json = """
            {
                "access_token": "abc123",
                "refresh_token": "refresh456",
                "expires_in": 7200,
                "scope": "account:stashes account:profile",
                "token_type": "bearer"
            }
            """;

        var response = JsonSerializer.Deserialize<GggOAuthService.OAuthTokenResponse>(json);

        Assert.NotNull(response);
        Assert.Equal("abc123", response.AccessToken);
        Assert.Equal("refresh456", response.RefreshToken);
        Assert.Equal(7200, response.ExpiresIn);
        Assert.Equal("account:stashes account:profile", response.Scope);
        Assert.Equal("bearer", response.TokenType);
    }

    private static GggOAuthService CreateService(
        HttpStatusCode statusCode, string json, MockOAuthTokenStorage? storage = null)
    {
        var handler = new MockHttpMessageHandler(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };

        return new GggOAuthService(
            new MockHttpClientFactory(httpClient),
            storage ?? new MockOAuthTokenStorage());
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        public MockHttpMessageHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_response);
    }

    private class MockHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public MockHttpClientFactory(HttpClient client) => _client = client;
        public HttpClient CreateClient(string name) => _client;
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
