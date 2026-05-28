using System.Net.Http.Json;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.PricingData;

public class PoeNinjaClient
{
    private readonly IHttpClientFactory _httpClientFactory;

    public PoeNinjaClient(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public async Task<string?> ResolveLeagueSlugAsync(string leagueDisplayName, CancellationToken ct = default)
    {
        var client = _httpClientFactory.CreateClient("PoeNinja");
        var state = await client.GetFromJsonAsync<PoeNinjaIndexState>("data/index-state", ct);

        var all = (state?.EconomyLeagues ?? []).Concat(state?.OldEconomyLeagues ?? []);
        var match = all.FirstOrDefault(l =>
            l.DisplayName.Equals(leagueDisplayName, StringComparison.OrdinalIgnoreCase));

        return match?.Url;
    }

    public async Task<IReadOnlyList<CachedPriceEntry>> FetchOverviewAsync(
        string leagueSlug, string leagueName, string type, CancellationToken ct = default)
    {
        var client = _httpClientFactory.CreateClient("PoeNinja");
        var url = $"economy/exchange/{Uri.EscapeDataString(leagueSlug)}/overview" +
                  $"?league={Uri.EscapeDataString(leagueName)}&type={Uri.EscapeDataString(type)}";

        var response = await client.GetFromJsonAsync<PoeNinjaOverviewResponse>(url, ct);
        if (response?.Lines is null || response.Items is null || response.Core is null)
            return [];

        var itemLookup = new Dictionary<string, PoeNinjaOverviewItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in response.Items)
            itemLookup.TryAdd(item.Id, item);

        if (response.Core.Items is not null)
        {
            foreach (var coreItem in response.Core.Items)
            {
                itemLookup.TryAdd(coreItem.Id, new PoeNinjaOverviewItem
                {
                    Id = coreItem.Id,
                    Name = coreItem.Name,
                    Image = coreItem.Image,
                    Category = coreItem.Category,
                    DetailsId = coreItem.DetailsId
                });
            }
        }

        var chaosRate = response.Core.Rates?.GetValueOrDefault("chaos", 1.0) ?? 1.0;
        var exaltedRate = response.Core.Rates?.GetValueOrDefault("exalted");
        var primaryCurrency = response.Core.Primary;
        var secondaryCurrency = response.Core.Secondary;

        var entries = new List<CachedPriceEntry>();
        var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in response.Lines)
        {
            if (!itemLookup.TryGetValue(line.Id, out var item))
                continue;

            entries.Add(new CachedPriceEntry
            {
                Name = item.Name,
                ChaosValue = line.PrimaryValue * chaosRate,
                DivineValue = line.PrimaryValue > 0.01 ? line.PrimaryValue : null,
                DetailsId = item.DetailsId,
                Icon = item.Image,
                NinjaId = item.Id,
                NinjaCategory = item.Category,
                PrimaryCurrency = primaryCurrency,
                SecondaryCurrency = secondaryCurrency,
                ExaltedPerDivine = exaltedRate,
                ChaosPerDivine = chaosRate,
                PrimaryValue = line.PrimaryValue,
                VolumePrimaryValue = line.VolumePrimaryValue,
                MaxVolumeCurrency = line.MaxVolumeCurrency,
                MaxVolumeRate = line.MaxVolumeRate,
                SparklineData = line.Sparkline?.Data?
                    .Select(d => d ?? 0.0)
                    .ToArray(),
                TotalChange = line.Sparkline?.TotalChange
            });
            addedNames.Add(item.Name);
        }

        if (response.Core.Primary is not null &&
            itemLookup.TryGetValue(response.Core.Primary, out var primaryItem) &&
            !addedNames.Contains(primaryItem.Name))
        {
            entries.Add(new CachedPriceEntry
            {
                Name = primaryItem.Name,
                ChaosValue = chaosRate,
                DivineValue = 1.0,
                DetailsId = primaryItem.DetailsId,
                Icon = primaryItem.Image,
                NinjaId = primaryItem.Id,
                NinjaCategory = primaryItem.Category,
                PrimaryCurrency = primaryCurrency,
                SecondaryCurrency = secondaryCurrency,
                ExaltedPerDivine = exaltedRate,
                ChaosPerDivine = chaosRate,
                PrimaryValue = 1.0
            });
        }

        return entries;
    }

    public async Task<PoeNinjaDetailsResponse?> FetchDetailsAsync(
        string leagueName,
        string type,
        string detailsId,
        CancellationToken ct = default)
    {
        var client = _httpClientFactory.CreateClient("PoeNinja");
        var url = "economy/exchange/current/details" +
                  $"?league={Uri.EscapeDataString(leagueName)}" +
                  $"&type={Uri.EscapeDataString(type)}" +
                  $"&id={Uri.EscapeDataString(detailsId)}";

        return await client.GetFromJsonAsync<PoeNinjaDetailsResponse>(url, ct);
    }
}
