using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.GggApi;

public class GggTradeApiClient : ITradeApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ISessionCookieStorage _sessionCookieStorage;
    private readonly GggRateLimiter? _rateLimiter;
    private readonly Func<HttpMessageHandler>? _testHandlerFactory;
    private HttpClient? _cachedAuthClient;
    private string? _cachedSessionId;
    private const string UserAgent = "Sift/1.1.2";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public GggTradeApiClient(IHttpClientFactory httpClientFactory, ISessionCookieStorage sessionCookieStorage,
        GggRateLimiter? rateLimiter = null)
    {
        _httpClientFactory = httpClientFactory;
        _sessionCookieStorage = sessionCookieStorage;
        _rateLimiter = rateLimiter;
    }

    internal GggTradeApiClient(IHttpClientFactory httpClientFactory, ISessionCookieStorage sessionCookieStorage,
        Func<HttpMessageHandler> testHandlerFactory)
        : this(httpClientFactory, sessionCookieStorage)
    {
        _testHandlerFactory = testHandlerFactory;
    }

    public async Task<TradeSearchResponse> SearchAsync(TradeQuery query, CancellationToken cancellationToken = default)
    {
        var client = CreateAuthenticatedClient();
        var request = BuildSearchRequest(query);
        var league = Uri.EscapeDataString(query.League);

        var response = await SendWithRetryAsync(
            () => client.PostAsJsonAsync($"api/trade2/search/poe2/{league}", request, JsonOptions, cancellationToken),
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                && _sessionCookieStorage.GetSessionId() is not null)
            {
                _sessionCookieStorage.Clear();
                throw new HttpRequestException(
                    "Trade session expired — please re-login via Settings.", null, response.StatusCode);
            }

            throw new HttpRequestException($"Trade search failed ({response.StatusCode}): {errorBody}", null, response.StatusCode);
        }

        var result = await response.Content.ReadFromJsonAsync<GggTradeSearchResponse>(cancellationToken)
                     ?? throw new InvalidOperationException("Failed to deserialize trade search response");

        return new TradeSearchResponse(result.Id, result.Result, result.Total);
    }

    public async Task<IReadOnlyList<TradeListing>> FetchListingsAsync(
        string queryId, IReadOnlyList<string> resultIds, CancellationToken cancellationToken = default)
    {
        if (resultIds.Count == 0)
            return [];

        var client = CreateAuthenticatedClient();
        var listings = new List<TradeListing>();

        foreach (var batch in resultIds.Chunk(10))
        {
            var ids = string.Join(",", batch);
            var response = await SendWithRetryAsync(
                () => client.GetAsync($"api/trade2/fetch/{ids}?query={queryId}", cancellationToken),
                cancellationToken, "trade-fetch");

            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    && _sessionCookieStorage.GetSessionId() is not null)
                {
                    _sessionCookieStorage.Clear();
                    throw new HttpRequestException(
                        "Trade session expired — please re-login via Settings.", null, response.StatusCode);
                }

                response.EnsureSuccessStatusCode();
            }

            var result = await response.Content.ReadFromJsonAsync<GggTradeFetchResponse>(cancellationToken);
            if (result?.Result is null) continue;

            foreach (var r in result.Result)
            {
                if (r.Listing?.Price is null) continue;

                listings.Add(new TradeListing
                {
                    Id = r.Id,
                    Price = new PriceAmount(r.Listing.Price.Amount, r.Listing.Price.Currency),
                    AccountName = r.Listing.Account?.Name,
                    CharacterName = r.Listing.Account?.LastCharacterName,
                    ItemName = r.Item?.Name,
                    IconUrl = r.Item?.Icon,
                    Listed = r.Listing.Indexed
                });
            }
        }

        return listings;
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(
        Func<Task<HttpResponseMessage>> sendFunc, CancellationToken cancellationToken, string requestContext = "trade-search")
    {
        var response = await sendFunc();
        _rateLimiter?.UpdateFromHeaders(response, requestContext);

        if (response.StatusCode != HttpStatusCode.TooManyRequests)
            return response;

        var delay = TimeSpan.FromSeconds(5);
        if (response.Headers.TryGetValues("Retry-After", out var values)
            && int.TryParse(values.FirstOrDefault(), out var retryAfterSeconds)
            && retryAfterSeconds > 0)
        {
            delay = TimeSpan.FromSeconds(retryAfterSeconds);
        }

        _rateLimiter?.NotifyBlocked(delay, requestContext);
        await Task.Delay(delay, cancellationToken);

        response = await sendFunc();
        _rateLimiter?.UpdateFromHeaders(response, requestContext);
        return response;
    }

    private HttpClient CreateAuthenticatedClient()
    {
        var sessionId = _sessionCookieStorage.GetSessionId();
        if (!string.IsNullOrEmpty(sessionId))
        {
            if (_cachedAuthClient is not null && _cachedSessionId == sessionId)
                return _cachedAuthClient;

            _cachedAuthClient?.Dispose();

            HttpMessageHandler handler;
            if (_testHandlerFactory is not null)
            {
                handler = _testHandlerFactory();
            }
            else
            {
                var cookieHandler = new HttpClientHandler();
                cookieHandler.CookieContainer.Add(
                    new Uri("https://www.pathofexile.com"),
                    new System.Net.Cookie("POESESSID", sessionId));
                handler = cookieHandler;
            }

            var client = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://www.pathofexile.com/")
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            _cachedAuthClient = client;
            _cachedSessionId = sessionId;
            return client;
        }

        _cachedAuthClient?.Dispose();
        _cachedAuthClient = null;
        _cachedSessionId = null;
        return _httpClientFactory.CreateClient("GggApi");
    }

    private static GggTradeSearchRequest BuildSearchRequest(TradeQuery query)
    {
        var gggQuery = new GggTradeSearchQuery
        {
            Status = new GggTradeStatus { Option = query.InstantBuyout ? "securable" : "online" },
            Name = query.Name,
            Type = query.Type
        };

        var statGroups = new List<GggTradeStatGroup>();

        if (query.Stats.Count > 0)
        {
            statGroups.Add(new GggTradeStatGroup
            {
                Type = "and",
                Filters = query.Stats.Select(s => new GggTradeStatFilter
                {
                    Id = s.Id,
                    Value = s.Value is not null
                        ? new GggTradeStatValue { Min = s.Value.Min, Max = s.Value.Max }
                        : null
                }).ToList()
            });
        }

        foreach (var weighted in query.WeightedGroups)
        {
            statGroups.Add(new GggTradeStatGroup
            {
                Type = "weight",
                Value = new GggTradeStatValue { Min = weighted.MinTotal },
                Filters = weighted.StatIds.Select(id => new GggTradeStatFilter
                {
                    Id = id,
                    Value = new GggTradeStatValue { Weight = 1 }
                }).ToList()
            });
        }

        if (statGroups.Count > 0)
            gggQuery.Stats = statGroups;

        if (query.Filters is not null || query.Category is not null)
        {
            var filters = new GggTradeFilters();

            if (query.Filters?.ItemLevel is not null || query.Category is not null || query.Filters?.Rarity is not null)
            {
                filters.TypeFilters = new GggTradeTypeFilters
                {
                    Filters = new GggTradeTypeFilterValues
                    {
                        ItemLevel = query.Filters?.ItemLevel is not null
                            ? new GggTradeStatValue
                            {
                                Min = query.Filters.ItemLevel.Min,
                                Max = query.Filters.ItemLevel.Max
                            }
                            : null,
                        Category = query.Category is not null
                            ? new GggTradeOption { Option = query.Category }
                            : null,
                        Rarity = query.Filters?.Rarity is not null
                            ? new GggTradeOption { Option = query.Filters.Rarity }
                            : null
                    }
                };
            }

            if (query.Filters?.Armour is not null
                || query.Filters?.Evasion is not null
                || query.Filters?.EnergyShield is not null
                || query.Filters?.Sockets is not null)
            {
                filters.EquipmentFilters = new GggTradeEquipmentFilters
                {
                    Filters = new GggTradeEquipmentFilterValues
                    {
                        Armour = query.Filters?.Armour is not null
                            ? new GggTradeStatValue { Min = query.Filters.Armour.Min, Max = query.Filters.Armour.Max }
                            : null,
                        Evasion = query.Filters?.Evasion is not null
                            ? new GggTradeStatValue { Min = query.Filters.Evasion.Min, Max = query.Filters.Evasion.Max }
                            : null,
                        EnergyShield = query.Filters?.EnergyShield is not null
                            ? new GggTradeStatValue { Min = query.Filters.EnergyShield.Min, Max = query.Filters.EnergyShield.Max }
                            : null,
                        RuneSockets = query.Filters?.Sockets is not null
                            ? new GggTradeStatValue { Min = query.Filters.Sockets.Min, Max = query.Filters.Sockets.Max }
                            : null
                    }
                };
            }

            var hasMiscFilters = query.Filters?.Corrupted is not null
                                 || query.Filters?.GemLevel is not null
                                 || query.Filters?.GemQuality is not null
                                 || query.Filters?.Quality is not null
                                 || query.Filters?.Fractured is not null;
            if (hasMiscFilters)
            {
                var qualityFilter = query.Filters?.Quality ?? query.Filters?.GemQuality;
                filters.MiscFilters = new GggTradeMiscFilters
                {
                    Filters = new GggTradeMiscFilterValues
                    {
                        Corrupted = query.Filters?.Corrupted is not null
                            ? new GggTradeOption { Option = query.Filters.Corrupted.Value }
                            : null,
                        GemLevel = query.Filters?.GemLevel is not null
                            ? new GggTradeStatValue { Min = query.Filters.GemLevel.Min, Max = query.Filters.GemLevel.Max }
                            : null,
                        Quality = qualityFilter is not null
                            ? new GggTradeStatValue { Min = qualityFilter.Min, Max = qualityFilter.Max }
                            : null,
                        Fractured = query.Filters?.Fractured is not null
                            ? new GggTradeOption { Option = query.Filters.Fractured.Value }
                            : null
                    }
                };
            }

            if (query.Filters?.MapTier is not null)
            {
                filters.MapFilters = new GggTradeMapFilters
                {
                    Filters = new GggTradeMapFilterValues
                    {
                        MapTier = new GggTradeStatValue
                        {
                            Min = query.Filters.MapTier.Min,
                            Max = query.Filters.MapTier.Max
                        }
                    }
                };
            }

            gggQuery.Filters = filters;
        }

        return new GggTradeSearchRequest
        {
            Query = gggQuery,
            Sort = new GggTradeSort { Price = "asc" }
        };
    }
}
