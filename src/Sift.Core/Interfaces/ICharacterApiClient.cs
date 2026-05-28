using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICharacterApiClient
{
    Task<IReadOnlyList<CharacterSummary>> GetCharactersAsync(CancellationToken ct = default);
    Task<CharacterDetail> GetCharacterAsync(string name, CancellationToken ct = default);
}
