using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Sift.Core.Interfaces;

namespace Sift.Data.Security;

[SupportedOSPlatform("windows")]
public class DpapiSessionCookieStorage : ISessionCookieStorage
{
    private readonly string _filePath;
    private readonly object _lock = new();
    private string? _cachedSessionId;
    private bool _cacheLoaded;

    public DpapiSessionCookieStorage(string storageDirectory)
    {
        Directory.CreateDirectory(storageDirectory);
        _filePath = Path.Combine(storageDirectory, "session_cookie.dat");
    }

    public string? GetSessionId()
    {
        lock (_lock)
        {
            if (_cacheLoaded)
                return _cachedSessionId;

            if (!File.Exists(_filePath))
            {
                _cacheLoaded = true;
                _cachedSessionId = null;
                return null;
            }

            try
            {
                var encryptedBytes = File.ReadAllBytes(_filePath);
                var decryptedBytes = ProtectedData.Unprotect(
                    encryptedBytes, null, DataProtectionScope.CurrentUser);
                _cachedSessionId = Encoding.UTF8.GetString(decryptedBytes);
            }
            catch (CryptographicException)
            {
                _cachedSessionId = null;
            }

            _cacheLoaded = true;
            return _cachedSessionId;
        }
    }

    public void SaveSessionId(string sessionId)
    {
        lock (_lock)
        {
            var plainBytes = Encoding.UTF8.GetBytes(sessionId);
            var encryptedBytes = ProtectedData.Protect(
                plainBytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(_filePath, encryptedBytes);
            _cachedSessionId = sessionId;
            _cacheLoaded = true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            if (File.Exists(_filePath))
                File.Delete(_filePath);
            _cachedSessionId = null;
            _cacheLoaded = true;
        }
    }

    public bool HasSession()
    {
        return GetSessionId() is not null;
    }
}
