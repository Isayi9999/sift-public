using System.Runtime.Versioning;
using Sift.Data.Security;
using Xunit;

namespace Sift.Core.Tests;

[SupportedOSPlatform("windows")]
public class DpapiSessionCookieStorageTests : IDisposable
{
    private readonly string _tempDir;
    private readonly DpapiSessionCookieStorage _storage;

    public DpapiSessionCookieStorageTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SiftTest_" + Guid.NewGuid().ToString("N"));
        _storage = new DpapiSessionCookieStorage(_tempDir);
    }

    [Fact]
    public void GetSessionId_NoFile_ReturnsNull()
    {
        Assert.Null(_storage.GetSessionId());
    }

    [Fact]
    public void HasSession_NoFile_ReturnsFalse()
    {
        Assert.False(_storage.HasSession());
    }

    [Fact]
    public void SaveAndRetrieve_RoundTrips()
    {
        _storage.SaveSessionId("abc123def456");
        Assert.Equal("abc123def456", _storage.GetSessionId());
        Assert.True(_storage.HasSession());
    }

    [Fact]
    public void Clear_RemovesSession()
    {
        _storage.SaveSessionId("session-to-clear");
        _storage.Clear();

        Assert.Null(_storage.GetSessionId());
        Assert.False(_storage.HasSession());
    }

    [Fact]
    public void SaveOverwrites_PreviousSession()
    {
        _storage.SaveSessionId("first");
        _storage.SaveSessionId("second");

        Assert.Equal("second", _storage.GetSessionId());
    }

    [Fact]
    public void NewInstance_ReadsPreviouslySavedSession()
    {
        _storage.SaveSessionId("persistent-session");

        var storage2 = new DpapiSessionCookieStorage(_tempDir);
        Assert.Equal("persistent-session", storage2.GetSessionId());
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); }
        catch {  }
    }
}
