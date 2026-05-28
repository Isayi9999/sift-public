namespace Sift.Core.Interfaces;

public interface ISessionCookieStorage
{
    string? GetSessionId();
    void SaveSessionId(string sessionId);
    void Clear();
    bool HasSession();
}
