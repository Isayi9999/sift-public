using System.Net.Http.Json;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.GggApi;

public class GggLeagueService : ILeagueService
{
    private static readonly HashSet<string> StandardLeagueIds =
        ["Standard", "Hardcore"];

    private readonly IHttpClientFactory _httpClientFactory;

    public GggLeagueService(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public async Task<IReadOnlyList<League>> GetLeaguesAsync(
        CancellationToken cancellationToken = default)
    {
        var client = _httpClientFactory.CreateClient("GggApi");

        var response = await client.GetFromJsonAsync<GggTradeLeaguesResponse>(
            "api/trade2/data/leagues", cancellationToken);

        if (response is null)
            return [];

        return response.Result
            .Where(l => l.Realm == "poe2")
            .Select(l => new League(
                l.Id,
                l.Text,
                l.Realm,
                StandardLeagueIds.Contains(l.Id)
                    ? LeagueCategory.Standard
                    : LeagueCategory.Challenge))
            .ToList();
    }
}
