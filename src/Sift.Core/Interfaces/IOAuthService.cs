namespace Sift.Core.Interfaces;

public interface IOAuthService
{
    bool IsAuthorizedForStash { get; }
    bool IsAuthorizedForCharacters { get; }
    Task<bool> StartAuthorizationAsync(CancellationToken cancellationToken = default);
    Task<bool> RefreshTokenAsync(CancellationToken cancellationToken = default);
}
