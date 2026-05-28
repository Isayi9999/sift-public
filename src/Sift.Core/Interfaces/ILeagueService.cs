using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ILeagueService
{
    Task<IReadOnlyList<League>> GetLeaguesAsync(CancellationToken cancellationToken = default);
}
