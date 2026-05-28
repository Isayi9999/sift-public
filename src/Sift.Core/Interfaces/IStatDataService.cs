using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IStatDataService
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    ResolvedMod? ResolveModText(string modText);
    string? GetCurrencyImageUrl(string currencyId);

    string? ResolveModTemplate(string modTemplateText);

    IReadOnlyList<(string StatId, string Text)> SearchStats(string searchText, int maxResults = 20);
}
