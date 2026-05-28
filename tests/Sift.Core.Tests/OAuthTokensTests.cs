using System.Text.Json;
using Sift.Core.Models;
using Xunit;

namespace Sift.Core.Tests;

public class OAuthTokensTests
{
    [Fact]
    public void OAuthTokens_JsonRoundTrip()
    {
        var original = new OAuthTokens
        {
            AccessToken = "test-access-token",
            RefreshToken = "test-refresh-token",
            ExpiresAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
            Scopes = ["account:stashes", "account:profile"]
        };

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<OAuthTokens>(json);

        Assert.NotNull(deserialized);
        Assert.Equal(original.AccessToken, deserialized.AccessToken);
        Assert.Equal(original.RefreshToken, deserialized.RefreshToken);
        Assert.Equal(original.ExpiresAt, deserialized.ExpiresAt);
        Assert.Equal(original.Scopes.Count, deserialized.Scopes.Count);
        Assert.Contains("account:stashes", deserialized.Scopes);
        Assert.Contains("account:profile", deserialized.Scopes);
    }

    [Fact]
    public void OAuthTokens_NullRefreshToken_Serializes()
    {
        var tokens = new OAuthTokens
        {
            AccessToken = "access",
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            Scopes = ["account:stashes"]
        };

        var json = JsonSerializer.Serialize(tokens);
        var deserialized = JsonSerializer.Deserialize<OAuthTokens>(json);

        Assert.NotNull(deserialized);
        Assert.Null(deserialized.RefreshToken);
        Assert.Equal("access", deserialized.AccessToken);
    }

    [Fact]
    public void OAuthTokens_DefaultScopes_EmptyList()
    {
        var tokens = new OAuthTokens
        {
            AccessToken = "access",
            ExpiresAt = DateTimeOffset.UtcNow
        };

        Assert.Empty(tokens.Scopes);
    }

    [Fact]
    public void OAuthTokens_RecordEquality()
    {
        var expiry = DateTimeOffset.UtcNow.AddHours(1);
        string[] scopes = ["account:stashes"];

        var a = new OAuthTokens
        {
            AccessToken = "token",
            RefreshToken = "refresh",
            ExpiresAt = expiry,
            Scopes = scopes
        };

        var b = new OAuthTokens
        {
            AccessToken = "token",
            RefreshToken = "refresh",
            ExpiresAt = expiry,
            Scopes = scopes
        };

        Assert.Equal(a, b);
    }
}
