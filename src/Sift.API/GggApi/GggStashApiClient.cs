using System.Net.Http.Headers;
using System.Net.Http.Json;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.GggApi;

public class GggStashApiClient : IStashApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOAuthService _oauthService;
    private readonly IOAuthTokenStorage _tokenStorage;

    public GggStashApiClient(
        IHttpClientFactory httpClientFactory,
        IOAuthService oauthService,
        IOAuthTokenStorage tokenStorage)
    {
        _httpClientFactory = httpClientFactory;
        _oauthService = oauthService;
        _tokenStorage = tokenStorage;
    }

    public async Task<IReadOnlyList<StashTab>> GetTabsAsync(string league, CancellationToken cancellationToken = default)
    {
        var client = await CreateClientAsync(cancellationToken);
        var encodedLeague = Uri.EscapeDataString(league);

        var response = await client.GetAsync($"api/stash/{encodedLeague}", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Stash API returned {(int)response.StatusCode}: {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<GggStashTabListResponse>(cancellationToken)
                     ?? throw new InvalidOperationException("Failed to deserialize stash tab list response");

        return result.Stashes.Select(MapTab).ToList();
    }

    public async Task<StashTabContents> GetTabContentsAsync(string league, string tabId, CancellationToken cancellationToken = default)
    {
        var client = await CreateClientAsync(cancellationToken);
        var encodedLeague = Uri.EscapeDataString(league);

        var response = await client.GetAsync($"api/stash/{encodedLeague}/{tabId}", cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<GggStashTabContentsResponse>(cancellationToken)
                     ?? throw new InvalidOperationException("Failed to deserialize stash tab contents response");

        return MapContents(result.Stash ?? throw new InvalidOperationException("Stash details were null"));
    }

    public async Task<StashTabContents> GetSubTabContentsAsync(string league, string tabId, string subTabId, CancellationToken cancellationToken = default)
    {
        var client = await CreateClientAsync(cancellationToken);
        var encodedLeague = Uri.EscapeDataString(league);

        var response = await client.GetAsync($"api/stash/{encodedLeague}/{tabId}/{subTabId}", cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<GggStashTabContentsResponse>(cancellationToken)
                     ?? throw new InvalidOperationException("Failed to deserialize stash sub-tab contents response");

        return MapContents(result.Stash ?? throw new InvalidOperationException("Stash details were null"));
    }

    private async Task<HttpClient> CreateClientAsync(CancellationToken cancellationToken = default)
    {
        var client = _httpClientFactory.CreateClient("GggApi");
        var tokens = _tokenStorage.GetTokens();

        if (tokens is not null)
        {
            if (tokens.ExpiresAt < DateTimeOffset.UtcNow.AddMinutes(5))
                await _oauthService.RefreshTokenAsync(cancellationToken);

            tokens = _tokenStorage.GetTokens();
            if (tokens is not null)
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        }

        return client;
    }

    private static StashTab MapTab(GggStashTab tab)
    {
        var colour = tab.Colour is not null
            ? $"#{tab.Colour.R:X2}{tab.Colour.G:X2}{tab.Colour.B:X2}"
            : null;

        var children = tab.Children?.Select(MapTab).ToList() ?? [];

        return new StashTab(tab.Id, tab.Name, tab.Type, tab.Index, colour, children);
    }

    private static StashTabContents MapContents(GggStashTabDetails details)
    {
        var items = details.Items.Select(MapItem).ToList();
        return new StashTabContents(details.Id, details.Name, details.Type, items);
    }

    private static StashItem MapItem(GggStashItem item)
    {
        return new StashItem
        {
            Id = item.Id,
            Name = string.IsNullOrEmpty(item.Name) ? item.TypeLine : item.Name,
            TypeLine = item.TypeLine,
            Rarity = MapFrameType(item.FrameType),
            ItemLevel = item.ItemLevel,
            Identified = item.Identified,
            Corrupted = item.Corrupted ?? false,
            Icon = item.Icon,
            X = item.X,
            Y = item.Y,
            W = item.W,
            H = item.H,
            StackSize = item.StackSize,
            ExplicitMods = item.ExplicitMods ?? [],
            ImplicitMods = item.ImplicitMods ?? [],
            Sockets = item.Sockets?.Count,
            Properties = item.Properties?.Select(MapProperty).ToList() ?? [],
            Requirements = item.Requirements?.Select(MapProperty).ToList() ?? []
        };
    }

    private static StashItemProperty MapProperty(GggStashItemProperty prop)
    {
        string? value = null;
        if (prop.Values is { Count: > 0 } && prop.Values[0] is { Count: > 0 })
            value = prop.Values[0][0]?.ToString();
        return new StashItemProperty(prop.Name, value);
    }

    private static ItemRarity MapFrameType(int frameType) => frameType switch
    {
        0 => ItemRarity.Normal,
        1 => ItemRarity.Magic,
        2 => ItemRarity.Rare,
        3 => ItemRarity.Unique,
        4 => ItemRarity.Gem,
        5 => ItemRarity.Currency,
        6 => ItemRarity.DivinationCard,
        _ => ItemRarity.Normal
    };
}
