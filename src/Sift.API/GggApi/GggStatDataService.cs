using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.GggApi;

public partial class GggStatDataService : IStatDataService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private readonly object _resolveCacheLock = new();
    private List<StatPattern>? _patterns;
    private Dictionary<string, string>? _currencyImages;
    private readonly Dictionary<string, ResolvedPattern?> _resolveCache = new(StringComparer.OrdinalIgnoreCase);

    public GggStatDataService(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_patterns is not null) return;

        await _initLock.WaitAsync(cancellationToken);
        try
        {
            if (_patterns is not null) return;

            var client = _httpClientFactory.CreateClient("GggApi");
            var response = await client.GetFromJsonAsync<GggTradeStatsResponse>("api/trade2/data/stats", cancellationToken)
                           ?? throw new InvalidOperationException("Failed to fetch stat data");

            var patterns = new List<StatPattern>();
            foreach (var category in response.Result)
            {
                foreach (var entry in category.Entries)
                {
                    var escaped = Regex.Escape(entry.Text);
                    var regexPattern = escaped.Replace(@"\#", @"[+-]?(\d+\.?\d*)");
                    try
                    {
                        var regex = new Regex($"^{regexPattern}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
                        var statCategory = ParseCategory(entry.Type);
                        patterns.Add(new StatPattern(entry.Id, entry.Text, regex, statCategory));
                    }
                    catch (RegexParseException)
                    {
                    }
                }
            }

            _patterns = patterns;
            lock (_resolveCacheLock)
                _resolveCache.Clear();

            try
            {
                var staticData = await client.GetFromJsonAsync<GggTradeStaticResponse>("api/trade2/data/static", cancellationToken);
                if (staticData?.Result is not null)
                {
                    var images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var category in staticData.Result)
                    {
                        if (category.Entries is null) continue;
                        foreach (var entry in category.Entries)
                        {
                            if (!string.IsNullOrEmpty(entry.Id) && !string.IsNullOrEmpty(entry.Image))
                                images.TryAdd(entry.Id, entry.Image);
                        }
                    }
                    _currencyImages = images;
                }
            }
            catch
            {
                _currencyImages = new Dictionary<string, string>();
            }
        }
        finally
        {
            _initLock.Release();
        }
    }

    public ResolvedMod? ResolveModText(string modText)
    {
        if (_patterns is null) return null;

        var tagMatch = TagSuffix().Match(modText);
        var tag = tagMatch.Success
            ? tagMatch.Groups[1].Value.ToLowerInvariant()
            : null;
        var preferredPrefix = PreferredStatIdPrefix(tag);
        var normalized = tagMatch.Success
            ? modText[..tagMatch.Index].Trim()
            : modText.Trim();
        normalized = NormalizeCopiedStatText(normalized);
        var cacheKey = $"{preferredPrefix}|{normalized}";

        lock (_resolveCacheLock)
        {
            if (_resolveCache.TryGetValue(cacheKey, out var cached))
                return cached is null ? null : new ResolvedMod(cached.StatId, modText, cached.Value);
        }

        ResolvedPattern? fallback = null;
        foreach (var pattern in _patterns)
        {
            var match = pattern.Regex.Match(normalized);
            if (!match.Success) continue;

            var value = ParseValue(match);
            var resolved = new ResolvedPattern(pattern.Id, value);
            if (preferredPrefix is not null
                && !pattern.Id.StartsWith(preferredPrefix, StringComparison.OrdinalIgnoreCase))
            {
                fallback ??= resolved;
                continue;
            }

            lock (_resolveCacheLock)
                _resolveCache[cacheKey] = resolved;

            return new ResolvedMod(pattern.Id, modText, value);
        }

        if (fallback is not null)
        {
            lock (_resolveCacheLock)
                _resolveCache[cacheKey] = fallback;
            return new ResolvedMod(fallback.StatId, modText, fallback.Value);
        }

        lock (_resolveCacheLock)
            _resolveCache[cacheKey] = null;

        return null;
    }

    public string? GetCurrencyImageUrl(string currencyId)
    {
        if (_currencyImages is null) return null;
        return _currencyImages.GetValueOrDefault(currencyId);
    }

    public string? ResolveModTemplate(string modTemplateText)
    {
        if (_patterns is null || string.IsNullOrEmpty(modTemplateText)) return null;

        var line = modTemplateText.Split('\n')[0];

        var stripped = BracketPipe().Replace(line, m => m.Groups[1].Value);
        stripped = BracketSimple().Replace(stripped, m => m.Groups[1].Value);

        var concrete = RangePattern().Replace(stripped, m => m.Groups[1].Value);

        return ResolveModText(concrete)?.StatId;
    }

    public IReadOnlyList<(string StatId, string Text)> SearchStats(string searchText, int maxResults = 20)
    {
        if (_patterns is null || string.IsNullOrWhiteSpace(searchText))
            return [];

        return _patterns
            .Where(p => p.Text.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            .Take(maxResults)
            .Select(p => (p.Id, p.Text))
            .ToList();
    }

    [GeneratedRegex(@"\[(?:[^\]|]*?\|)([^\]]+)\]")]
    private static partial Regex BracketPipe();

    [GeneratedRegex(@"\[([^\]|]+)\]")]
    private static partial Regex BracketSimple();

    [GeneratedRegex(@"\((\d+)-\d+\)")]
    private static partial Regex RangePattern();

    [GeneratedRegex(@"\s*\((augmented|crafted|desecrated|implicit|enchant|fractured|rune|mutated)\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TagSuffix();

    [GeneratedRegex(@"(?<=\d)\([+-]?\d+(?:\.\d+)?-[+-]?\d+(?:\.\d+)?\)")]
    private static partial Regex InlineRollRange();

    [GeneratedRegex(@"^Has\s+([+-]?\d+(?:\.\d+)?)\s+Charm\s+Slots$", RegexOptions.IgnoreCase)]
    private static partial Regex CharmSlotsPlural();

    private static string NormalizeCopiedStatText(string text)
    {
        var withoutRollRanges = InlineRollRange().Replace(text, string.Empty);
        return CharmSlotsPlural().Replace(withoutRollRanges, "Has $1 Charm Slot");
    }

    private static double? ParseValue(Match match)
    {
        return match.Groups.Count > 1 && double.TryParse(match.Groups[1].Value, out var parsed)
            ? parsed
            : null;
    }

    private static string? PreferredStatIdPrefix(string? tag) => tag switch
    {
        "crafted" => "crafted.",
        "desecrated" => "desecrated.",
        "implicit" => "implicit.",
        "enchant" => "enchant.",
        "fractured" => "fractured.",
        "rune" => "rune.",
        _ => null
    };

    private static StatCategory ParseCategory(string type) => type.ToLowerInvariant() switch
    {
        "explicit" => StatCategory.Explicit,
        "implicit" => StatCategory.Implicit,
        "crafted" => StatCategory.Crafted,
        "enchant" => StatCategory.Enchant,
        "pseudo" => StatCategory.Pseudo,
        _ => StatCategory.Explicit
    };

    internal record StatPattern(string Id, string Text, Regex Regex, StatCategory Category);

    private sealed record ResolvedPattern(string StatId, double? Value);
}
