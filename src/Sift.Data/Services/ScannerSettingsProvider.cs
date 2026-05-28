using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;

namespace Sift.Data.Services;

public class ScannerSettingsProvider : IScannerSettingsProvider
{
    private readonly IDbContextFactory<SiftDbContext> _dbFactory;

    public string League { get; private set; } = "";
    public bool AutoScan { get; private set; } = true;
    public int StatThreshold { get; private set; } = 90;
    public bool WeightedResistances { get; private set; }
    public bool WeightedAttributes { get; private set; }
    public bool InstantBuyout { get; private set; } = true;
    public bool MatchRarity { get; private set; }
    public bool MatchBaseType { get; private set; }
    public bool AutoLowerThreshold { get; private set; } = true;
    public int AlertChaos { get; private set; } = 50;
    public int AlertExalted { get; private set; } = 5;
    public int AlertDivine { get; private set; } = 1;
    public int AlertAnnul { get; private set; } = 1;
    public HashSet<string> ExcludedStatIds { get; private set; } = [];

    public ScannerSettingsProvider(IDbContextFactory<SiftDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task LoadAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();

        var settings = await db.Settings.ToListAsync();
        var map = settings.ToDictionary(s => s.Key, s => s.Value);

        League = map.GetValueOrDefault("SelectedLeague", "");
        AutoScan = map.GetValueOrDefault("ScannerAutoScan") != "false";
        if (map.TryGetValue("ScannerStatThreshold", out var t) && int.TryParse(t, out var tv))
            StatThreshold = tv;
        WeightedResistances = map.GetValueOrDefault("ScannerWeightedResistances") == "true";
        WeightedAttributes = map.GetValueOrDefault("ScannerWeightedAttributes") == "true";
        InstantBuyout = true;
        MatchRarity = map.GetValueOrDefault("ScannerMatchRarity") == "true";
        MatchBaseType = map.GetValueOrDefault("ScannerMatchBaseType") == "true";
        AutoLowerThreshold = map.GetValueOrDefault("ScannerAutoLowerThreshold") != "false";

        if (map.TryGetValue("ScannerAlertChaos", out var ac) && int.TryParse(ac, out var acv)) AlertChaos = acv;
        if (map.TryGetValue("ScannerAlertExalted", out var ae) && int.TryParse(ae, out var aev)) AlertExalted = aev;
        if (map.TryGetValue("ScannerAlertDivine", out var ad) && int.TryParse(ad, out var adv)) AlertDivine = adv;
        if (map.TryGetValue("ScannerAlertAnnul", out var aa) && int.TryParse(aa, out var aav)) AlertAnnul = aav;

        ExcludedStatIds = [];
        if (map.TryGetValue("ScannerExcludedMods", out var excluded))
        {
            try
            {
                var mods = JsonSerializer.Deserialize<List<ExcludedModDto>>(excluded);
                if (mods is not null)
                    ExcludedStatIds = mods.Select(m => m.StatId).ToHashSet();
            }
            catch { }
        }

        if (ExcludedStatIds.Count == 0)
        {
            ExcludedStatIds =
            [
                "explicit.stat_803737631",
                "explicit.stat_1263695895",
                "explicit.stat_789117908",
                "explicit.stat_1443060084",
                "explicit.stat_2062174346",
                "explicit.stat_3767873853",
                "explicit.stat_3767873854",
                "explicit.stat_3917489142",
                "explicit.stat_3639275092",
            ];
        }
    }

    private record ExcludedModDto(string StatId, string Text);
}
