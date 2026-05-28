using System.Net.Http.Json;
using System.Text.Json;
using Sift.API.Models;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.GggApi;

public class BaseItemDataService : IBaseItemDataService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private Dictionary<string, BaseItemDefenses>? _lookup;
    private List<string>? _allBaseNames;

    public BaseItemDataService(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_lookup is not null) return;

        await _initLock.WaitAsync(cancellationToken);
        try
        {
            if (_lookup is not null) return;

            var client = _httpClientFactory.CreateClient("RePoE");
            var items = await client.GetFromJsonAsync<Dictionary<string, RePoEBaseItem>>(
                "poe2/base_items.min.json", cancellationToken)
                ?? throw new InvalidOperationException("Failed to fetch base item data");

            var entries = new List<(string Name, string GroupKey, int? Armour, int? Evasion, int? EnergyShield, int Total)>();
            foreach (var item in items.Values)
            {
                if (string.IsNullOrEmpty(item.Name) || item.Properties is null || string.IsNullOrEmpty(item.ItemClass))
                    continue;

                var armour = TryGetDefenseValue(item.Properties, "armour");
                var evasion = TryGetDefenseValue(item.Properties, "evasion");
                var energyShield = TryGetDefenseValue(item.Properties, "energy_shield");

                if (armour is null && evasion is null && energyShield is null) continue;

                var groupKey = BuildGroupKey(item.ItemClass, armour, evasion, energyShield);
                var total = (armour ?? 0) + (evasion ?? 0) + (energyShield ?? 0);
                entries.Add((item.Name, groupKey, armour, evasion, energyShield, total));
            }

            var lookup = new Dictionary<string, BaseItemDefenses>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in entries.GroupBy(e => e.GroupKey, StringComparer.OrdinalIgnoreCase))
            {
                var ranked = group.OrderByDescending(e => e.Total).ToList();
                for (var i = 0; i < ranked.Count; i++)
                {
                    var e = ranked[i];
                    lookup.TryAdd(e.Name, new BaseItemDefenses(e.Armour, e.Evasion, e.EnergyShield, i + 1, ranked.Count));
                }
            }

            var allNames = items.Values
                .Where(i => !string.IsNullOrEmpty(i.Name))
                .Select(i => i.Name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(n => n.Length)
                .ToList();

            _allBaseNames = allNames;
            _lookup = lookup;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public BaseItemDefenses? GetBaseDefenses(string typeLine)
    {
        if (_lookup is null) return null;
        return _lookup.GetValueOrDefault(typeLine);
    }

    public string? ResolveBaseType(string fullName)
    {
        if (_allBaseNames is null) return null;

        foreach (var baseName in _allBaseNames)
        {
            var idx = fullName.IndexOf(baseName, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) continue;

            var before = idx > 0 ? fullName[idx - 1] : ' ';
            var after = idx + baseName.Length < fullName.Length ? fullName[idx + baseName.Length] : ' ';
            if (before == ' ' && after == ' ')
                return baseName;
        }

        return null;
    }

    private static string BuildGroupKey(string itemClass, int? armour, int? evasion, int? energyShield)
    {
        var parts = new List<string>(4) { itemClass };
        if (armour.HasValue) parts.Add("AR");
        if (evasion.HasValue) parts.Add("EV");
        if (energyShield.HasValue) parts.Add("ES");
        return string.Join("|", parts);
    }

    private static int? TryGetDefenseValue(Dictionary<string, JsonElement> properties, string key)
    {
        if (!properties.TryGetValue(key, out var element)) return null;
        if (element.ValueKind != JsonValueKind.Object) return null;
        if (element.TryGetProperty("max", out var max) && max.ValueKind == JsonValueKind.Number)
            return max.GetInt32();
        return null;
    }
}
