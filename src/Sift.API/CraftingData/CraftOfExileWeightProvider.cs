using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Sift.API.CraftingData;

public class CraftOfExileWeightProvider
{
    private const string ResourceName = "Sift.API.CraftingData.poec_data.json";

    private readonly ILogger<CraftOfExileWeightProvider> _logger;

    private Dictionary<(string modGroup, int coeBaseId, int ilvl), int> _weights = new();

    private Dictionary<string, int> _baseNameToId = new(StringComparer.OrdinalIgnoreCase);

    public bool IsInitialized { get; private set; }

    public CraftOfExileWeightProvider(ILogger<CraftOfExileWeightProvider> logger)
    {
        _logger = logger;
    }

    public void Initialize()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                _logger.LogWarning("CoE data resource not found ({Resource}); tier estimation will be used", ResourceName);
                return;
            }

            using var reader = new StreamReader(stream);
            var json = reader.ReadToEnd();

            ParseJson(json);
            IsInitialized = true;
            _logger.LogInformation("CoE weight provider initialized: {WeightCount} weights, {BaseCount} bases",
                _weights.Count, _baseNameToId.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize CoE weight provider; tier estimation will be used");
        }
    }

    internal void InitializeFromJson(string json)
    {
        ParseJson(json);
        IsInitialized = true;
    }

    public int ResolveCoeBaseId(IEnumerable<string> tags, string itemClass)
    {
        var tagSet = tags as HashSet<string> ?? new HashSet<string>(tags);

        if (tagSet.Contains("bow")) return GetBaseId("Bow");
        if (tagSet.Contains("crossbow")) return GetBaseId("Crossbow");
        if (tagSet.Contains("quarterstaff")) return GetBaseId("Quarterstaff");
        if (tagSet.Contains("focus")) return GetBaseId("Focus");
        if (tagSet.Contains("trap_tool")) return GetBaseId("Trap");

        if (tagSet.Contains("wand"))
        {
            if (tagSet.Contains("no_cold_spell_mods") && tagSet.Contains("no_lightning_spell_mods"))
                return GetBaseId("Wand (Fire)");
            if (tagSet.Contains("no_fire_spell_mods") && tagSet.Contains("no_lightning_spell_mods"))
                return GetBaseId("Wand (Cold)");
            if (tagSet.Contains("no_fire_spell_mods") && tagSet.Contains("no_cold_spell_mods"))
                return GetBaseId("Wand (Lightning)");
            return GetBaseId("Wand");
        }

        if (tagSet.Contains("staff"))
        {
            if (tagSet.Contains("no_cold_spell_mods") && tagSet.Contains("no_lightning_spell_mods"))
                return GetBaseId("Staff (Fire)");
            if (tagSet.Contains("no_fire_spell_mods") && tagSet.Contains("no_lightning_spell_mods"))
                return GetBaseId("Staff (Cold)");
            if (tagSet.Contains("no_fire_spell_mods") && tagSet.Contains("no_cold_spell_mods"))
                return GetBaseId("Staff (Lightning)");
            return GetBaseId("Staff");
        }

        if (tagSet.Contains("sceptre"))
        {
            if (tagSet.Contains("onehand")) return GetBaseId("One Hand Mace");
            return GetBaseId("Sceptre");
        }

        if (tagSet.Contains("mace"))
        {
            if (tagSet.Contains("twohand")) return GetBaseId("Two Hand Mace");
            return GetBaseId("One Hand Mace");
        }

        if (tagSet.Contains("sword"))
        {
            if (tagSet.Contains("twohand")) return GetBaseId("Two Hand Sword");
            return GetBaseId("One Hand Sword");
        }

        if (tagSet.Contains("axe"))
        {
            if (tagSet.Contains("twohand")) return GetBaseId("Two Hand Axe");
            return GetBaseId("One Hand Axe");
        }

        if (tagSet.Contains("spear")) return GetBaseId("Spear");

        if (tagSet.Contains("flail")) return GetBaseId("Flail");

        if (tagSet.Contains("shield"))
        {
            if (tagSet.Contains("str_shield")) return GetBaseId("Shield (STR)");
            if (tagSet.Contains("dex_shield")) return GetBaseId("Shield (DEX)");
            if (tagSet.Contains("int_shield")) return GetBaseId("Shield (INT)");
            if (tagSet.Contains("str_dex_shield")) return GetBaseId("Shield (STR/DEX)");
            if (tagSet.Contains("str_int_shield")) return GetBaseId("Shield (STR/INT)");
            if (tagSet.Contains("dex_int_shield")) return GetBaseId("Shield (DEX/INT)");
            return GetBaseId("Shield");
        }

        if (tagSet.Contains("ring")) return GetBaseId("Ring");
        if (tagSet.Contains("amulet")) return GetBaseId("Amulet");
        if (tagSet.Contains("belt")) return GetBaseId("Belt");
        if (tagSet.Contains("quiver")) return GetBaseId("Quiver");

        var armourClass = itemClass switch
        {
            "Body Armour" or "Body Armours" => "Body Armour",
            "Boots" => "Boots",
            "Gloves" => "Gloves",
            "Helmet" or "Helmets" => "Helmet",
            _ => null
        };

        if (armourClass is not null)
        {
            var attrSuffix = ResolveArmourAttribute(tagSet);
            var baseName = attrSuffix is not null ? $"{armourClass} ({attrSuffix})" : armourClass;
            return GetBaseId(baseName);
        }

        return -1;
    }

    public bool TryGetWeight(string modGroup, int coeBaseId, int requiredLevel, out int weight)
    {
        if (coeBaseId < 0)
        {
            weight = 0;
            return false;
        }
        return _weights.TryGetValue((modGroup, coeBaseId, requiredLevel), out weight);
    }

    private int GetBaseId(string baseName)
    {
        return _baseNameToId.TryGetValue(baseName, out var id) ? id : -1;
    }

    private static string? ResolveArmourAttribute(HashSet<string> tags)
    {
        if (tags.Contains("str_dex_int_armour")) return "STR/DEX/INT";
        if (tags.Contains("str_dex_armour")) return "STR/DEX";
        if (tags.Contains("str_int_armour")) return "STR/INT";
        if (tags.Contains("dex_int_armour")) return "DEX/INT";
        if (tags.Contains("str_armour")) return "STR";
        if (tags.Contains("dex_armour")) return "DEX";
        if (tags.Contains("int_armour")) return "INT";
        return null;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private void ParseJson(string json)
    {
        var data = JsonSerializer.Deserialize<CoeData>(json, JsonOptions);
        if (data is null) return;

        var baseNameToId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (data.Bases?.Seq is not null)
        {
            foreach (var b in data.Bases.Seq)
            {
                if (b.IdBase > 0 && !string.IsNullOrEmpty(b.NameBase))
                    baseNameToId.TryAdd(b.NameBase, b.IdBase);
            }
        }

        var modIdToGroups = new Dictionary<int, List<string>>();
        if (data.Modifiers?.Seq is not null)
        {
            foreach (var m in data.Modifiers.Seq)
            {
                if (m.Affix is not ("prefix" or "suffix")) continue;
                if (m.IdModifier <= 0) continue;

                var groups = ParseModGroups(m.Modgroups);
                if (groups.Count > 0)
                    modIdToGroups[m.IdModifier] = groups;
            }
        }

        var weights = new Dictionary<(string modGroup, int coeBaseId, int ilvl), int>();
        if (data.Tiers is not null)
        {
            foreach (var (modIdStr, baseTiers) in data.Tiers)
            {
                if (!int.TryParse(modIdStr, out var modId)) continue;
                if (!modIdToGroups.TryGetValue(modId, out var groups)) continue;

                foreach (var (baseIdStr, tierList) in baseTiers)
                {
                    if (!int.TryParse(baseIdStr, out var baseId)) continue;

                    foreach (var tier in tierList)
                    {
                        if (tier.Ilvl <= 0) continue;
                        foreach (var group in groups)
                        {
                            var key = (group, baseId, tier.Ilvl);
                            weights.TryAdd(key, tier.Weighting);
                        }
                    }
                }
            }
        }

        _baseNameToId = baseNameToId;
        _weights = weights;
    }

    private static List<string> ParseModGroups(string? modgroupsJson)
    {
        if (string.IsNullOrEmpty(modgroupsJson)) return [];

        try
        {
            var groups = JsonSerializer.Deserialize<List<string>>(modgroupsJson);
            return groups ?? [];
        }
        catch
        {
            return [];
        }
    }

    private record CoeData
    {
        [JsonPropertyName("modifiers")] public CoeModifiers? Modifiers { get; init; }
        [JsonPropertyName("tiers")] public Dictionary<string, Dictionary<string, List<CoeTier>>>? Tiers { get; init; }
        [JsonPropertyName("bases")] public CoeBases? Bases { get; init; }
    }

    private record CoeModifiers
    {
        [JsonPropertyName("seq")] public List<CoeModifier>? Seq { get; init; }
    }

    private record CoeModifier
    {
        [JsonPropertyName("id_modifier")] public int IdModifier { get; init; }
        [JsonPropertyName("modgroups")] public string? Modgroups { get; init; }
        [JsonPropertyName("affix")] public string? Affix { get; init; }
    }

    private record CoeTier
    {
        [JsonPropertyName("ilvl")] public int Ilvl { get; init; }
        [JsonPropertyName("weighting")] public int Weighting { get; init; }
    }

    private record CoeBases
    {
        [JsonPropertyName("seq")] public List<CoeBase>? Seq { get; init; }
    }

    private record CoeBase
    {
        [JsonPropertyName("id_base")] public int IdBase { get; init; }
        [JsonPropertyName("name_base")] public string? NameBase { get; init; }
    }
}
