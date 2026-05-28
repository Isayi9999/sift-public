using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Data.Security;

[SupportedOSPlatform("windows")]
public class DpapiOAuthTokenStorage : IOAuthTokenStorage
{
    private readonly string _filePath;

    public DpapiOAuthTokenStorage(string storageDirectory)
    {
        Directory.CreateDirectory(storageDirectory);
        _filePath = Path.Combine(storageDirectory, "oauth_tokens.dat");
    }

    public OAuthTokens? GetTokens()
    {
        if (!File.Exists(_filePath))
            return null;

        try
        {
            var encryptedBytes = File.ReadAllBytes(_filePath);
            var decryptedBytes = ProtectedData.Unprotect(
                encryptedBytes, null, DataProtectionScope.CurrentUser);
            var json = Encoding.UTF8.GetString(decryptedBytes);
            return JsonSerializer.Deserialize<OAuthTokens>(json);
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void SaveTokens(OAuthTokens tokens)
    {
        var json = JsonSerializer.Serialize(tokens);
        var plainBytes = Encoding.UTF8.GetBytes(json);
        var encryptedBytes = ProtectedData.Protect(
            plainBytes, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_filePath, encryptedBytes);
    }

    public void ClearTokens()
    {
        if (File.Exists(_filePath))
            File.Delete(_filePath);
    }

    public bool HasValidTokens()
    {
        var tokens = GetTokens();
        return tokens is not null && tokens.ExpiresAt > DateTimeOffset.UtcNow;
    }
}
