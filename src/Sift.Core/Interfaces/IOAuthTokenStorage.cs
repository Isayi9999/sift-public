using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IOAuthTokenStorage
{
    OAuthTokens? GetTokens();
    void SaveTokens(OAuthTokens tokens);
    void ClearTokens();
    bool HasValidTokens();
}
