using System.Runtime.Versioning;
using Sift.Core.Models;
using Sift.Data.Security;
using Xunit;

namespace Sift.Core.Tests;

[SupportedOSPlatform("windows")]
public class DpapiOAuthTokenStorageTests : IDisposable
{
    private readonly string _tempDir;
    private readonly DpapiOAuthTokenStorage _storage;

    public DpapiOAuthTokenStorageTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "sift-test-" + Guid.NewGuid().ToString("N")[..8]);
        _storage = new DpapiOAuthTokenStorage(_tempDir);
    }

    [Fact]
    public void GetTokens_NoFile_ReturnsNull()
    {
        Assert.Null(_storage.GetTokens());
    }

    [Fact]
    public void SaveAndGetTokens_RoundTrip()
    {
        var tokens = new OAuthTokens
        {
            AccessToken = "access-token-123",
            RefreshToken = "refresh-token-456",
            ExpiresAt = new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero),
            Scopes = ["account:stashes", "account:profile"]
        };

        _storage.SaveTokens(tokens);
        var loaded = _storage.GetTokens();

        Assert.NotNull(loaded);
        Assert.Equal("access-token-123", loaded.AccessToken);
        Assert.Equal("refresh-token-456", loaded.RefreshToken);
        Assert.Equal(tokens.ExpiresAt, loaded.ExpiresAt);
        Assert.Equal(2, loaded.Scopes.Count);
        Assert.Contains("account:stashes", loaded.Scopes);
        Assert.Contains("account:profile", loaded.Scopes);
    }

    [Fact]
    public void SaveTokens_OverwritesPrevious()
    {
        _storage.SaveTokens(new OAuthTokens
        {
            AccessToken = "old-token",
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            Scopes = ["account:stashes"]
        });

        _storage.SaveTokens(new OAuthTokens
        {
            AccessToken = "new-token",
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(2),
            Scopes = ["account:profile"]
        });

        var loaded = _storage.GetTokens();
        Assert.NotNull(loaded);
        Assert.Equal("new-token", loaded.AccessToken);
    }

    [Fact]
    public void ClearTokens_RemovesFile()
    {
        _storage.SaveTokens(new OAuthTokens
        {
            AccessToken = "token",
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        });

        _storage.ClearTokens();

        Assert.Null(_storage.GetTokens());
    }

    [Fact]
    public void ClearTokens_NoFile_DoesNotThrow()
    {
        _storage.ClearTokens();
    }

    [Fact]
    public void HasValidTokens_ValidToken_ReturnsTrue()
    {
        _storage.SaveTokens(new OAuthTokens
        {
            AccessToken = "token",
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
            Scopes = ["account:stashes"]
        });

        Assert.True(_storage.HasValidTokens());
    }

    [Fact]
    public void HasValidTokens_ExpiredToken_ReturnsFalse()
    {
        _storage.SaveTokens(new OAuthTokens
        {
            AccessToken = "token",
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(-1),
            Scopes = ["account:stashes"]
        });

        Assert.False(_storage.HasValidTokens());
    }

    [Fact]
    public void HasValidTokens_NoTokens_ReturnsFalse()
    {
        Assert.False(_storage.HasValidTokens());
    }

    [Fact]
    public void GetTokens_CorruptedFile_ReturnsNull()
    {
        var filePath = Path.Combine(_tempDir, "oauth_tokens.dat");
        File.WriteAllBytes(filePath, [0xFF, 0xFE, 0x00, 0x01, 0x02]);

        Assert.Null(_storage.GetTokens());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
