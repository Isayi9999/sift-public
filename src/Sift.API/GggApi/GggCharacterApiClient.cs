using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.GggApi;

public class GggCharacterApiClient : ICharacterApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOAuthService _oauthService;
    private readonly IOAuthTokenStorage _tokenStorage;
    private readonly ILogger<GggCharacterApiClient> _logger;
    private readonly SemaphoreSlim _cacheLock = new(1, 1);
    private IReadOnlyList<CharacterSummary>? _cachedCharacters;
    private DateTimeOffset _cacheExpiry;

    public GggCharacterApiClient(
        IHttpClientFactory httpClientFactory,
        IOAuthService oauthService,
        IOAuthTokenStorage tokenStorage,
        ILogger<GggCharacterApiClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _oauthService = oauthService;
        _tokenStorage = tokenStorage;
        _logger = logger;
    }

    public async Task<IReadOnlyList<CharacterSummary>> GetCharactersAsync(CancellationToken ct = default)
    {
        if (_cachedCharacters is not null && DateTimeOffset.UtcNow < _cacheExpiry)
            return _cachedCharacters;

        await _cacheLock.WaitAsync(ct);
        try
        {
            // Double-check after acquiring lock
            if (_cachedCharacters is not null && DateTimeOffset.UtcNow < _cacheExpiry)
                return _cachedCharacters;

            var client = await CreateClientAsync(ct);

            var response = await client.GetAsync("character/poe2", ct);
            if (!response.IsSuccessStatusCode)
                await ThrowCharacterApiExceptionAsync(response, ct);

            var json = await response.Content.ReadAsStringAsync(ct);
            ThrowIfMaintenancePage(json);

            _logger.LogDebug("Character API response ({Length} chars): {Preview}",
                json.Length, json.Length > 500 ? json[..500] : json);

            List<GggCharacterEntry> entries;

            try
            {
                var wrapped = System.Text.Json.JsonSerializer.Deserialize<GggCharacterListResponse>(json);
                entries = wrapped?.Characters ?? [];
            }
            catch (System.Text.Json.JsonException)
            {
                entries = System.Text.Json.JsonSerializer.Deserialize<List<GggCharacterEntry>>(json) ?? [];
            }

            _logger.LogDebug("Parsed {Count} characters from response", entries.Count);

            var result = entries
                .Select(c => new CharacterSummary(c.Name, c.Class, c.Level, c.Experience, c.League))
                .ToList();

            _cachedCharacters = result;
            _cacheExpiry = DateTimeOffset.UtcNow.AddMinutes(2);

            return result;
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    public async Task<CharacterDetail> GetCharacterAsync(string name, CancellationToken ct = default)
    {
        var encodedName = Uri.EscapeDataString(name);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var client = await CreateClientAsync(ct);
            var response = await client.GetAsync($"character/poe2/{encodedName}", ct);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60);
                _logger.LogWarning("Character API rate limited, retrying after {Seconds}s", retryAfter.TotalSeconds);
                await Task.Delay(retryAfter, ct);
                continue;
            }

            if (!response.IsSuccessStatusCode)
                await ThrowCharacterApiExceptionAsync(response, ct);

            var json = await response.Content.ReadAsStringAsync(ct);
            ThrowIfMaintenancePage(json);

            _logger.LogDebug("Character detail response ({Length} chars): {Preview}",
                json.Length, json.Length > 500 ? json[..500] : json);

            var wrapped = System.Text.Json.JsonSerializer.Deserialize<GggCharacterDetailResponse>(json);
            var entry = wrapped?.Character
                        ?? throw new InvalidOperationException("Failed to deserialize character detail response");

            _logger.LogDebug("Parsed character: Name={Name}, Level={Level}, XP={Xp}",
                entry.Name, entry.Level, entry.Experience);

            return new CharacterDetail(
                entry.Name,
                entry.Class,
                entry.Level,
                entry.Experience,
                entry.League,
                entry.Dead,
                MapItems(entry.Equipment),
                MapItems(entry.Skills),
                MapItems(entry.Jewels));
        }

        throw new HttpRequestException("Character API rate limited after 3 retries");
    }

    private async Task<HttpClient> CreateClientAsync(CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("GggCharacterApi");
        var tokens = _tokenStorage.GetTokens();

        if (tokens is not null)
        {
            if (tokens.ExpiresAt < DateTimeOffset.UtcNow.AddMinutes(5))
                await _oauthService.RefreshTokenAsync(ct);

            tokens = _tokenStorage.GetTokens();
            if (tokens is not null)
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        }

        return client;
    }

    private async Task ThrowCharacterApiExceptionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        _logger.LogWarning("Character API request failed with {StatusCode}: {Preview}",
            (int)response.StatusCode,
            Preview(body));

        throw new HttpRequestException(
            BuildCharacterApiErrorMessage(response.StatusCode, body),
            null,
            response.StatusCode);
    }

    private static void ThrowIfMaintenancePage(string body)
    {
        if (!LooksLikeHtml(body))
            return;

        throw new HttpRequestException(
            "GGG character service returned a maintenance page instead of character data. " +
            "You do not need to be in-game; try again after the patch or maintenance is finished.");
    }

    private static string BuildCharacterApiErrorMessage(HttpStatusCode statusCode, string body)
    {
        var status = (int)statusCode;

        if (statusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout)
        {
            return $"GGG character service is temporarily unavailable ({status}). " +
                   "This usually means maintenance or patching. You do not need to be in-game; try again when GGG is back up.";
        }

        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return $"GGG rejected character access ({status}). Reconnect on the Authorization page and try again.";
        }

        if (statusCode == HttpStatusCode.TooManyRequests)
        {
            return "GGG character service is rate limiting requests. Wait a minute, then try Refresh XP again.";
        }

        var details = LooksLikeHtml(body) ? "" : NormalizeDetails(body);
        return string.IsNullOrWhiteSpace(details)
            ? $"GGG character service returned HTTP {status}. Try again later."
            : $"GGG character service returned HTTP {status}: {details}";
    }

    private static string Preview(string body)
    {
        var preview = NormalizeDetails(body);
        return preview.Length > 500 ? preview[..500] : preview;
    }

    private static string NormalizeDetails(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return "";

        var normalized = string.Join(' ', body.Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length > 220 ? normalized[..220] + "..." : normalized;
    }

    private static bool LooksLikeHtml(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return false;

        var trimmed = body.TrimStart();
        return trimmed.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
               trimmed.Contains("<body", StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<CharacterItem> MapItems(List<GggCharacterItem>? items)
    {
        return items?.Select(MapItem).ToList() ?? [];
    }

    private static CharacterItem MapItem(GggCharacterItem item)
    {
        var name = string.IsNullOrWhiteSpace(item.Name) ? item.TypeLine : item.Name.Trim();
        var typeLine = item.TypeLine.Trim();

        return new CharacterItem
        {
            Id = item.Id ?? "",
            Name = name,
            TypeLine = typeLine,
            BaseType = item.BaseType ?? "",
            InventoryId = item.InventoryId ?? "",
            Rarity = ResolveRarity(item),
            ItemLevel = item.ItemLevel ?? item.DisplayItemLevel ?? 0,
            Identified = item.Identified,
            Corrupted = item.Corrupted ?? false,
            Icon = item.Icon,
            X = item.X ?? 0,
            Y = item.Y ?? 0,
            W = item.W ?? 1,
            H = item.H ?? 1,
            StackSize = item.StackSize,
            ImplicitMods = item.ImplicitMods ?? [],
            ExplicitMods = item.ExplicitMods ?? [],
            RuneMods = item.RuneMods ?? [],
            CraftedMods = item.CraftedMods ?? [],
            FracturedMods = item.FracturedMods ?? [],
            DesecratedMods = item.DesecratedMods ?? [],
            EnchantMods = item.EnchantMods ?? [],
            UtilityMods = item.UtilityMods ?? [],
            Properties = item.Properties?.Select(MapProperty).ToList() ?? [],
            Requirements = item.Requirements?.Select(MapProperty).ToList() ?? [],
            Sockets = item.Sockets?.Select(s => new CharacterItemSocket(s.Group, s.Type, s.Item, s.Attr)).ToList() ?? [],
            SocketedItems = item.SocketedItems?.Select(MapItem).ToList() ?? []
        };
    }

    private static CharacterItemProperty MapProperty(GggCharacterItemProperty property)
    {
        string? value = null;
        if (property.Values is { Count: > 0 } && property.Values[0] is { Count: > 0 })
            value = property.Values[0][0]?.ToString();

        return new CharacterItemProperty(property.Name, value);
    }

    private static string ResolveRarity(GggCharacterItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.Rarity))
            return item.Rarity;

        if (!string.IsNullOrWhiteSpace(item.FrameTypeId))
            return item.FrameTypeId;

        return item.FrameType switch
        {
            0 => "Normal",
            1 => "Magic",
            2 => "Rare",
            3 => "Unique",
            4 => "Gem",
            5 => "Currency",
            _ => ""
        };
    }
}
