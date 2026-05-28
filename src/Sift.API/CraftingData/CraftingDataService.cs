using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.API.CraftingData;

public class CraftingDataService : ICraftingDataService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ICraftingDataRepository _repository;
    private readonly IPricingDataService _pricingService;
    private readonly CraftOfExileWeightProvider? _coeWeightProvider;

    private List<ModDefinition> _mods = [];
    private List<CraftingBaseItem> _baseItems = [];
    private List<CurrencyDefinition> _currencies = [];
    private List<OmenDefinition> _omens = [];
    private List<EssenceDefinition> _essences = [];
    private List<AnointmentDefinition> _anointments = [];
    private List<ModDefinition> _lichMods = [];
    private List<ModDefinition> _essenceMods = [];
    private bool _hasBinaryWeights;

    private Dictionary<string, CraftingBaseItem> _baseItemById = new();
    private Dictionary<string, CraftingBaseItem> _baseItemByNameClass = new();

    private Dictionary<string, decimal> _marketPrices = new(StringComparer.OrdinalIgnoreCase);
    public bool HasMarketPrices => _marketPrices.Count > 0;

    private static readonly Dictionary<string, decimal> FallbackPrices = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Orb of Transmutation"] = 0.1m,
        ["Greater Orb of Transmutation"] = 1m,
        ["Perfect Orb of Transmutation"] = 5m,
        ["Orb of Augmentation"] = 0.1m,
        ["Greater Orb of Augmentation"] = 1m,
        ["Perfect Orb of Augmentation"] = 5m,
        ["Regal Orb"] = 2m,
        ["Greater Regal Orb"] = 8m,
        ["Perfect Regal Orb"] = 25m,
        ["Chaos Orb"] = 1m,
        ["Greater Chaos Orb"] = 5m,
        ["Perfect Chaos Orb"] = 15m,
        ["Exalted Orb"] = 10m,
        ["Greater Exalted Orb"] = 30m,
        ["Perfect Exalted Orb"] = 80m,
        ["Orb of Annulment"] = 4m,
        ["Fracturing Orb"] = 60m,
        ["Orb of Alchemy"] = 0.2m,
        ["Divine Orb"] = 150m,
        ["Orb of Chance"] = 0.1m,
        ["Vaal Orb"] = 1m,
        ["Gnawed Bone"] = 1m,
        ["Preserved Bone"] = 5m,
        ["Ancient Bone"] = 15m,
        ["Gnawed Jawbone"] = 1m,
        ["Preserved Jawbone"] = 5m,
        ["Ancient Jawbone"] = 15m,
        ["Gnawed Rib"] = 1m,
        ["Preserved Rib"] = 5m,
        ["Ancient Rib"] = 15m,
        ["Gnawed Collarbone"] = 1m,
        ["Preserved Collarbone"] = 5m,
        ["Ancient Collarbone"] = 15m,
        ["Omen of Light"] = 5m,
        ["Omen of Sinistral Exaltation"] = 20m,
        ["Omen of Dextral Exaltation"] = 20m,
        ["Omen of Greater Exaltation"] = 30m,
        ["Omen of Catalysing Exaltation"] = 25m,
        ["Omen of Sinistral Annulment"] = 12m,
        ["Omen of Dextral Annulment"] = 12m,
        ["Omen of Greater Annulment"] = 20m,
        ["Omen of Whittling"] = 15m,
        ["Omen of Dextral Erasure"] = 25m,
        ["Omen of Sinistral Erasure"] = 25m,
        ["Omen of Sinistral Coronation"] = 8m,
        ["Omen of Dextral Coronation"] = 8m,
        ["Omen of Dextral Crystallisation"] = 20m,
        ["Omen of Sinistral Crystallisation"] = 20m,
        ["Omen of Sinistral Necromancy"] = 15m,
        ["Omen of Dextral Necromancy"] = 15m,
        ["Omen of the Blackblooded"] = 30m,
        ["Omen of the Liege"] = 30m,
        ["Omen of the Sovereign"] = 30m,
        ["Lesser Essence of the Body"] = 0.5m,
        ["Essence of the Body"] = 1m,
        ["Greater Essence of the Body"] = 3m,
        ["Perfect Essence of the Body"] = 15m,
        ["Lesser Essence of the Mind"] = 0.5m,
        ["Essence of the Mind"] = 1m,
        ["Greater Essence of the Mind"] = 3m,
        ["Perfect Essence of the Mind"] = 15m,
        ["Lesser Essence of Enhancement"] = 0.5m,
        ["Essence of Enhancement"] = 1m,
        ["Greater Essence of Enhancement"] = 3m,
        ["Perfect Essence of Enhancement"] = 15m,
        ["Lesser Essence of Flames"] = 0.5m,
        ["Essence of Flames"] = 1m,
        ["Greater Essence of Flames"] = 3m,
        ["Perfect Essence of Flames"] = 20m,
        ["Lesser Essence of Ice"] = 0.5m,
        ["Essence of Ice"] = 1m,
        ["Greater Essence of Ice"] = 3m,
        ["Perfect Essence of Ice"] = 20m,
        ["Lesser Essence of Electricity"] = 0.5m,
        ["Essence of Electricity"] = 1m,
        ["Greater Essence of Electricity"] = 3m,
        ["Perfect Essence of Electricity"] = 20m,
        ["Lesser Essence of Insulation"] = 0.5m,
        ["Essence of Insulation"] = 1m,
        ["Greater Essence of Insulation"] = 3m,
        ["Perfect Essence of Insulation"] = 10m,
        ["Lesser Essence of Thawing"] = 0.5m,
        ["Essence of Thawing"] = 1m,
        ["Greater Essence of Thawing"] = 3m,
        ["Perfect Essence of Thawing"] = 10m,
        ["Lesser Essence of Grounding"] = 0.5m,
        ["Essence of Grounding"] = 1m,
        ["Greater Essence of Grounding"] = 3m,
        ["Perfect Essence of Grounding"] = 10m,
        ["Lesser Essence of Haste"] = 0.5m,
        ["Essence of Haste"] = 1m,
        ["Greater Essence of Haste"] = 3m,
        ["Perfect Essence of Haste"] = 25m,
        ["Lesser Essence of Abrasion"] = 0.5m,
        ["Essence of Abrasion"] = 1m,
        ["Greater Essence of Abrasion"] = 3m,
        ["Perfect Essence of Abrasion"] = 20m,
        ["Lesser Essence of Battle"] = 0.5m,
        ["Essence of Battle"] = 1m,
        ["Greater Essence of Battle"] = 3m,
        ["Perfect Essence of Battle"] = 20m,
        ["Lesser Essence of Seeking"] = 0.5m,
        ["Essence of Seeking"] = 1m,
        ["Greater Essence of Seeking"] = 3m,
        ["Perfect Essence of Seeking"] = 20m,
        ["Lesser Essence of Sorcery"] = 0.5m,
        ["Essence of Sorcery"] = 1m,
        ["Greater Essence of Sorcery"] = 3m,
        ["Perfect Essence of Sorcery"] = 20m,
        ["Lesser Essence of Alacrity"] = 0.5m,
        ["Essence of Alacrity"] = 1m,
        ["Greater Essence of Alacrity"] = 3m,
        ["Perfect Essence of Alacrity"] = 20m,
        ["Lesser Essence of Command"] = 0.5m,
        ["Essence of Command"] = 1m,
        ["Greater Essence of Command"] = 3m,
        ["Perfect Essence of Command"] = 20m,
        ["Lesser Essence of Ruin"] = 0.5m,
        ["Essence of Ruin"] = 1m,
        ["Greater Essence of Ruin"] = 3m,
        ["Perfect Essence of Ruin"] = 15m,
        ["Lesser Essence of the Infinite"] = 0.5m,
        ["Essence of the Infinite"] = 1m,
        ["Greater Essence of the Infinite"] = 3m,
        ["Perfect Essence of the Infinite"] = 15m,
        ["Lesser Essence of Opulence"] = 0.5m,
        ["Essence of Opulence"] = 1m,
        ["Greater Essence of Opulence"] = 3m,
        ["Perfect Essence of Opulence"] = 15m,
        ["Essence of Hysteria"] = 50m,
        ["Essence of Delirium"] = 50m,
        ["Essence of Horror"] = 50m,
        ["Essence of Insanity"] = 50m,
        ["Essence of the Abyss"] = 100m,
        ["Diluted Liquid Ire"] = 0.05m,
        ["Diluted Liquid Guilt"] = 0.05m,
        ["Diluted Liquid Greed"] = 0.05m,
        ["Liquid Envy"] = 0.1m,
        ["Liquid Disgust"] = 0.25m,
        ["Liquid Paranoia"] = 1m,
        ["Liquid Despair"] = 3m,
        ["Concentrated Liquid Fear"] = 8m,
        ["Concentrated Liquid Suffering"] = 20m,
        ["Concentrated Liquid Isolation"] = 50m,
    };

    public int TotalModCount => _mods.Count;
    public DateTime? LastUpdated { get; private set; }
    public bool IsInitialized { get; private set; }

    public CraftingDataService(
        IHttpClientFactory httpClientFactory,
        ICraftingDataRepository repository,
        IPricingDataService pricingService,
        CraftOfExileWeightProvider? coeWeightProvider = null)
    {
        _httpClientFactory = httpClientFactory;
        _repository = repository;
        _pricingService = pricingService;
        _coeWeightProvider = coeWeightProvider;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var lastSync = await _repository.GetLastSyncTimeAsync(ct);
        if (lastSync.HasValue && DateTimeOffset.UtcNow - lastSync.Value < TimeSpan.FromHours(24))
        {
            var cachedMods = await _repository.GetModsAsync(ct);
            var cachedBases = await _repository.GetBaseItemsAsync(ct);
            if (cachedMods.Count > 0 && cachedBases.Count > 0)
            {
                _mods = ApplyPatchNotes050Overrides(cachedMods);
                _baseItems = cachedBases.ToList();
                _hasBinaryWeights = DetectBinaryWeights(_mods);
                BuildLookups();
                BuildCurrenciesAndOmens();
                BuildEssences();
                BuildAnointments();
                BuildLichMods();
                BuildEssenceMods();
                InitializeCoeWeights();
                LastUpdated = lastSync.Value.DateTime;
                IsInitialized = true;
                return;
            }
        }

        await FetchAndCacheAsync(ct);
    }

    private void InitializeCoeWeights()
    {
        if (_coeWeightProvider is not null && !_coeWeightProvider.IsInitialized)
            _coeWeightProvider.Initialize();
    }

    private async Task FetchAndCacheAsync(CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("RePoE");

        var modsTask = client.GetStreamAsync("poe2/mods.min.json", ct);
        var basesTask = client.GetStreamAsync("poe2/base_items.min.json", ct);
        await Task.WhenAll(modsTask, basesTask);

        var rawMods = await JsonSerializer.DeserializeAsync<Dictionary<string, RePoeMod>>(
            await modsTask, cancellationToken: ct) ?? [];
        var rawBases = await JsonSerializer.DeserializeAsync<Dictionary<string, RePoeBaseItem>>(
            await basesTask, cancellationToken: ct) ?? [];

        var parsedMods = new List<ModDefinition>();
        var modsByGroup = new Dictionary<string, List<(string modId, int reqLevel)>>();

        foreach (var (modId, raw) in rawMods)
        {
            if (raw.Domain != "item") continue;
            if (raw.GenerationType is not ("prefix" or "suffix")) continue;

            var slotType = raw.GenerationType == "prefix" ? ModSlotType.Prefix : ModSlotType.Suffix;
            var group = raw.Groups?.FirstOrDefault() ?? raw.Type ?? modId;

            if (!modsByGroup.ContainsKey(group))
                modsByGroup[group] = [];
            modsByGroup[group].Add((modId, raw.RequiredLevel));

            var stats = (raw.Stats ?? []).Select(s =>
                new StatRange(s.Id ?? "", s.Min, s.Max)).ToList();

            var spawnWeights = (raw.SpawnWeights ?? []).Select(sw =>
                new SpawnWeight(sw.Tag ?? "", sw.Weight)).ToList();

            var addsTags = raw.AddsTags ?? [];
            var implicitTags = raw.ImplicitTags ?? [];

            parsedMods.Add(new ModDefinition
            {
                ModId = modId,
                Name = raw.Name ?? modId,
                SlotType = slotType,
                Group = group,
                RequiredLevel = raw.RequiredLevel,
                Tier = 0,
                Stats = stats,
                Text = raw.Text,
                Weight = 100,
                WeightIsEstimated = true,
                IsEssenceOnly = raw.IsEssenceOnly,
                Tags = implicitTags.ToList(),
                SpawnWeights = spawnWeights,
                AddsTags = addsTags.ToList(),
            });
        }

        foreach (var (group, members) in modsByGroup)
        {
            var sorted = members.OrderByDescending(m => m.reqLevel).ToList();
            for (int i = 0; i < sorted.Count; i++)
            {
                var mod = parsedMods.FirstOrDefault(m => m.ModId == sorted[i].modId);
                if (mod is not null)
                {
                    var idx = parsedMods.IndexOf(mod);
                    parsedMods[idx] = mod with { Tier = i + 1 };
                }
            }
        }

        var parsedBases = new List<CraftingBaseItem>();
        foreach (var (baseId, raw) in rawBases)
        {
            if (raw.Domain != "item") continue;
            if (raw.ReleaseState != "released") continue;
            if (raw.Tags is null || raw.Tags.Count == 0) continue;
            if (raw.ItemClass is "Currency" or "StackableCurrency" or "DivinationCard"
                or "MapFragment" or "Map" or "Omen" or "SoulCore" or "Breachstone"
                or "Active Skill Gem" or "Support Skill Gem" or "Meta Skill Gem"
                or "UncutSkillGemStackable" or "UncutSupportGemStackable" or "UncutReservationGemStackable")
                continue;

            var implicitTexts = new List<string>();
            if (raw.Implicits is { Count: > 0 })
            {
                foreach (var implicitModId in raw.Implicits)
                {
                    if (rawMods.TryGetValue(implicitModId, out var implMod) && implMod.Text is not null)
                    {
                        var text = System.Text.RegularExpressions.Regex.Replace(implMod.Text, @"\[[^\]|]+\|([^\]]+)\]", "$1");
                        text = System.Text.RegularExpressions.Regex.Replace(text, @"\[([^\]]+)\]", "$1");
                        implicitTexts.Add(text);
                    }
                }
            }

            parsedBases.Add(new CraftingBaseItem
            {
                Id = baseId,
                Name = raw.Name ?? baseId,
                ItemClass = raw.ItemClass ?? "Unknown",
                Tags = raw.Tags,
                DropLevel = raw.DropLevel,
                Implicits = implicitTexts,
            });
        }

        parsedMods = ApplyPatchNotes050Overrides(parsedMods);
        _mods = parsedMods;
        _baseItems = parsedBases;
        _hasBinaryWeights = DetectBinaryWeights(_mods);
        BuildLookups();
        BuildCurrenciesAndOmens();
        BuildEssences();
        BuildAnointments();
        BuildLichMods();
        BuildEssenceMods();

        await _repository.SaveModsAsync(parsedMods, ct);
        await _repository.SaveBaseItemsAsync(parsedBases, ct);
        await _repository.SetLastSyncTimeAsync(DateTimeOffset.UtcNow, ct);

        InitializeCoeWeights();

        LastUpdated = DateTime.UtcNow;
        IsInitialized = true;
    }

    private static List<ModDefinition> ApplyPatchNotes050Overrides(IEnumerable<ModDefinition> mods)
    {
        var result = new List<ModDefinition>();

        foreach (var mod in mods)
        {
            if (mod.ModId == "GlobalProjectileSkillGemLevelWeapon5" &&
                HasSpawnTag(mod, "bow") && HasSpawnTag(mod, "spear"))
            {
                result.Add(mod with
                {
                    SpawnWeights = mod.SpawnWeights
                        .Where(sw => sw.Tag is "bow" or "default")
                        .ToList(),
                });

                result.Add(SetSkillLevelModValue(mod, 4) with
                {
                    ModId = "GlobalProjectileSkillGemLevelWeapon5OneHand050",
                    SpawnWeights = mod.SpawnWeights
                        .Where(sw => sw.Tag is "spear" or "default")
                        .ToList(),
                });
                continue;
            }

            result.Add(mod.ModId switch
            {
                "GlobalProjectileSkillGemLevelTwoHandWeapon1" => SetSkillLevelModValue(mod, 1),
                "GlobalProjectileSkillGemLevelTwoHandWeapon2" => SetSkillLevelModValue(mod, 2),
                "GlobalProjectileSkillGemLevelTwoHandWeapon3" => SetSkillLevelModValue(mod, 3),
                "GlobalProjectileSkillGemLevelTwoHandWeapon4" => SetSkillLevelModValue(mod, 4),
                "GlobalProjectileSkillGemLevelTwoHandWeapon5" => SetSkillLevelModValue(mod, 5),
                "GlobalMeleeSkillGemLevelTwoHandWeapon1" => SetSkillLevelModValue(mod, 1),
                "GlobalMeleeSkillGemLevelTwoHandWeapon2" => SetSkillLevelModValue(mod, 2),
                "GlobalMeleeSkillGemLevelTwoHandWeapon3" => SetSkillLevelModValue(mod, 3),
                "GlobalMeleeSkillGemLevelTwoHandWeapon4" => SetSkillLevelModValue(mod, 4),
                "GlobalMeleeSkillGemLevelTwoHandWeapon5" => SetSkillLevelModValue(mod, 5),
                "GlobalMeleeSkillGemLevelWeapon5" => SetSkillLevelModValue(mod, 4),
                "GlobalProjectileSkillGemLevel2" => RemoveSpawnTags(mod, "quiver"),
                _ => mod,
            });
        }

        return result;
    }

    private static bool HasSpawnTag(ModDefinition mod, string tag) =>
        mod.SpawnWeights.Any(sw => sw.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase));

    private static ModDefinition RemoveSpawnTags(ModDefinition mod, params string[] tags)
    {
        var blocked = new HashSet<string>(tags, StringComparer.OrdinalIgnoreCase);
        return mod with
        {
            SpawnWeights = mod.SpawnWeights
                .Where(sw => !blocked.Contains(sw.Tag))
                .ToList(),
        };
    }

    private static ModDefinition SetSkillLevelModValue(ModDefinition mod, int value) =>
        mod with
        {
            Name = ReplaceLeadingSkillLevelValue(mod.Name, value),
            Text = mod.Text is null ? null : ReplaceLeadingSkillLevelValue(mod.Text, value),
            Stats = mod.Stats
                .Select(stat => stat.StatId.EndsWith("skill_gem_level_+", StringComparison.OrdinalIgnoreCase)
                    ? stat with { Min = value, Max = value }
                    : stat)
                .ToList(),
        };

    private static string ReplaceLeadingSkillLevelValue(string text, int value) =>
        Regex.Replace(text, @"\+\(?\d+(?:-\d+)?\)?(?=\s+to Level of all)", $"+{value}");

    private void BuildLookups()
    {
        _baseItemById = _baseItems.ToDictionary(b => b.Id);
        _baseItemByNameClass = new Dictionary<string, CraftingBaseItem>();
        foreach (var b in _baseItems)
        {
            var key = $"{b.Name}|{b.ItemClass}";
            _baseItemByNameClass.TryAdd(key, b);
        }
    }

    private void BuildCurrenciesAndOmens()
    {
        _currencies =
        [
            new() { Id = "orb_of_transmutation", Name = "Orb of Transmutation", Mechanic = CurrencyMechanic.Transmutation },
            new() { Id = "greater_orb_of_transmutation", Name = "Greater Orb of Transmutation", Mechanic = CurrencyMechanic.Transmutation, Tier = "greater", MinModLevel = 44 },
            new() { Id = "perfect_orb_of_transmutation", Name = "Perfect Orb of Transmutation", Mechanic = CurrencyMechanic.Transmutation, Tier = "perfect", MinModLevel = 70 },

            new() { Id = "orb_of_augmentation", Name = "Orb of Augmentation", Mechanic = CurrencyMechanic.Augmentation },
            new() { Id = "greater_orb_of_augmentation", Name = "Greater Orb of Augmentation", Mechanic = CurrencyMechanic.Augmentation, Tier = "greater", MinModLevel = 44 },
            new() { Id = "perfect_orb_of_augmentation", Name = "Perfect Orb of Augmentation", Mechanic = CurrencyMechanic.Augmentation, Tier = "perfect", MinModLevel = 70 },

            new() { Id = "regal_orb", Name = "Regal Orb", Mechanic = CurrencyMechanic.Regal },
            new() { Id = "greater_regal_orb", Name = "Greater Regal Orb", Mechanic = CurrencyMechanic.Regal, Tier = "greater", MinModLevel = 35 },
            new() { Id = "perfect_regal_orb", Name = "Perfect Regal Orb", Mechanic = CurrencyMechanic.Regal, Tier = "perfect", MinModLevel = 50 },

            new() { Id = "chaos_orb", Name = "Chaos Orb", Mechanic = CurrencyMechanic.Chaos },
            new() { Id = "greater_chaos_orb", Name = "Greater Chaos Orb", Mechanic = CurrencyMechanic.Chaos, Tier = "greater", MinModLevel = 35 },
            new() { Id = "perfect_chaos_orb", Name = "Perfect Chaos Orb", Mechanic = CurrencyMechanic.Chaos, Tier = "perfect", MinModLevel = 50 },

            new() { Id = "exalted_orb", Name = "Exalted Orb", Mechanic = CurrencyMechanic.Exalted },
            new() { Id = "greater_exalted_orb", Name = "Greater Exalted Orb", Mechanic = CurrencyMechanic.Exalted, Tier = "greater", MinModLevel = 35 },
            new() { Id = "perfect_exalted_orb", Name = "Perfect Exalted Orb", Mechanic = CurrencyMechanic.Exalted, Tier = "perfect", MinModLevel = 55 },

            new() { Id = "orb_of_annulment", Name = "Orb of Annulment", Mechanic = CurrencyMechanic.Annulment },
            new() { Id = "divine_orb", Name = "Divine Orb", Mechanic = CurrencyMechanic.Divine },
            new() { Id = "orb_of_alchemy", Name = "Orb of Alchemy", Mechanic = CurrencyMechanic.Alchemy },
            new() { Id = "vaal_orb", Name = "Vaal Orb", Mechanic = CurrencyMechanic.Vaal },
            new() { Id = "orb_of_chance", Name = "Orb of Chance", Mechanic = CurrencyMechanic.Chance },
            new() { Id = "fracturing_orb", Name = "Fracturing Orb", Mechanic = CurrencyMechanic.Fracture },
        ];

        _omens =
        [
            new() { Id = "omen_sinistral_exalt", Name = "Omen of Sinistral Exaltation", Effect = "Next Exalted Orb adds a prefix only", AffectedCurrency = "Exalted Orb", EffectType = OmenEffect.ForcePrefix, TargetSide = ModSlotType.Prefix },
            new() { Id = "omen_dextral_exalt", Name = "Omen of Dextral Exaltation", Effect = "Next Exalted Orb adds a suffix only", AffectedCurrency = "Exalted Orb", EffectType = OmenEffect.ForceSuffix, TargetSide = ModSlotType.Suffix },
            new() { Id = "omen_greater_exalt", Name = "Omen of Greater Exaltation", Effect = "Next Exalted Orb adds two modifiers", AffectedCurrency = "Exalted Orb", EffectType = OmenEffect.DoubleAction },
            new() { Id = "omen_catalysing_exalt", Name = "Omen of Catalysing Exaltation", Effect = "Next Exalted Orb consumes catalyst quality", AffectedCurrency = "Exalted Orb", EffectType = OmenEffect.CatalysingExalt },
            new() { Id = "omen_sinistral_erasure", Name = "Omen of Sinistral Erasure", Effect = "Next Chaos Orb rerolls suffixes only, preserving prefixes", AffectedCurrency = "Chaos Orb", EffectType = OmenEffect.ChaosPrefixErase, TargetSide = ModSlotType.Prefix },
            new() { Id = "omen_dextral_erasure", Name = "Omen of Dextral Erasure", Effect = "Next Chaos Orb rerolls prefixes only, preserving suffixes", AffectedCurrency = "Chaos Orb", EffectType = OmenEffect.ChaosSuffixErase, TargetSide = ModSlotType.Suffix },
            new() { Id = "omen_whittling", Name = "Omen of Whittling", Effect = "Next Chaos Orb removes the lowest level modifier", AffectedCurrency = "Chaos Orb", EffectType = OmenEffect.ChaosWhittling },
            new() { Id = "omen_sinistral_annul", Name = "Omen of Sinistral Annulment", Effect = "Next Annulment removes a prefix only", AffectedCurrency = "Orb of Annulment", EffectType = OmenEffect.ForceAnnulPrefix, TargetSide = ModSlotType.Prefix },
            new() { Id = "omen_dextral_annul", Name = "Omen of Dextral Annulment", Effect = "Next Annulment removes a suffix only", AffectedCurrency = "Orb of Annulment", EffectType = OmenEffect.ForceAnnulSuffix, TargetSide = ModSlotType.Suffix },
            new() { Id = "omen_dextral_crystallisation", Name = "Omen of Dextral Crystallisation", Effect = "Next Perfect/Corrupted Essence removes a suffix", AffectedCurrency = "Essence", EffectType = OmenEffect.ForceSuffix, TargetSide = ModSlotType.Suffix },
            new() { Id = "omen_sinistral_crystallisation", Name = "Omen of Sinistral Crystallisation", Effect = "Next Perfect/Corrupted Essence removes a prefix", AffectedCurrency = "Essence", EffectType = OmenEffect.ForcePrefix, TargetSide = ModSlotType.Prefix },
            new() { Id = "omen_of_light", Name = "Omen of Light", Effect = "Next Annulment targets the desecrated modifier", AffectedCurrency = "Orb of Annulment", EffectType = OmenEffect.OmenOfLight },
            new() { Id = "omen_abyssal_echoes", Name = "Omen of Abyssal Echoes", Effect = "Next desecrate reveal offers two sets of options (6 choices instead of 3)", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.AbyssalEchoes },
            new() { Id = "omen_sinistral_necromancy", Name = "Omen of Sinistral Necromancy", Effect = "Next desecrated modifier is forced to a prefix slot", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.SinistralNecromancy, TargetSide = ModSlotType.Prefix },
            new() { Id = "omen_dextral_necromancy", Name = "Omen of Dextral Necromancy", Effect = "Next desecrated modifier is forced to a suffix slot", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.DextralNecromancy, TargetSide = ModSlotType.Suffix },
            new() { Id = "omen_blackblooded", Name = "Omen of the Blackblooded", Effect = "Next desecrate reveals only Amanamu (Lich of Darkness) modifiers", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.Blackblooded },
            new() { Id = "omen_liege", Name = "Omen of the Liege", Effect = "Next desecrate reveals only Kurgal (Lich of the Depths) modifiers", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.Liege },
            new() { Id = "omen_sovereign", Name = "Omen of the Sovereign", Effect = "Next desecrate reveals only Ulaman (Lich of the Void) modifiers", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.Sovereign },
        ];
    }

    private void BuildEssences()
    {
        var allArmour = new[] { "Body Armour", "Boots", "Gloves", "Helmet", "Shield" };
        var allJewelry = new[] { "Ring", "Amulet", "Belt" };
        var allWeapons = new[] { "Bow", "Crossbow", "Staff", "Wand", "One Hand Mace", "Two Hand Mace", "One Hand Sword", "Two Hand Sword", "Sceptre", "Quarterstaff", "Spear", "Flail" };
        var allEquipment = allArmour.Concat(allJewelry).Concat(allWeapons).ToArray();
        var armourAndJewelry = allArmour.Concat(allJewelry).ToArray();

        var oneHandMelee = new[] { "One Hand Mace", "One Hand Sword", "Sceptre", "Flail" };
        var twoHandMelee = new[] { "Two Hand Mace", "Two Hand Sword", "Quarterstaff", "Spear" };
        var oneHandGroup = oneHandMelee.Concat(["Bow"]).ToArray();
        var twoHandGroup = twoHandMelee.Concat(["Crossbow"]).ToArray();
        var allMartialWeapons = oneHandGroup.Concat(twoHandGroup).ToArray();
        var meleeWeapons = oneHandMelee.Concat(twoHandMelee).ToArray();

        var mindTargets = new[] { "Belt", "Boots", "Gloves", "Helmet", "Ring", "Amulet" };
        var opulenceTargets = new[] { "Boots", "Gloves", "Helmet", "Ring", "Amulet" };

        _essences =
        [
            Ess("lesser_body", "Lesser Essence of the Body", "Body", EssenceTier.Lesser, "IncreasedLife", "+(30-39) to maximum Life", ItemRarity.Normal, armourAndJewelry, [
                V("IncreasedLife", "+(20-29) to maximum Life", "Ring", "Amulet"),
            ]),
            Ess("body", "Essence of the Body", "Body", EssenceTier.Normal, "IncreasedLife", "+(85-99) to maximum Life", ItemRarity.Normal, armourAndJewelry, [
                V("IncreasedLife", "+(70-84) to maximum Life", "Ring", "Amulet"),
            ]),
            Ess("greater_body", "Greater Essence of the Body", "Body", EssenceTier.Greater, "IncreasedLife", "+(100-119) to maximum Life", ItemRarity.Magic, armourAndJewelry, [
                V("IncreasedLife", "+(85-99) to maximum Life", "Amulet", "Boots", "Gloves", "Ring"),
            ]),
            Ess("perfect_body", "Perfect Essence of the Body", "Body", EssenceTier.Perfect, "IncreasedLifePercent", "(8-10)% increased maximum Life", ItemRarity.Rare, ["Body Armour"]),

            Ess("lesser_mind", "Lesser Essence of the Mind", "Mind", EssenceTier.Lesser, "IncreasedMana", "+(25-34) to maximum Mana", ItemRarity.Normal, mindTargets),
            Ess("mind", "Essence of the Mind", "Mind", EssenceTier.Normal, "IncreasedMana", "+(65-79) to maximum Mana", ItemRarity.Normal, mindTargets, [
                V("IncreasedMana", "+(80-89) to maximum Mana", "Ring", "Amulet"),
            ]),
            Ess("greater_mind", "Greater Essence of the Mind", "Mind", EssenceTier.Greater, "IncreasedMana", "+(80-89) to maximum Mana", ItemRarity.Magic, mindTargets, [
                V("IncreasedMana", "+(90-104) to maximum Mana", "Ring", "Amulet"),
            ]),
            Ess("perfect_mind", "Perfect Essence of the Mind", "Mind", EssenceTier.Perfect, "IncreasedManaPercent", "(4-6)% increased maximum Mana", ItemRarity.Rare, ["Ring"]),

            Ess("lesser_enhancement", "Lesser Essence of Enhancement", "Enhancement", EssenceTier.Lesser, "LocalIncreasedDefences", "(27-42)% increased Defences", ItemRarity.Normal, allArmour),
            Ess("enhancement", "Essence of Enhancement", "Enhancement", EssenceTier.Normal, "LocalIncreasedDefences", "(56-67)% increased Defences", ItemRarity.Normal, allArmour),
            Ess("greater_enhancement", "Greater Essence of Enhancement", "Enhancement", EssenceTier.Greater, "LocalIncreasedDefences", "(68-79)% increased Defences", ItemRarity.Magic, allArmour),
            Ess("perfect_enhancement", "Perfect Essence of Enhancement", "Enhancement", EssenceTier.Perfect, "GlobalIncreasedDefences", "(20-30)% increased Global Defences", ItemRarity.Rare, ["Amulet"]),

            Ess("lesser_flames", "Lesser Essence of Flames", "Flames", EssenceTier.Lesser, "LocalFireDamage", "Adds (4-6) to (7-10) Fire Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalFireDamage", "Adds (6-9) to (10-16) Fire Damage", twoHandGroup),
            ]),
            Ess("flames", "Essence of Flames", "Flames", EssenceTier.Normal, "LocalFireDamage", "Adds (20-24) to (32-37) Fire Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalFireDamage", "Adds (30-37) to (45-56) Fire Damage", twoHandGroup),
            ]),
            Ess("greater_flames", "Greater Essence of Flames", "Flames", EssenceTier.Greater, "LocalFireDamage", "Adds (35-44) to (56-71) Fire Damage", ItemRarity.Magic, allMartialWeapons, [
                V("LocalFireDamage", "Adds (56-70) to (84-107) Fire Damage", twoHandGroup),
            ]),
            Ess("perfect_flames", "Perfect Essence of Flames", "Flames", EssenceTier.Perfect, "EssenceExtraFireDamage", "Gain (15-20)% of Damage as Extra Fire Damage", ItemRarity.Rare, allMartialWeapons, [
                V("EssenceExtraFireDamage", "Gain (25-33)% of Damage as Extra Fire Damage", twoHandGroup),
            ]),

            Ess("lesser_ice", "Lesser Essence of Ice", "Ice", EssenceTier.Lesser, "LocalColdDamage", "Adds (3-5) to (6-9) Cold Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalColdDamage", "Adds (5-8) to (9-14) Cold Damage", twoHandGroup),
            ]),
            Ess("ice", "Essence of Ice", "Ice", EssenceTier.Normal, "LocalColdDamage", "Adds (17-20) to (26-32) Cold Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalColdDamage", "Adds (25-30) to (38-46) Cold Damage", twoHandGroup),
            ]),
            Ess("greater_ice", "Greater Essence of Ice", "Ice", EssenceTier.Greater, "LocalColdDamage", "Adds (31-38) to (47-59) Cold Damage", ItemRarity.Magic, allMartialWeapons, [
                V("LocalColdDamage", "Adds (46-57) to (70-88) Cold Damage", twoHandGroup),
            ]),
            Ess("perfect_ice", "Perfect Essence of Ice", "Ice", EssenceTier.Perfect, "EssenceExtraColdDamage", "Gain (15-20)% of Damage as Extra Cold Damage", ItemRarity.Rare, allMartialWeapons, [
                V("EssenceExtraColdDamage", "Gain (25-33)% of Damage as Extra Cold Damage", twoHandGroup),
            ]),

            Ess("lesser_electricity", "Lesser Essence of Electricity", "Electricity", EssenceTier.Lesser, "LocalLightningDamage", "Adds 1 to (13-19) Lightning Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalLightningDamage", "Adds (1-2) to (19-27) Lightning Damage", twoHandGroup),
            ]),
            Ess("electricity", "Essence of Electricity", "Electricity", EssenceTier.Normal, "LocalLightningDamage", "Adds (1-3) to (55-60) Lightning Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalLightningDamage", "Adds (1-4) to (80-88) Lightning Damage", twoHandGroup),
            ]),
            Ess("greater_electricity", "Greater Essence of Electricity", "Electricity", EssenceTier.Greater, "LocalLightningDamage", "Adds (1-6) to (85-107) Lightning Damage", ItemRarity.Magic, allMartialWeapons, [
                V("LocalLightningDamage", "Adds (1-8) to (128-162) Lightning Damage", twoHandGroup),
            ]),
            Ess("perfect_electricity", "Perfect Essence of Electricity", "Electricity", EssenceTier.Perfect, "EssenceExtraLightningDamage", "Gain (15-20)% of Damage as Extra Lightning Damage", ItemRarity.Rare, allMartialWeapons, [
                V("EssenceExtraLightningDamage", "Gain (25-33)% of Damage as Extra Lightning Damage", twoHandGroup),
            ]),

            Ess("lesser_insulation", "Lesser Essence of Insulation", "Insulation", EssenceTier.Lesser, "FireResistance", "+(11-15)% to Fire Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("insulation", "Essence of Insulation", "Insulation", EssenceTier.Normal, "FireResistance", "+(21-25)% to Fire Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("greater_insulation", "Greater Essence of Insulation", "Insulation", EssenceTier.Greater, "FireResistance", "+(31-35)% to Fire Resistance", ItemRarity.Magic, armourAndJewelry),
            Ess("perfect_insulation", "Perfect Essence of Insulation", "Insulation", EssenceTier.Perfect, "FireDamageTakenRecouped", "(26-30)% of Fire Damage taken Recouped as Life", ItemRarity.Rare, ["Belt"]),

            Ess("lesser_thawing", "Lesser Essence of Thawing", "Thawing", EssenceTier.Lesser, "ColdResistance", "+(11-15)% to Cold Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("thawing", "Essence of Thawing", "Thawing", EssenceTier.Normal, "ColdResistance", "+(21-25)% to Cold Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("greater_thawing", "Greater Essence of Thawing", "Thawing", EssenceTier.Greater, "ColdResistance", "+(31-35)% to Cold Resistance", ItemRarity.Magic, armourAndJewelry),
            Ess("perfect_thawing", "Perfect Essence of Thawing", "Thawing", EssenceTier.Perfect, "ColdDamageTakenRecouped", "(26-30)% of Cold Damage taken Recouped as Life", ItemRarity.Rare, ["Helmet"]),

            Ess("lesser_grounding", "Lesser Essence of Grounding", "Grounding", EssenceTier.Lesser, "LightningResistance", "+(11-15)% to Lightning Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("grounding", "Essence of Grounding", "Grounding", EssenceTier.Normal, "LightningResistance", "+(21-25)% to Lightning Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("greater_grounding", "Greater Essence of Grounding", "Grounding", EssenceTier.Greater, "LightningResistance", "+(31-35)% to Lightning Resistance", ItemRarity.Magic, armourAndJewelry),
            Ess("perfect_grounding", "Perfect Essence of Grounding", "Grounding", EssenceTier.Perfect, "LightningDamageTakenRecouped", "(26-30)% of Lightning Damage taken Recouped as Life", ItemRarity.Rare, ["Gloves"]),

            Ess("lesser_haste", "Lesser Essence of Haste", "Haste", EssenceTier.Lesser, "IncreasedAttackSpeed", "(11-13)% increased Attack Speed", ItemRarity.Normal, allMartialWeapons, [
                V("IncreasedAttackSpeed", "(8-10)% increased Attack Speed", "Bow", "Crossbow"),
            ]),
            Ess("haste", "Essence of Haste", "Haste", EssenceTier.Normal, "IncreasedAttackSpeed", "(17-19)% increased Attack Speed", ItemRarity.Normal, allMartialWeapons, [
                V("IncreasedAttackSpeed", "(11-13)% increased Attack Speed", "Bow", "Crossbow"),
            ]),
            Ess("greater_haste", "Greater Essence of Haste", "Haste", EssenceTier.Greater, "IncreasedAttackSpeed", "(23-25)% increased Attack Speed", ItemRarity.Magic, allMartialWeapons, [
                V("IncreasedAttackSpeed", "(14-16)% increased Attack Speed", "Bow", "Crossbow"),
            ]),
            Ess("perfect_haste", "Perfect Essence of Haste", "Haste", EssenceTier.Perfect, "EssenceOnslaught", "(20-25)% chance to gain Onslaught on Killing Hits with this Weapon", ItemRarity.Rare, allMartialWeapons),

            Ess("lesser_abrasion", "Lesser Essence of Abrasion", "Abrasion", EssenceTier.Lesser, "LocalPhysicalDamage", "Adds (4-6) to (7-11) Physical Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalPhysicalDamage", "Adds (5-8) to (10-15) Physical Damage", twoHandGroup),
            ]),
            Ess("abrasion", "Essence of Abrasion", "Abrasion", EssenceTier.Normal, "LocalPhysicalDamage", "Adds (10-15) to (18-26) Physical Damage", ItemRarity.Normal, allMartialWeapons, [
                V("LocalPhysicalDamage", "Adds (14-21) to (25-37) Physical Damage", twoHandGroup),
            ]),
            Ess("greater_abrasion", "Greater Essence of Abrasion", "Abrasion", EssenceTier.Greater, "LocalPhysicalDamage", "Adds (16-24) to (28-42) Physical Damage", ItemRarity.Magic, allMartialWeapons, [
                V("LocalPhysicalDamage", "Adds (23-35) to (39-59) Physical Damage", twoHandGroup),
            ]),
            Ess("perfect_abrasion", "Perfect Essence of Abrasion", "Abrasion", EssenceTier.Perfect, "EssenceExtraPhysicalDamage", "Gain (15-20)% of Damage as Extra Physical Damage", ItemRarity.Rare, allMartialWeapons, [
                V("EssenceExtraPhysicalDamage", "Gain (25-33)% of Damage as Extra Physical Damage", twoHandGroup),
            ]),

            Ess("lesser_battle", "Lesser Essence of Battle", "Battle", EssenceTier.Lesser, "AccuracyRating", "+(61-84) to Accuracy Rating", ItemRarity.Normal, allMartialWeapons),
            Ess("battle", "Essence of Battle", "Battle", EssenceTier.Normal, "AccuracyRating", "+(124-167) to Accuracy Rating", ItemRarity.Normal, allMartialWeapons),
            Ess("greater_battle", "Greater Essence of Battle", "Battle", EssenceTier.Greater, "AccuracyRating", "+(237-346) to Accuracy Rating", ItemRarity.Magic, allMartialWeapons),
            Ess("perfect_battle", "Perfect Essence of Battle", "Battle", EssenceTier.Perfect, "EssenceAttackSkillLevel", "+2 to Level of all Attack Skills", ItemRarity.Rare, allMartialWeapons, [
                V("EssenceAttackSkillLevel", "+3 to Level of all Attack Skills", twoHandGroup),
            ]),

            Ess("lesser_seeking", "Lesser Essence of Seeking", "Seeking", EssenceTier.Lesser, "LocalCriticalStrikeChance", "+(1.51-2.1)% to Critical Hit Chance", ItemRarity.Normal, allMartialWeapons.Concat(["Focus", "Wand", "Staff"]).ToArray(), [
                V("SpellCriticalStrikeChance", "(34-39)% increased Critical Hit Chance for Spells", "Focus", "Wand"),
                V("SpellCriticalStrikeChance", "(50-59)% increased Critical Hit Chance for Spells", "Staff"),
            ]),
            Ess("seeking", "Essence of Seeking", "Seeking", EssenceTier.Normal, "LocalCriticalStrikeChance", "+(2.11-2.7)% to Critical Hit Chance", ItemRarity.Normal, allMartialWeapons.Concat(["Focus", "Wand", "Staff"]).ToArray(), [
                V("SpellCriticalStrikeChance", "(40-46)% increased Critical Hit Chance for Spells", "Focus", "Wand"),
                V("SpellCriticalStrikeChance", "(60-69)% increased Critical Hit Chance for Spells", "Staff"),
            ]),
            Ess("greater_seeking", "Greater Essence of Seeking", "Seeking", EssenceTier.Greater, "LocalCriticalStrikeChance", "+(3.1-3.8)% to Critical Hit Chance", ItemRarity.Magic, allMartialWeapons.Concat(["Focus", "Wand", "Staff"]).ToArray(), [
                V("SpellCriticalStrikeChance", "(47-53)% increased Critical Hit Chance for Spells", "Focus", "Wand"),
                V("SpellCriticalStrikeChance", "(70-79)% increased Critical Hit Chance for Spells", "Staff"),
            ]),
            Ess("perfect_seeking", "Perfect Essence of Seeking", "Seeking", EssenceTier.Perfect, "ReducedCritDamageBonus", "Hits against you have (40-50)% reduced Critical Damage Bonus", ItemRarity.Rare, ["Body Armour"]),

            Ess("lesser_sorcery", "Lesser Essence of Sorcery", "Sorcery", EssenceTier.Lesser, "SpellDamage", "(35-44)% increased Spell Damage", ItemRarity.Normal, ["Focus", "Wand", "Staff"], [
                V("SpellDamage", "(69-88)% increased Spell Damage", "Staff"),
            ]),
            Ess("sorcery", "Essence of Sorcery", "Sorcery", EssenceTier.Normal, "SpellDamage", "(55-64)% increased Spell Damage", ItemRarity.Normal, ["Focus", "Wand", "Staff"], [
                V("SpellDamage", "(109-128)% increased Spell Damage", "Staff"),
            ]),
            Ess("greater_sorcery", "Greater Essence of Sorcery", "Sorcery", EssenceTier.Greater, "SpellDamage", "(75-89)% increased Spell Damage", ItemRarity.Magic, ["Focus", "Wand", "Staff"], [
                V("SpellDamage", "(149-188)% increased Spell Damage", "Staff"),
            ]),
            Ess("perfect_sorcery", "Perfect Essence of Sorcery", "Sorcery", EssenceTier.Perfect, "SpellSkillLevel", "+3 to Level of all Spell Skills", ItemRarity.Rare, ["Wand", "Staff"], [
                V("SpellSkillLevel", "+5 to Level of all Spell Skills", "Staff"),
            ]),

            Ess("lesser_alacrity", "Lesser Essence of Alacrity", "Alacrity", EssenceTier.Lesser, "IncreasedCastSpeed", "(13-16)% increased Cast Speed", ItemRarity.Normal, ["Focus", "Wand", "Staff"], [
                V("IncreasedCastSpeed", "(20-25)% increased Cast Speed", "Staff"),
            ]),
            Ess("alacrity", "Essence of Alacrity", "Alacrity", EssenceTier.Normal, "IncreasedCastSpeed", "(17-20)% increased Cast Speed", ItemRarity.Normal, ["Focus", "Wand", "Staff"], [
                V("IncreasedCastSpeed", "(26-31)% increased Cast Speed", "Staff"),
            ]),
            Ess("greater_alacrity", "Greater Essence of Alacrity", "Alacrity", EssenceTier.Greater, "IncreasedCastSpeed", "(25-28)% increased Cast Speed", ItemRarity.Magic, ["Focus", "Wand", "Staff"], [
                V("IncreasedCastSpeed", "(38-43)% increased Cast Speed", "Staff"),
            ]),
            Ess("perfect_alacrity", "Perfect Essence of Alacrity", "Alacrity", EssenceTier.Perfect, "ManaCostEfficiency", "(18-20)% increased Mana Cost Efficiency", ItemRarity.Rare, ["Focus", "Wand", "Staff"], [
                V("ManaCostEfficiency", "(28-32)% increased Mana Cost Efficiency", "Staff"),
            ]),

            Ess("lesser_command", "Lesser Essence of Command", "Command", EssenceTier.Lesser, "MinionDamage", "Allies in your Presence deal (35-44)% increased Damage", ItemRarity.Normal, ["Sceptre"]),
            Ess("command", "Essence of Command", "Command", EssenceTier.Normal, "MinionDamage", "Allies in your Presence deal (55-64)% increased Damage", ItemRarity.Normal, ["Sceptre"]),
            Ess("greater_command", "Greater Essence of Command", "Command", EssenceTier.Greater, "MinionDamage", "Allies in your Presence deal (75-89)% increased Damage", ItemRarity.Magic, ["Sceptre"]),
            Ess("perfect_command", "Perfect Essence of Command", "Command", EssenceTier.Perfect, "AuraMagnitude", "Aura Skills have (15-20)% increased Magnitudes", ItemRarity.Rare, ["Sceptre"]),

            Ess("lesser_ruin", "Lesser Essence of Ruin", "Ruin", EssenceTier.Lesser, "ChaosResistance", "+(4-7)% to Chaos Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("ruin", "Essence of Ruin", "Ruin", EssenceTier.Normal, "ChaosResistance", "+(8-11)% to Chaos Resistance", ItemRarity.Normal, armourAndJewelry),
            Ess("greater_ruin", "Greater Essence of Ruin", "Ruin", EssenceTier.Greater, "ChaosResistance", "+(16-19)% to Chaos Resistance", ItemRarity.Magic, armourAndJewelry),
            Ess("perfect_ruin", "Perfect Essence of Ruin", "Ruin", EssenceTier.Perfect, "PhysTakenAsChaos", "(10-15)% of Physical Damage from Hits taken as Chaos Damage", ItemRarity.Rare, ["Body Armour"]),

            Ess("lesser_infinite", "Lesser Essence of the Infinite", "Infinite", EssenceTier.Lesser, "AllAttributes", "+(9-12) to all Attributes", ItemRarity.Normal, allEquipment),
            Ess("infinite", "Essence of the Infinite", "Infinite", EssenceTier.Normal, "AllAttributes", "+(17-20) to all Attributes", ItemRarity.Normal, allEquipment),
            Ess("greater_infinite", "Greater Essence of the Infinite", "Infinite", EssenceTier.Greater, "AllAttributes", "+(25-27) to all Attributes", ItemRarity.Magic, allEquipment),
            Ess("perfect_infinite", "Perfect Essence of the Infinite", "Infinite", EssenceTier.Perfect, "IncreasedAttribute", "(7-10)% increased Strength/Dexterity/Intelligence", ItemRarity.Rare, ["Amulet"]),

            Ess("lesser_opulence", "Lesser Essence of Opulence", "Opulence", EssenceTier.Lesser, "IncreasedItemRarity", "(11-14)% increased Rarity of Items found", ItemRarity.Normal, opulenceTargets),
            Ess("opulence", "Essence of Opulence", "Opulence", EssenceTier.Normal, "IncreasedItemRarity", "(15-18)% increased Rarity of Items found", ItemRarity.Normal, opulenceTargets),
            Ess("greater_opulence", "Greater Essence of Opulence", "Opulence", EssenceTier.Greater, "IncreasedItemRarity", "(19-21)% increased Rarity of Items found", ItemRarity.Magic, opulenceTargets),
            Ess("perfect_opulence", "Perfect Essence of Opulence", "Opulence", EssenceTier.Perfect, "IncreasedGoldQuantity", "(10-15)% increased Quantity of Gold Dropped by Slain Enemies", ItemRarity.Rare, ["Gloves"]),

            Ess("hysteria", "Essence of Hysteria", "Hysteria", EssenceTier.Corrupted, "EssenceHysteria", "Unique Hysteria modifier", ItemRarity.Rare,
                ["Helmet", "Body Armour", "Gloves", "Boots", "Ring", "Amulet", "Belt", "Shield", "Quiver", "Focus"], [
                V("EssenceHysteriaMinion", "+1 to Level of all Minion Skills", "Helmet"),
                V("EssenceHysteriaThorns", "(64-97) to (97-145) Physical Thorns damage", "Body Armour"),
                V("EssenceHysteriaCritDmg", "(25-29)% increased Critical Damage Bonus", "Gloves"),
                V("EssenceHysteriaMoveSpeed", "30% increased Movement Speed", "Boots"),
                V("EssenceHysteriaManaRegen", "(50-59)% increased Mana Regeneration Rate", "Ring"),
                V("EssenceHysteriaRecoup", "(19-21)% of Damage taken Recouped as Life", "Amulet"),
                V("EssenceHysteriaStun", "+(254-304) to Stun Threshold", "Belt"),
                V("EssenceHysteriaBlock", "(20-24)% increased Block Chance", "Shield"),
                V("EssenceHysteriaBowDmg", "(43-50)% increased Damage with Bow Skills", "Quiver"),
                V("EssenceHysteriaESRecharge", "(41-45)% increased Energy Shield Recharge Rate", "Focus"),
            ]),
            Ess("delirium", "Essence of Delirium", "Delirium", EssenceTier.Corrupted, "EssenceDelirium", "Allocates a random Notable Passive Skill", ItemRarity.Rare, ["Body Armour"]),
            Ess("horror", "Essence of Horror", "Horror", EssenceTier.Corrupted, "EssenceHorror", "60% increased effect of Socketed Items", ItemRarity.Rare, ["Gloves", "Boots"]),
            Ess("insanity", "Essence of Insanity", "Insanity", EssenceTier.Corrupted, "EssenceInsanity", "On Corruption, Item gains two Enchantments", ItemRarity.Rare, ["Belt"]),

            Ess("abyss", "Essence of the Abyss", "Abyss", EssenceTier.Corrupted, "EssenceAbyssalLord", "Bears the Mark of the Abyssal Lord", ItemRarity.Rare, allEquipment),
        ];
    }

    private static EssenceDefinition Ess(string id, string name, string baseName, EssenceTier tier,
        string modGroup, string modText, ItemRarity targetRarity, string[] itemClasses,
        IReadOnlyList<EssenceModVariant>? variants = null) => new()
    {
        Id = id,
        Name = name,
        BaseName = baseName,
        Tier = tier,
        GuaranteedModGroup = modGroup,
        GuaranteedModText = modText,
        TargetRarity = targetRarity,
        ApplicableItemClasses = itemClasses,
        Variants = variants ?? [],
    };

    private static EssenceModVariant V(string modGroup, string modText, params string[] itemClasses) => new()
    {
        GuaranteedModGroup = modGroup,
        GuaranteedModText = modText,
        ItemClasses = itemClasses,
    };

    private void BuildAnointments()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream("Sift.API.CraftingData.anointments_0_5.json");
        if (stream is null)
        {
            _anointments = [];
            return;
        }

        var snapshot = JsonSerializer.Deserialize<AnointmentCatalogSnapshot>(stream, AnointmentJsonOptions);
        _anointments = snapshot?.Items ?? [];
    }

    private void BuildLichMods()
    {
        var P = ModSlotType.Prefix;
        var S = ModSlotType.Suffix;

        _lichMods =
        [
            L("lich_ama_p01", P, "Amanamu", "(41-59)% increased Damage against Enemies with Fully Broken Armour",
                ["One Hand Mace"], new StatRange("dmg_broken_armour", 41, 59)),
            L("lich_ama_p02", P, "Amanamu", "(86-99)% increased Damage against Enemies with Fully Broken Armour",
                ["Two Hand Mace"], new StatRange("dmg_broken_armour", 86, 99)),
            L("lich_ama_p03", P, "Amanamu", "(35-50)% increased Armour from Equipped Body Armour",
                ["Amulet"], new StatRange("armour_from_body", 35, 50)),
            L("lich_ama_p04", P, "Amanamu", "(15-25)% increased Global Defences",
                ["Amulet"], new StatRange("global_defences", 15, 25)),
            L("lich_ama_p05", P, "Amanamu", "(10-18)% chance for Charms you use to not consume Charges",
                ["Belt"], new StatRange("charm_no_consume", 10, 18)),
            L("lich_ama_p06", P, "Amanamu", "Charms gain (0.1-0.2) charges per Second",
                ["Belt"], new StatRange("charm_charge_rate", 1, 2)),
            L("lich_ama_p07", P, "Amanamu", "(2-4) Fire Thorns damage per 100 maximum Life",
                ["Belt"], new StatRange("fire_thorns", 2, 4)),
            L("lich_ama_p08", P, "Amanamu", "(12-23)% increased Area of Effect for Attacks",
                ["Bow", "Spear"], new StatRange("attack_aoe", 12, 23)),
            L("lich_ama_p09", P, "Amanamu", "Companions deal (40-59)% increased Damage; increased Damage while Companion in Presence",
                ["Bow", "Spear", "Talisman"], new StatRange("companion_dmg", 40, 59)),
            L("lich_ama_p10", P, "Amanamu", "Grenade Skills have +1 Cooldown Use",
                ["Crossbow"], new StatRange("grenade_cooldown", 1, 1)),
            L("lich_ama_p11", P, "Amanamu", "(101-121)% increased Grenade Damage; (20-30)% increased Grenade Duration",
                ["Crossbow"], new StatRange("grenade_dmg", 101, 121), new StatRange("grenade_duration", 20, 30)),
            L("lich_ama_p12", P, "Amanamu", "(8-16)% increased Curse Magnitudes",
                ["Focus"], new StatRange("curse_magnitude", 8, 16)),
            L("lich_ama_p13", P, "Amanamu", "Offering Skills have (12-20)% increased Buff effect",
                ["Focus"], new StatRange("offering_buff", 12, 20)),
            L("lich_ama_p14", P, "Amanamu", "Attacks with this Weapon Penetrate (15-25)% Fire Resistance",
                ["weapon"], new StatRange("fire_pen", 15, 25)),
            L("lich_ama_p15", P, "Amanamu", "(86-99)% increased Fire Damage; (14-23)% increased Ignite Magnitude",
                ["Warstaff"], new StatRange("fire_dmg", 86, 99), new StatRange("ignite_mag", 14, 23)),
            L("lich_ama_p16", P, "Amanamu", "Projectiles deal (20-30)% increased Damage with Hits against Enemies within 2m",
                ["Quiver"], new StatRange("proj_close_dmg", 20, 30)),
            L("lich_ama_p17", P, "Amanamu", "(20-30)% increased Magnitude of Ignite if consumed Endurance Charge Recently",
                ["Ring"], new StatRange("ignite_endurance", 20, 30)),
            L("lich_ama_p18", P, "Amanamu", "Minions deal (15-25)% increased Damage if you've Hit Recently",
                ["Ring", "Amulet"], new StatRange("minion_dmg_hit", 15, 25)),
            L("lich_ama_p19", P, "Amanamu", "Remnants have (8-15)% increased effect",
                ["Ring", "Amulet"], new StatRange("remnant_effect", 8, 15)),
            L("lich_ama_p20", P, "Amanamu", "+(35-50) to Spirit",
                ["Staff"], new StatRange("spirit", 35, 50)),
            L("lich_ama_p21", P, "Amanamu", "(148-178)% increased Spell Damage with Spells that cost Life",
                ["Staff"], new StatRange("spell_dmg_life_cost", 148, 178)),
            L("lich_ama_p22", P, "Amanamu", "Minions deal (60-79)% increased Damage if you've Hit Recently",
                ["Talisman"], new StatRange("minion_dmg_hit_tal", 60, 79)),
            L("lich_ama_p23", P, "Amanamu", "Minions deal (55-64)% increased Damage; increased Spell Damage",
                ["Wand"], new StatRange("minion_spell_dmg", 55, 64)),
            L("lich_ama_p24", P, "Amanamu", "(74-89)% increased Elemental Damage",
                ["Wand"], new StatRange("ele_dmg", 74, 89)),
            L("lich_ama_p25", P, "Amanamu", "(74-89)% increased Spell Damage with Spells that cost Life",
                ["Wand"], new StatRange("spell_dmg_life_cost_wand", 74, 89)),

            L("lich_ama_s01", S, "Amanamu", "Skills which create Fissures have (15-25)% chance to create additional Fissure",
                ["One Hand Mace"], new StatRange("fissure_chance", 15, 25)),
            L("lich_ama_s02", S, "Amanamu", "Break Armour equal to (2-4)% of Physical Damage dealt",
                ["One Hand Mace"], new StatRange("break_armour_phys", 2, 4)),
            L("lich_ama_s03", S, "Amanamu", "(10-16)% chance for Mace Slam Skills to cause additional Aftershock",
                ["One Hand Mace"], new StatRange("aftershock_chance", 10, 16)),
            L("lich_ama_s04", S, "Amanamu", "Skills which create Fissures have (25-31)% chance to create additional Fissure",
                ["Two Hand Mace", "Talisman"], new StatRange("fissure_chance_2h", 25, 31)),
            L("lich_ama_s05", S, "Amanamu", "Break Armour equal to (4-7)% of Physical Damage dealt",
                ["Two Hand Mace"], new StatRange("break_armour_phys_2h", 4, 7)),
            L("lich_ama_s06", S, "Amanamu", "(16-23)% chance for Mace Slam Skills to cause additional Aftershock",
                ["Two Hand Mace"], new StatRange("aftershock_chance_2h", 16, 23)),
            L("lich_ama_s07", S, "Amanamu", "Aura Skills have (8-16)% increased Magnitudes",
                ["Amulet"], new StatRange("aura_magnitude", 8, 16)),
            L("lich_ama_s08", S, "Amanamu", "Equipment and Skill Gems have (10-15)% reduced Attribute Requirements",
                ["Amulet"], new StatRange("reduced_attr_req", 10, 15)),
            L("lich_ama_s09", S, "Amanamu", "+(13-17)% to Fire and Chaos Resistances",
                ["armour", "Belt", "Ring", "Amulet"], new StatRange("fire_chaos_res", 13, 17)),
            L("lich_ama_s10", S, "Amanamu", "+(9-15) to Strength and Intelligence",
                ["armour", "Belt", "Ring", "Amulet"], new StatRange("str_int", 9, 15)),
            L("lich_ama_s11", S, "Amanamu", "+(2-4)% to Thorns Critical Hit Chance",
                ["Belt"], new StatRange("thorns_crit", 2, 4)),
            L("lich_ama_s12", S, "Amanamu", "(6-12)% increased Spirit Reservation Efficiency of Skills",
                ["Body Armour"], new StatRange("spirit_res_eff", 6, 12)),
            L("lich_ama_s13", S, "Amanamu", "(10-20)% of Damage taken Recouped as Life",
                ["Helmet", "Shield"], new StatRange("life_recoup", 10, 20)),
            L("lich_ama_s14", S, "Amanamu", "(25-35)% reduced effect of Curses on you",
                ["Body Armour", "Shield"], new StatRange("curse_effect_red", 25, 35)),
            L("lich_ama_s15", S, "Amanamu", "+(0.1-0.2) metres to Dodge Roll distance",
                ["Boots"], new StatRange("dodge_dist", 1, 2)),
            L("lich_ama_s16", S, "Amanamu", "(12-20)% reduced Slowing Potency of Debuffs on You",
                ["Boots"], new StatRange("slow_potency_red", 12, 20)),
            L("lich_ama_s17", S, "Amanamu", "(20-30)% reduced Ignite Duration on you",
                ["Boots", "Belt"], new StatRange("ignite_dur_red", 20, 30)),
            L("lich_ama_s18", S, "Amanamu", "(40-60)% chance to Pierce an Enemy",
                ["Bow", "Spear"], new StatRange("pierce_chance", 40, 60)),
            L("lich_ama_s19", S, "Amanamu", "(12-18)% increased Attack Speed; Companions have increased Attack Speed",
                ["Bow", "Spear", "Talisman"], new StatRange("atk_spd_companion", 12, 18)),
            L("lich_ama_s20", S, "Amanamu", "Grenades have (15-25)% chance to activate a second time",
                ["Crossbow"], new StatRange("grenade_double", 15, 25)),
            L("lich_ama_s21", S, "Amanamu", "(10-20)% faster Curse Activation",
                ["Focus"], new StatRange("curse_activation", 10, 20)),
            L("lich_ama_s22", S, "Amanamu", "+(1-2) to Level of all Minion Skills",
                ["Focus"], "IncreaseSocketedGemLevel", new StatRange("minion_skill_level", 1, 2)),
            L("lich_ama_s23", S, "Amanamu", "(5-10)% increased Spirit Reservation Efficiency of Skills",
                ["weapon"], new StatRange("spirit_res_eff_wpn", 5, 10)),
            L("lich_ama_s24", S, "Amanamu", "(12-20)% increased Area of Effect of Curses",
                ["Gloves"], new StatRange("curse_aoe", 12, 20)),
            L("lich_ama_s25", S, "Amanamu", "(10-20)% chance to Daze on Hit",
                ["Gloves"], new StatRange("daze_chance", 10, 20)),
            L("lich_ama_s26", S, "Amanamu", "(10-20)% increased Immobilisation buildup",
                ["Gloves"], new StatRange("immob_buildup", 10, 20)),
            L("lich_ama_s27", S, "Amanamu", "(8-15)% of Leech is Instant",
                ["Gloves"], new StatRange("instant_leech", 8, 15)),
            L("lich_ama_s28", S, "Amanamu", "(10-20)% increased Glory generation",
                ["Helmet"], new StatRange("glory_gen", 10, 20)),
            L("lich_ama_s29", S, "Amanamu", "(25-35)% increased Presence Area of Effect",
                ["Helmet"], new StatRange("presence_aoe", 25, 35)),
            L("lich_ama_s30", S, "Amanamu", "(4-8)% increased Spirit Reservation Efficiency of Skills",
                ["Helmet"], new StatRange("spirit_res_eff_helm", 4, 8)),
            L("lich_ama_s31", S, "Amanamu", "(25-40)% chance to build additional Combo on Hit",
                ["Warstaff"], new StatRange("combo_chance", 25, 40)),
            L("lich_ama_s32", S, "Amanamu", "Projectiles have (18-26)% increased Critical Damage Bonus against Enemies within 2m",
                ["Quiver"], new StatRange("proj_crit_close", 18, 26)),
            L("lich_ama_s33", S, "Amanamu", "(12-20)% increased amount of Life Leeched",
                ["Ring"], new StatRange("life_leech_amount", 12, 20)),
            L("lich_ama_s34", S, "Amanamu", "Remnants can be collected from (20-30)% further away",
                ["Ring", "Amulet"], new StatRange("remnant_range", 20, 30)),
            L("lich_ama_s35", S, "Amanamu", "(8-12)% increased Skill Effect Duration",
                ["Ring", "Amulet"], new StatRange("skill_duration", 8, 12)),
            L("lich_ama_s36", S, "Amanamu", "+1% to all maximum Resistances",
                ["Shield"], new StatRange("max_res", 1, 1)),
            L("lich_ama_s37", S, "Amanamu", "Your Heavy Stun buildup empties (30-40)% faster",
                ["Shield"], new StatRange("stun_empty", 30, 40)),
            L("lich_ama_s38", S, "Amanamu", "Hits with Shield Skills which Heavy Stun break fully Break Armour",
                ["Shield"]),
            L("lich_ama_s39", S, "Amanamu", "(25-35)% increased Archon Buff duration",
                ["Staff"], new StatRange("archon_duration", 25, 35)),
            L("lich_ama_s40", S, "Amanamu", "+(12-16)% to Block chance",
                ["Staff"], new StatRange("block_chance", 12, 16)),
            L("lich_ama_s41", S, "Amanamu", "(25-35)% of Spell Mana Cost Converted to Life Cost",
                ["Staff"], new StatRange("spell_mana_to_life", 25, 35)),
            L("lich_ama_s42", S, "Amanamu", "Enemies Hindered by you take (4-7)% increased Elemental Damage",
                ["Wand"], new StatRange("hinder_ele_dmg", 4, 7)),
            L("lich_ama_s43", S, "Amanamu", "Spell Skills have (8-16)% increased Area of Effect",
                ["Wand"], new StatRange("spell_aoe", 8, 16)),
            L("lich_ama_s44", S, "Amanamu", "(15-25)% of Spell Mana Cost Converted to Life Cost; (5-10)% increased Cost Efficiency",
                ["Wand"], new StatRange("spell_mana_to_life_wand", 15, 25), new StatRange("cost_eff", 5, 10)),

            L("lich_kur_p01", P, "Kurgal", "Empowered Attacks deal (41-59)% increased Damage",
                ["One Hand Mace"], new StatRange("empowered_atk_dmg", 41, 59)),
            L("lich_kur_p02", P, "Kurgal", "Empowered Attacks deal (86-99)% increased Damage",
                ["Two Hand Mace", "Talisman"], new StatRange("empowered_atk_dmg", 86, 99)),
            L("lich_kur_p03", P, "Kurgal", "(110-154)% increased Physical Damage; 15% reduced Attack Speed",
                ["mace"], new StatRange("phys_dmg", 110, 154), new StatRange("atk_spd_red", -15, -15)),
            L("lich_kur_p04", P, "Kurgal", "Invocated Spells have (10-20)% chance to consume half as much Energy",
                ["Amulet"], new StatRange("invoc_energy_save", 10, 20)),
            L("lich_kur_p05", P, "Kurgal", "(35-50)% increased Energy Shield from Equipped Body Armour",
                ["Amulet"], new StatRange("es_from_body", 35, 50)),
            L("lich_kur_p06", P, "Kurgal", "(10-15)% chance for Flasks you use to not consume Charges",
                ["Belt"], new StatRange("flask_no_consume", 10, 15)),
            L("lich_kur_p07", P, "Kurgal", "Gain (6-12)% of Maximum Mana as Armour",
                ["Belt"], new StatRange("mana_as_armour", 6, 12)),
            L("lich_kur_p08", P, "Kurgal", "Mana Flasks gain (0.1-0.2) charges per Second",
                ["Belt"], new StatRange("mana_flask_charge", 1, 2)),
            L("lich_kur_p09", P, "Kurgal", "(30-40)% increased bonuses gained from Equipped Quiver",
                ["Bow"], new StatRange("quiver_bonus", 30, 40)),
            L("lich_kur_p10", P, "Kurgal", "Projectiles have (25-35)% chance to Chain additional time from terrain",
                ["Bow", "Spear"], new StatRange("chain_terrain", 25, 35)),
            L("lich_kur_p11", P, "Kurgal", "Projectiles deal (85-109)% increased Damage with Hits against Enemies within 2m",
                ["Crossbow"], new StatRange("proj_close_dmg", 85, 109)),
            L("lich_kur_p12", P, "Kurgal", "Invocated Spells deal (61-79)% increased Damage",
                ["Focus"], new StatRange("invoc_spell_dmg", 61, 79)),
            L("lich_kur_p13", P, "Kurgal", "Spell Skills have (10-20)% increased Area of Effect",
                ["Focus"], new StatRange("spell_aoe", 10, 20)),
            L("lich_kur_p14", P, "Kurgal", "Attacks with this Weapon Penetrate (15-25)% Cold Resistance",
                ["weapon"], new StatRange("cold_pen", 15, 25)),
            L("lich_kur_p15", P, "Kurgal", "(86-99)% increased Cold Damage; (14-23)% increased Freeze Buildup",
                ["Warstaff"], new StatRange("cold_dmg", 86, 99), new StatRange("freeze_buildup", 14, 23)),
            L("lich_kur_p16", P, "Kurgal", "Projectiles deal (20-30)% increased Damage with Hits against Enemies further than 6m",
                ["Quiver"], new StatRange("proj_far_dmg", 20, 30)),
            L("lich_kur_p17", P, "Kurgal", "(15-25)% increased Spell Damage while on Full Energy Shield",
                ["Ring", "Amulet"], new StatRange("spell_dmg_full_es", 15, 25)),
            L("lich_kur_p18", P, "Kurgal", "(20-30)% increased Freeze Buildup if consumed Power Charge Recently",
                ["Ring"], new StatRange("freeze_power", 20, 30)),
            L("lich_kur_p19", P, "Kurgal", "(60-79)% increased Melee Damage if dealt Projectile Attack Hit in past eight seconds",
                ["Spear"], new StatRange("melee_proj_dmg", 60, 79)),
            L("lich_kur_p20", P, "Kurgal", "+(1-2) to maximum number of Elemental Infusions",
                ["Staff"], new StatRange("max_infusions", 1, 2)),
            L("lich_kur_p21", P, "Kurgal", "(4-5)% increased Spell Damage per 100 maximum Mana",
                ["Staff"], new StatRange("spell_dmg_per_mana", 4, 5)),
            L("lich_kur_p22", P, "Kurgal", "Warcries Empower (1-2) additional Attacks",
                ["Talisman"], new StatRange("warcry_empower", 1, 2)),
            L("lich_kur_p23", P, "Kurgal", "Invocated Spells deal (75-89)% increased Damage",
                ["Wand"], new StatRange("invoc_spell_dmg_wand", 75, 89)),

            L("lich_kur_s01", S, "Kurgal", "(17-25)% increased Warcry Cooldown Recovery Rate",
                ["One Hand Mace"], new StatRange("warcry_cdr", 17, 25)),
            L("lich_kur_s02", S, "Kurgal", "(25-31)% increased Warcry Cooldown Recovery Rate",
                ["Two Hand Mace", "Talisman"], new StatRange("warcry_cdr", 25, 31)),
            L("lich_kur_s03", S, "Kurgal", "(8-15)% increased Cost Efficiency of Attacks",
                ["mace"], new StatRange("atk_cost_eff", 8, 15)),
            L("lich_kur_s04", S, "Kurgal", "Minions have (12-20)% increased Cooldown Recovery Rate",
                ["Amulet"], new StatRange("minion_cdr", 12, 20)),
            L("lich_kur_s05", S, "Kurgal", "(8-16)% of Damage is taken from Mana before Life",
                ["Amulet"], new StatRange("mom_amulet", 8, 16)),
            L("lich_kur_s06", S, "Kurgal", "+(3-5)% to Quality of all Skills",
                ["Amulet"], new StatRange("skill_quality", 3, 5)),
            L("lich_kur_s07", S, "Kurgal", "+(13-17)% to Cold and Chaos Resistances",
                ["armour", "Belt", "Ring", "Amulet"], new StatRange("cold_chaos_res", 13, 17)),
            L("lich_kur_s08", S, "Kurgal", "+(9-15) to Dexterity and Intelligence",
                ["armour", "Belt", "Ring", "Amulet"], new StatRange("dex_int", 9, 15)),
            L("lich_kur_s09", S, "Kurgal", "(30-40)% increased Mana Regeneration Rate",
                ["Belt"], new StatRange("mana_regen", 30, 40)),
            L("lich_kur_s10", S, "Kurgal", "(10-20)% of Damage is taken from Mana before Life",
                ["Body Armour"], new StatRange("mom_body", 10, 20)),
            L("lich_kur_s11", S, "Kurgal", "(23-31)% of Armour also applies to Chaos Damage",
                ["Helmet", "Shield"], new StatRange("armour_to_chaos", 23, 31)),
            L("lich_kur_s12", S, "Kurgal", "(10-20)% of Elemental Damage taken Recouped as Energy Shield",
                ["Helmet", "Shield"], new StatRange("ele_recoup_es", 10, 20)),
            L("lich_kur_s13", S, "Kurgal", "(10-20)% of Damage taken Recouped as Mana",
                ["Body Armour", "Shield"], new StatRange("mana_recoup", 10, 20)),
            L("lich_kur_s14", S, "Kurgal", "(20-30)% reduced Duration of Bleeding on You",
                ["Boots", "Belt"], new StatRange("bleed_dur_red", 20, 30)),
            L("lich_kur_s15", S, "Kurgal", "(8-12)% increased Mana Cost Efficiency if have Dodge Rolled Recently",
                ["Boots"], new StatRange("mana_eff_dodge", 8, 12)),
            L("lich_kur_s16", S, "Kurgal", "(40-50)% increased Mana Regeneration Rate while stationary",
                ["Boots"], new StatRange("mana_regen_stat", 40, 50)),
            L("lich_kur_s17", S, "Kurgal", "(25-34)% increased Immobilisation buildup",
                ["Bow", "Spear"], new StatRange("immob_buildup", 25, 34)),
            L("lich_kur_s18", S, "Kurgal", "Projectiles have (25-34)% increased Critical Hit Chance against Enemies further than 6m",
                ["Bow", "Spear"], new StatRange("proj_crit_far", 25, 34)),
            L("lich_kur_s19", S, "Kurgal", "(15-20)% chance when you Reload a Crossbow to be immediate",
                ["Crossbow"], new StatRange("instant_reload", 15, 20)),
            L("lich_kur_s20", S, "Kurgal", "(17-25)% increased Reload Speed",
                ["Crossbow"], new StatRange("reload_speed", 17, 25)),
            L("lich_kur_s21", S, "Kurgal", "(15-25)% chance when collecting Elemental Infusion to gain additional Infusion of same type",
                ["Focus"], new StatRange("double_infusion", 15, 25)),
            L("lich_kur_s22", S, "Kurgal", "(6-10)% increased Mana Cost Efficiency",
                ["Helmet", "Gloves", "Focus", "Quiver"], new StatRange("mana_cost_eff", 6, 10)),
            L("lich_kur_s23", S, "Kurgal", "(8-15)% increased Cost Efficiency of Attacks",
                ["weapon"], new StatRange("atk_cost_eff_wpn", 8, 15)),
            L("lich_kur_s24", S, "Kurgal", "(10-15)% chance to Gain Arcane Surge when deal Critical Hit",
                ["Gloves"], new StatRange("arcane_surge_crit", 10, 15)),
            L("lich_kur_s25", S, "Kurgal", "(8-15)% increased Cast Speed when on Full Life",
                ["Gloves"], new StatRange("cast_spd_full_life", 8, 15)),
            L("lich_kur_s26", S, "Kurgal", "(20-30)% increased effect of Arcane Surge on you",
                ["Helmet"], new StatRange("arcane_surge_eff", 20, 30)),
            L("lich_kur_s27", S, "Kurgal", "Recover (4-6)% of Maximum Mana when expend at least 10 Combo",
                ["Warstaff"], new StatRange("mana_recover_combo", 4, 6)),
            L("lich_kur_s28", S, "Kurgal", "Projectiles have (18-26)% increased Critical Hit Chance against Enemies further than 6m",
                ["Quiver"], new StatRange("proj_crit_far_quiv", 18, 26)),
            L("lich_kur_s29", S, "Kurgal", "(8-12)% increased Cooldown Recovery Rate",
                ["Ring", "Amulet"], new StatRange("cdr", 8, 12)),
            L("lich_kur_s30", S, "Kurgal", "(10-15)% increased Exposure Effect",
                ["Ring", "Amulet"], new StatRange("exposure_eff", 10, 15)),
            L("lich_kur_s31", S, "Kurgal", "Recover (2-3)% of maximum Mana on Kill",
                ["Ring", "Amulet"], new StatRange("mana_on_kill", 2, 3)),
            L("lich_kur_s32", S, "Kurgal", "(12-20)% increased amount of Mana Leeched",
                ["Ring"], new StatRange("mana_leech", 12, 20)),
            L("lich_kur_s33", S, "Kurgal", "(40-50)% increased Energy Shield Recharge Rate if Blocked Recently",
                ["Shield"], new StatRange("es_recharge_block", 40, 50)),
            L("lich_kur_s34", S, "Kurgal", "Gain (6-12) Mana when you Block",
                ["Shield"], new StatRange("mana_on_block", 6, 12)),
            L("lich_kur_s35", S, "Kurgal", "Archon recovery period expires (25-35)% faster",
                ["Staff"], new StatRange("archon_recovery", 25, 35)),
            L("lich_kur_s36", S, "Kurgal", "(26-36)% increased Cast Speed while on Full Mana",
                ["Staff", "Wand"], new StatRange("cast_spd_full_mana", 26, 36)),
            L("lich_kur_s37", S, "Kurgal", "(39-51)% increased Critical Hit Chance against Marked Enemies",
                ["Talisman"], new StatRange("crit_marked", 39, 51)),
            L("lich_kur_s38", S, "Kurgal", "(3-5)% increased Cast Speed for each different Non-Instant Spell Cast Recently",
                ["Wand"], new StatRange("cast_spd_per_spell", 3, 5)),
            L("lich_kur_s39", S, "Kurgal", "Enemies Hindered by you take (4-7)% increased Chaos Damage",
                ["Wand"], new StatRange("hinder_chaos_dmg", 4, 7)),

            L("lich_ula_p01", P, "Ulaman", "(41-59)% increased Damage while you have a Totem",
                ["One Hand Mace"], new StatRange("dmg_with_totem", 41, 59)),
            L("lich_ula_p02", P, "Ulaman", "(86-99)% increased Damage while you have a Totem",
                ["Two Hand Mace", "Talisman"], new StatRange("dmg_with_totem", 86, 99)),
            L("lich_ula_p03", P, "Ulaman", "Melee Attack Skills have +1 to maximum number of Summoned Totems",
                ["mace", "Talisman"]),
            L("lich_ula_p04", P, "Ulaman", "(20-30)% chance for Skills to retain 40% of Glory on use",
                ["Amulet"], new StatRange("glory_retain", 20, 30)),
            L("lich_ula_p05", P, "Ulaman", "(35-50)% increased Evasion Rating from Equipped Body Armour",
                ["Amulet"], new StatRange("evasion_from_body", 35, 50)),
            L("lich_ula_p06", P, "Ulaman", "(10-20)% increased Deflection Rating",
                ["Amulet"], new StatRange("deflection", 10, 20)),
            L("lich_ula_p07", P, "Ulaman", "(10-18)% chance for Flasks you use to not consume Charges",
                ["Belt"], new StatRange("flask_no_consume_ula", 10, 18)),
            L("lich_ula_p08", P, "Ulaman", "Life Flasks gain (0.1-0.2) charges per Second",
                ["Belt"], new StatRange("life_flask_charge", 1, 2)),
            L("lich_ula_p09", P, "Ulaman", "(20-30)% increased Life Regeneration rate during Effect of any Life Flask",
                ["Belt"], new StatRange("life_regen_flask", 20, 30)),
            L("lich_ula_p10", P, "Ulaman", "Projectiles deal (60-79)% increased Damage with Hits against Enemies further than 6m",
                ["Bow", "Spear"], new StatRange("proj_far_dmg", 60, 79)),
            L("lich_ula_p11", P, "Ulaman", "+1 to maximum number of Summoned Ballista Totems",
                ["Crossbow"]),
            L("lich_ula_p12", P, "Ulaman", "Spell Skills have +1 to maximum number of Summoned Totems",
                ["Focus"]),
            L("lich_ula_p13", P, "Ulaman", "(61-79)% increased Spell Damage while wielding a Melee Weapon",
                ["Focus"], new StatRange("spell_dmg_melee", 61, 79)),
            L("lich_ula_p14", P, "Ulaman", "Attacks with this Weapon Penetrate (15-25)% Lightning Resistance",
                ["weapon"], new StatRange("light_pen", 15, 25)),
            L("lich_ula_p15", P, "Ulaman", "(86-99)% increased Lightning Damage; (14-23)% increased Magnitude of Shock inflict",
                ["Warstaff"], new StatRange("light_dmg", 86, 99), new StatRange("shock_mag", 14, 23)),
            L("lich_ula_p16", P, "Ulaman", "Increases and Reductions to Projectile Speed also apply to Damage with Bows",
                ["Quiver"]),
            L("lich_ula_p17", P, "Ulaman", "(15-25)% increased Attack Damage while on Low Life",
                ["Ring", "Amulet"], new StatRange("atk_dmg_low_life", 15, 25)),
            L("lich_ula_p18", P, "Ulaman", "(20-30)% increased Magnitude of Shock if consumed Frenzy Charge Recently",
                ["Ring"], new StatRange("shock_frenzy", 20, 30)),
            L("lich_ula_p19", P, "Ulaman", "(40-64)% increased Magnitude of Damaging Ailments inflict",
                ["Staff"], new StatRange("ailment_mag", 40, 64)),
            L("lich_ula_p20", P, "Ulaman", "(4-5)% increased Spell Damage per 100 Maximum Life",
                ["Staff"], new StatRange("spell_dmg_per_life", 4, 5)),
            L("lich_ula_p21", P, "Ulaman", "(27-38)% increased Magnitude of Bleeding inflict",
                ["Wand"], new StatRange("bleed_mag", 27, 38)),
            L("lich_ula_p22", P, "Ulaman", "Gain (21-25)% of Damage as Extra Physical Damage",
                ["Wand"], new StatRange("extra_phys_dmg", 21, 25)),

            L("lich_ula_s01", S, "Ulaman", "(17-25)% increased Totem Placement speed",
                ["One Hand Mace"], new StatRange("totem_place_spd", 17, 25)),
            L("lich_ula_s02", S, "Ulaman", "(25-31)% increased Totem Placement speed",
                ["Two Hand Mace", "Talisman"], new StatRange("totem_place_spd", 25, 31)),
            L("lich_ula_s03", S, "Ulaman", "+1 to Level of all Skills",
                ["Amulet"], "IncreaseSocketedGemLevel"),
            L("lich_ula_s04", S, "Ulaman", "(10-20)% increased Reservation Efficiency of Herald Skills",
                ["Amulet"], new StatRange("herald_res_eff", 10, 20)),
            L("lich_ula_s05", S, "Ulaman", "+(13-17)% to Lightning and Chaos Resistances",
                ["armour", "Belt", "Ring", "Amulet"], new StatRange("light_chaos_res", 13, 17)),
            L("lich_ula_s06", S, "Ulaman", "+(9-15) to Strength and Dexterity",
                ["armour", "Belt", "Ring", "Amulet"], new StatRange("str_dex", 9, 15)),
            L("lich_ula_s07", S, "Ulaman", "(17-25)% reduced Slowing Potency of Debuffs on You if used Charm Recently",
                ["Belt"], new StatRange("slow_red_charm", 17, 25)),
            L("lich_ula_s08", S, "Ulaman", "(12-18)% increased Reservation Efficiency of Companion Skills",
                ["Body Armour"], new StatRange("companion_res_eff", 12, 18)),
            L("lich_ula_s09", S, "Ulaman", "Prevent (3-5)% of Damage from Deflected Hits",
                ["Body Armour"], new StatRange("deflect_prevent", 3, 5)),
            L("lich_ula_s10", S, "Ulaman", "Hits have (17-25)% reduced Critical Hit Chance against you",
                ["Body Armour", "Shield"], new StatRange("crit_red_against", 17, 25)),
            L("lich_ula_s11", S, "Ulaman", "(20-30)% reduced Poison Duration on you",
                ["Boots", "Belt"], new StatRange("poison_dur_red", 20, 30)),
            L("lich_ula_s12", S, "Ulaman", "Corrupted Blood cannot be inflicted on you",
                ["Boots"]),
            L("lich_ula_s13", S, "Ulaman", "(40-50)% increased Life Regeneration Rate while moving",
                ["Boots"], new StatRange("life_regen_move", 40, 50)),
            L("lich_ula_s14", S, "Ulaman", "(8-13)% increased Attack Speed; increased Attack Speed while Companion in Presence",
                ["Bow", "Spear"], new StatRange("atk_spd_companion", 8, 13)),
            L("lich_ula_s15", S, "Ulaman", "Projectile Attacks have (10-18)% chance to fire two additional Projectiles while moving",
                ["Bow", "Spear"], new StatRange("extra_proj_move", 10, 18)),
            L("lich_ula_s16", S, "Ulaman", "Attacks Chain an additional time",
                ["Crossbow"]),
            L("lich_ula_s17", S, "Ulaman", "Projectiles have (27-38)% increased Critical Damage Bonus against Enemies within 2m",
                ["Crossbow"], new StatRange("proj_crit_close", 27, 38)),
            L("lich_ula_s18", S, "Ulaman", "(10-16)% chance for Spell Skills to fire 2 additional Projectiles",
                ["Focus"], new StatRange("extra_spell_proj", 10, 16)),
            L("lich_ula_s19", S, "Ulaman", "(10-20)% of Spell Mana Cost Converted to Life Cost",
                ["Focus"], new StatRange("spell_mana_to_life", 10, 20)),
            L("lich_ula_s20", S, "Ulaman", "(15-20)% of Skill Mana Costs Converted to Life Costs",
                ["weapon"], new StatRange("mana_to_life_wpn", 15, 20)),
            L("lich_ula_s21", S, "Ulaman", "(10-20)% increased Magnitude of Ailments inflict",
                ["Gloves"], new StatRange("ailment_mag_gloves", 10, 20)),
            L("lich_ula_s22", S, "Ulaman", "(20-30)% increased chance to inflict Bleeding",
                ["Gloves"], new StatRange("bleed_chance", 20, 30)),
            L("lich_ula_s23", S, "Ulaman", "(8-12)% increased Skill Speed if consumed Frenzy Charge Recently",
                ["Gloves"], new StatRange("skill_spd_frenzy", 8, 12)),
            L("lich_ula_s24", S, "Ulaman", "(15-25)% chance for Attack Hits to apply Incision",
                ["Gloves"], new StatRange("incision_chance", 15, 25)),
            L("lich_ula_s25", S, "Ulaman", "(20-30)% increased chance to Poison",
                ["Gloves"], new StatRange("poison_chance", 20, 30)),
            L("lich_ula_s26", S, "Ulaman", "(13-20)% increased Critical Damage Bonus",
                ["Helmet"], new StatRange("crit_dmg", 13, 20)),
            L("lich_ula_s27", S, "Ulaman", "(8-12)% increased Life Cost Efficiency",
                ["Helmet"], new StatRange("life_cost_eff", 8, 12)),
            L("lich_ula_s28", S, "Ulaman", "Enemies you Mark take (4-8)% increased Damage",
                ["Helmet"], new StatRange("mark_dmg", 4, 8)),
            L("lich_ula_s29", S, "Ulaman", "Recover (6-12)% of Maximum Life when expend at least 10 Combo",
                ["Warstaff"], new StatRange("life_recover_combo", 6, 12)),
            L("lich_ula_s30", S, "Ulaman", "(10-14)% of Skill Mana Costs Converted to Life Costs",
                ["Quiver"], new StatRange("mana_to_life_quiv", 10, 14)),
            L("lich_ula_s31", S, "Ulaman", "Projectile Attacks have (8-12)% chance to fire two additional Projectiles while moving",
                ["Quiver"], new StatRange("extra_proj_move_quiv", 8, 12)),
            L("lich_ula_s32", S, "Ulaman", "Recover (2-3)% of maximum Life on Kill",
                ["Ring", "Amulet"], new StatRange("life_on_kill", 2, 3)),
            L("lich_ula_s33", S, "Ulaman", "(3-6)% increased Skill Speed",
                ["Ring", "Amulet"], new StatRange("skill_speed", 3, 6)),
            L("lich_ula_s34", S, "Ulaman", "(30-40)% of Physical Damage taken as Lightning while Shield raised; (8-15)% of damage taken from Blocked Hits",
                ["Shield"], new StatRange("phys_as_light", 30, 40), new StatRange("block_dmg_red", 8, 15)),
            L("lich_ula_s35", S, "Ulaman", "+(1-2)% to maximum Block chance",
                ["Shield"], new StatRange("max_block", 1, 2)),
            L("lich_ula_s36", S, "Ulaman", "(25-35)% increased Parried Debuff Duration",
                ["Shield"], new StatRange("parry_duration", 25, 35)),
            L("lich_ula_s37", S, "Ulaman", "(20-30)% increased Parried Debuff Magnitude",
                ["Shield"], new StatRange("parry_magnitude", 20, 30)),
            L("lich_ula_s38", S, "Ulaman", "(30-40)% increased Cast Speed when on Low Life",
                ["Staff"], new StatRange("cast_spd_low_life", 30, 40)),
            L("lich_ula_s39", S, "Ulaman", "(25-35)% chance for Spell Skills to fire 2 additional Projectiles",
                ["Staff"], new StatRange("extra_spell_proj_staff", 25, 35)),
            L("lich_ula_s40", S, "Ulaman", "Gain (3-6) Rage on Melee Hit",
                ["Talisman"], new StatRange("rage_on_hit", 3, 6)),
            L("lich_ula_s41", S, "Ulaman", "(31-39)% Break increased Armour",
                ["Wand"], new StatRange("break_armour_wand", 31, 39)),
            L("lich_ula_s42", S, "Ulaman", "Break Armour on Critical Hit with Spells equal to (11-18)% of Physical Damage dealt",
                ["Wand"], new StatRange("break_armour_spell_crit", 11, 18)),
            L("lich_ula_s43", S, "Ulaman", "Enemies Hindered by you take (4-7)% increased Physical Damage",
                ["Wand"], new StatRange("hinder_phys_dmg", 4, 7)),
        ];
    }

    private static ModDefinition L(string id, ModSlotType slot,
        string lich, string text, string[] tags, params StatRange[] stats) =>
        L(id, slot, lich, text, tags, exclusionGroup: null, stats);

    private static ModDefinition L(string id, ModSlotType slot,
        string lich, string text, string[] tags, string? exclusionGroup, params StatRange[] stats) => new()
    {
        ModId = id,
        Name = slot == ModSlotType.Prefix ? $"{lich}'s" : $"of {lich}",
        SlotType = slot,
        Group = id,
        ExclusionGroup = exclusionGroup,
        RequiredLevel = 65,
        Tier = 1,
        Weight = 100,
        WeightIsEstimated = true,
        IsLichExclusive = true,
        LichType = lich,
        Stats = stats.Length > 0 ? stats : [new StatRange("desecrated_effect", 0, 0)],
        Text = text,
        Tags = tags,
        SpawnWeights = [],
    };

    private void BuildEssenceMods()
    {
        var P = ModSlotType.Prefix;
        var S = ModSlotType.Suffix;
        var martialWeapons = new[] { "Bow", "Crossbow", "One Hand Mace", "Two Hand Mace", "One Hand Sword", "Two Hand Sword", "Sceptre", "Quarterstaff", "Spear", "Flail" };
        var oneHandMelee = new[] { "One Hand Mace", "One Hand Sword", "Sceptre", "Flail" };
        var twoHandMelee = new[] { "Two Hand Mace", "Two Hand Sword", "Quarterstaff", "Spear" };
        var oneHandGroup = oneHandMelee.Concat(["Bow"]).ToArray();
        var twoHandGroup = twoHandMelee.Concat(["Crossbow"]).ToArray();
        var allEquipment = new[] { "Body Armour", "Boots", "Gloves", "Helmet", "Shield", "Ring", "Amulet", "Belt", "Bow", "Crossbow", "Staff", "Wand", "One Hand Mace", "Two Hand Mace", "One Hand Sword", "Two Hand Sword", "Sceptre", "Quarterstaff", "Spear", "Flail" };

        _essenceMods =
        [
            E("ess_extra_cold", P, "EssenceExtraColdDamage", "Gain (15-20)% of Damage as Extra Cold Damage",
                72, martialWeapons, "MartialWeaponGainedDamage", new StatRange("extra_cold_pct", 15, 20)),
            E("ess_extra_fire", P, "EssenceExtraFireDamage", "Gain (15-20)% of Damage as Extra Fire Damage",
                72, martialWeapons, "MartialWeaponGainedDamage", new StatRange("extra_fire_pct", 15, 20)),
            E("ess_extra_lightning", P, "EssenceExtraLightningDamage", "Gain (15-20)% of Damage as Extra Lightning Damage",
                72, martialWeapons, "MartialWeaponGainedDamage", new StatRange("extra_lightning_pct", 15, 20)),
            E("ess_extra_physical", P, "EssenceExtraPhysicalDamage", "Gain (15-20)% of Damage as Extra Physical Damage",
                72, martialWeapons, "MartialWeaponGainedDamage", new StatRange("extra_phys_pct", 15, 20)),

            E("ess_life_pct", P, "IncreasedLifePercent", "(8-10)% increased maximum Life",
                72, ["Body Armour"], new StatRange("max_life_pct", 8, 10)),
            E("ess_mana_pct", P, "IncreasedManaPercent", "(4-6)% increased maximum Mana",
                72, ["Ring"], new StatRange("max_mana_pct", 4, 6)),
            E("ess_global_def", P, "GlobalIncreasedDefences", "(20-30)% increased Global Defences",
                72, ["Amulet"], new StatRange("global_def_pct", 20, 30)),
            E("ess_phys_as_chaos", P, "PhysTakenAsChaos", "(10-15)% of Physical Damage from Hits taken as Chaos Damage",
                72, ["Body Armour"], new StatRange("phys_as_chaos_pct", 10, 15)),
            E("ess_abyssal_lord_p", P, "EssenceAbyssalLord", "Bears the Mark of the Abyssal Lord",
                1, allEquipment, new StatRange("abyssal_lord", 1, 1)),

            E("ess_onslaught", S, "EssenceOnslaught", "(20-25)% chance to gain Onslaught on Killing Hits with this Weapon",
                72, martialWeapons, new StatRange("onslaught_chance", 20, 25)),
            E("ess_attack_level_onehand", S, "EssenceAttackSkillLevel", "+2 to Level of all Attack Skills",
                72, oneHandGroup, "IncreaseSocketedGemLevel", new StatRange("attack_skill_level", 2, 2)),
            E("ess_attack_level_twohand", S, "EssenceAttackSkillLevel", "+3 to Level of all Attack Skills",
                72, twoHandGroup, "IncreaseSocketedGemLevel", new StatRange("attack_skill_level", 3, 3)),
            E("ess_spell_level", S, "SpellSkillLevel", "+3 to Level of all Spell Skills",
                72, ["Wand", "Staff"], "IncreaseSocketedGemLevel", new StatRange("spell_skill_level", 3, 3)),
            E("ess_mana_cost_eff", S, "ManaCostEfficiency", "(18-20)% increased Mana Cost Efficiency",
                1, ["Focus", "Wand", "Staff"], new StatRange("mana_cost_eff", 18, 20)),
            E("ess_aura_mag", S, "AuraMagnitude", "Aura Skills have (15-20)% increased Magnitudes",
                1, ["Sceptre"], new StatRange("aura_magnitude", 15, 20)),

            E("ess_crit_dmg_red", S, "ReducedCritDamageBonus", "Hits against you have (40-50)% reduced Critical Damage Bonus",
                72, ["Body Armour"], new StatRange("crit_dmg_red", 40, 50)),
            E("ess_fire_recoup", S, "FireDamageTakenRecouped", "(26-30)% of Fire Damage taken Recouped as Life",
                1, ["Belt"], new StatRange("fire_recoup", 26, 30)),
            E("ess_cold_recoup", S, "ColdDamageTakenRecouped", "(26-30)% of Cold Damage taken Recouped as Life",
                1, ["Helmet"], new StatRange("cold_recoup", 26, 30)),
            E("ess_light_recoup", S, "LightningDamageTakenRecouped", "(26-30)% of Lightning Damage taken Recouped as Life",
                1, ["Gloves"], new StatRange("light_recoup", 26, 30)),
            E("ess_inc_attr", S, "IncreasedAttribute", "(7-10)% increased Strength/Dexterity/Intelligence",
                72, ["Amulet"], new StatRange("attr_pct", 7, 10)),
            E("ess_gold_qty", S, "IncreasedGoldQuantity", "(10-15)% increased Quantity of Gold Dropped by Slain Enemies",
                1, ["Gloves"], new StatRange("gold_qty", 10, 15)),
            E("ess_abyssal_lord_s", S, "EssenceAbyssalLord", "Bears the Mark of the Abyssal Lord",
                1, allEquipment, new StatRange("abyssal_lord", 1, 1)),
        ];
    }

    private static ModDefinition E(string id, ModSlotType slot, string group, string text,
        int requiredLevel, string[] tags, params StatRange[] stats) =>
        E(id, slot, group, text, requiredLevel, tags, exclusionGroup: null, stats);

    private static ModDefinition E(string id, ModSlotType slot, string group, string text,
        int requiredLevel, string[] tags, string? exclusionGroup, params StatRange[] stats) => new()
    {
        ModId = id,
        Name = text,
        SlotType = slot,
        Group = group,
        ExclusionGroup = exclusionGroup,
        RequiredLevel = requiredLevel,
        Tier = 1,
        Weight = 0,
        IsEssenceOnly = true,
        Stats = stats,
        Text = text,
        Tags = tags,
        SpawnWeights = [],
    };

    public List<ModDefinition> GetEssenceModsForItem(CraftableItem item) =>
        _essenceMods.Where(m => m.Tags.Count == 0 || m.Tags.Any(tag => MatchesLichTag(tag, item))).ToList();

    public List<ModDefinition> GetEligibleMods(CraftableItem item, ModSlotType slotType, int? minModLevel = null)
    {
        var occupiedGroups = item.OccupiedGroups;
        var itemTags = new HashSet<string>(item.Tags);

        var addedTags = new HashSet<string>();
        foreach (var prefix in item.Prefixes)
            foreach (var tag in prefix.Definition.AddsTags)
                addedTags.Add(tag);
        foreach (var suffix in item.Suffixes)
            foreach (var tag in suffix.Definition.AddsTags)
                addedTags.Add(tag);

        var allTags = new HashSet<string>(itemTags);
        allTags.UnionWith(addedTags);

        var coeBaseId = _coeWeightProvider is { IsInitialized: true }
            ? _coeWeightProvider.ResolveCoeBaseId(allTags, item.ItemClass)
            : -1;

        var result = new List<ModDefinition>();
        foreach (var mod in _mods)
        {
            if (mod.SlotType != slotType) continue;
            if (mod.RequiredLevel > item.ItemLevel) continue;
            if (minModLevel.HasValue && mod.RequiredLevel < minModLevel.Value) continue;
            if (mod.IsEssenceOnly) continue;
            if (occupiedGroups.Contains(mod.Family)) continue;

            var weight = EvaluateSpawnWeight(mod.SpawnWeights, allTags);
            if (weight <= 0) continue;

            bool isEstimated;
            if (_coeWeightProvider is { IsInitialized: true } &&
                _coeWeightProvider.TryGetWeight(mod.Group, coeBaseId, mod.RequiredLevel, out var coeWeight))
            {
                weight = coeWeight;
                isEstimated = false;
            }
            else if (_hasBinaryWeights)
            {
                weight = EstimateWeightFromTier(mod.Tier);
                isEstimated = true;
            }
            else
            {
                isEstimated = false;
            }

            result.Add(mod with { Weight = weight, WeightIsEstimated = isEstimated });
        }
        return result;
    }

    public List<ModDefinition> GetModPool(string baseItemId, int itemLevel, ModSlotType? slotType = null, int? minModLevel = null)
    {
        if (!_baseItemById.TryGetValue(baseItemId, out var baseItem))
            return [];

        var itemTags = new HashSet<string>(baseItem.Tags);

        var coeBaseId = _coeWeightProvider is { IsInitialized: true }
            ? _coeWeightProvider.ResolveCoeBaseId(itemTags, baseItem.ItemClass)
            : -1;

        var result = new List<ModDefinition>();
        foreach (var mod in _mods)
        {
            if (slotType.HasValue && mod.SlotType != slotType.Value) continue;
            if (mod.RequiredLevel > itemLevel) continue;
            if (minModLevel.HasValue && mod.RequiredLevel < minModLevel.Value) continue;
            if (mod.IsEssenceOnly) continue;

            var weight = EvaluateSpawnWeight(mod.SpawnWeights, itemTags);
            if (weight <= 0) continue;

            bool isEstimated;
            if (_coeWeightProvider is { IsInitialized: true } &&
                _coeWeightProvider.TryGetWeight(mod.Group, coeBaseId, mod.RequiredLevel, out var coeWeight))
            {
                weight = coeWeight;
                isEstimated = false;
            }
            else if (_hasBinaryWeights)
            {
                weight = EstimateWeightFromTier(mod.Tier);
                isEstimated = true;
            }
            else
            {
                isEstimated = false;
            }

            result.Add(mod with { Weight = weight, WeightIsEstimated = isEstimated });
        }
        return result;
    }

    private static bool DetectBinaryWeights(List<ModDefinition> mods)
    {
        var nonZeroWeights = mods
            .SelectMany(m => m.SpawnWeights)
            .Where(sw => sw.Weight > 0)
            .Select(sw => sw.Weight);
        return nonZeroWeights.Any() && nonZeroWeights.All(w => w == 1);
    }

    private static int EstimateWeightFromTier(int tier) => tier switch
    {
        <= 0 => 1000,
        1 => 25,
        2 => 50,
        3 => 100,
        4 => 200,
        5 => 400,
        6 => 800,
        _ => 1000,
    };

    private static int EvaluateSpawnWeight(IReadOnlyList<SpawnWeight> spawnWeights, HashSet<string> itemTags)
    {
        foreach (var sw in spawnWeights)
        {
            if (itemTags.Contains(sw.Tag))
                return sw.Weight;
        }
        return 0;
    }

    public CurrencyDefinition? GetCurrency(string currencyId) =>
        _currencies.FirstOrDefault(c => c.Id == currencyId);

    public List<CurrencyDefinition> GetCurrencyTiers(CurrencyMechanic mechanic) =>
        _currencies.Where(c => c.Mechanic == mechanic).ToList();

    public List<OmenDefinition> GetOmens() => _omens;

    public List<OmenDefinition> GetOmensForCurrency(string currencyName) =>
        _omens.Where(o => o.AffectedCurrency.Equals(currencyName, StringComparison.OrdinalIgnoreCase)).ToList();

    public OmenDefinition? GetOmenByEffect(OmenEffect effect) =>
        _omens.FirstOrDefault(o => o.EffectType == effect);

    public List<EssenceDefinition> GetEssences() => _essences;

    public List<AnointmentDefinition> GetAnointments() => _anointments;

    public List<EssenceDefinition> FindEssenceForMod(string modGroup, string? itemClass = null)
    {
        return _essences.Where(e =>
        {
            if (itemClass is not null)
            {
                if (e.ApplicableItemClasses.Count > 0 &&
                    !e.ApplicableItemClasses.Any(c => c.Equals(itemClass, StringComparison.OrdinalIgnoreCase)))
                    return false;

                var (mg, _) = e.GetModForItemClass(itemClass);
                return mg.Equals(modGroup, StringComparison.OrdinalIgnoreCase);
            }

            return e.GuaranteedModGroup.Equals(modGroup, StringComparison.OrdinalIgnoreCase) ||
                   e.Variants.Any(v => v.GuaranteedModGroup.Equals(modGroup, StringComparison.OrdinalIgnoreCase));
        }).ToList();
    }

    public List<ModDefinition> GetDesecratableModPool(CraftableItem item, ModSlotType slotType)
    {
        var normalPool = GetEligibleMods(item, slotType);
        var lichMods = _lichMods
            .Where(m => m.SlotType == slotType)
            .Where(m => m.RequiredLevel <= item.ItemLevel)
            .Where(m => IsLichModApplicable(m, item))
            .ToList();
        return [..normalPool, ..lichMods];
    }

    public List<ModDefinition> GetLichModsForItem(CraftableItem item) =>
        _lichMods.Where(m => IsLichModApplicable(m, item)).ToList();

    private static bool IsLichModApplicable(ModDefinition lichMod, CraftableItem item)
    {
        if (lichMod.Tags.Count == 0) return true;
        return lichMod.Tags.Any(tag => MatchesLichTag(tag, item));
    }

    private static bool MatchesLichTag(string tag, CraftableItem item)
    {
        if (string.Equals(tag, item.ItemClass, StringComparison.OrdinalIgnoreCase))
            return true;
        if (tag == "weapon" && item.Tags.Contains("weapon"))
            return true;
        if (tag == "armour" && item.ItemClass is "Body Armour" or "Helmet" or "Gloves" or "Boots" or "Shield")
            return true;
        if (tag == "mace" && item.ItemClass is "One Hand Mace" or "Two Hand Mace")
            return true;
        return false;
    }

    public decimal GetMarketPrice(string itemName)
    {
        if (_marketPrices.TryGetValue(itemName, out var livePrice))
            return livePrice;

        if (FallbackPrices.TryGetValue(itemName, out var fallback))
            return fallback;

        return 1m;
    }

    public async Task UpdateMarketPricesAsync(string league, CancellationToken ct = default)
    {
        var names = FallbackPrices.Keys
            .Concat(_currencies.Select(c => c.Name))
            .Concat(_omens.Select(o => o.Name))
            .Concat(_essences.Select(e => e.Name))
            .Concat(_anointments.SelectMany(a => a.Emotions.Select(e => e.ItemName)))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var prices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var item = new ParsedItem { Name = name, TypeLine = name, Rarity = ItemRarity.Currency };
            var estimate = await _pricingService.GetEstimateAsync(item, league, ct);
            if (estimate is not null && estimate.ChaosValue > 0)
                prices[name] = (decimal)estimate.ChaosValue;
        }

        if (prices.Count > 0)
            _marketPrices = prices;
    }

    public List<CraftingBaseItem> GetCraftableBases() => _baseItems;

    public CraftingBaseItem? GetBaseItem(string baseItemId) =>
        _baseItemById.GetValueOrDefault(baseItemId);

    public CraftingBaseItem? FindBaseItem(string baseName, string itemClass) =>
        _baseItemByNameClass.GetValueOrDefault($"{baseName}|{itemClass}");

    public CraftingBaseItem? FindBaseItemBySubstring(string text, string itemClass)
    {
        CraftingBaseItem? best = null;
        foreach (var b in _baseItems)
        {
            if (!string.Equals(b.ItemClass, itemClass, StringComparison.OrdinalIgnoreCase)) continue;
            if (text.Contains(b.Name, StringComparison.OrdinalIgnoreCase))
            {
                if (best is null || b.Name.Length > best.Name.Length)
                    best = b;
            }
        }
        return best;
    }

    private static readonly JsonSerializerOptions SnakeCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private static readonly JsonSerializerOptions AnointmentJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private record AnointmentCatalogSnapshot
    {
        public List<AnointmentDefinition>? Items { get; init; }
    }

    private record RePoeMod
    {
        [JsonPropertyName("domain")] public string? Domain { get; init; }
        [JsonPropertyName("generation_type")] public string? GenerationType { get; init; }
        [JsonPropertyName("name")] public string? Name { get; init; }
        [JsonPropertyName("required_level")] public int RequiredLevel { get; init; }
        [JsonPropertyName("groups")] public List<string>? Groups { get; init; }
        [JsonPropertyName("type")] public string? Type { get; init; }
        [JsonPropertyName("stats")] public List<RePoeStatEntry>? Stats { get; init; }
        [JsonPropertyName("text")] public string? Text { get; init; }
        [JsonPropertyName("is_essence_only")] public bool IsEssenceOnly { get; init; }
        [JsonPropertyName("spawn_weights")] public List<RePoeSpawnWeight>? SpawnWeights { get; init; }
        [JsonPropertyName("generation_weights")] public List<RePoeSpawnWeight>? GenerationWeights { get; init; }
        [JsonPropertyName("adds_tags")] public List<string>? AddsTags { get; init; }
        [JsonPropertyName("implicit_tags")] public List<string>? ImplicitTags { get; init; }
    }

    private record RePoeStatEntry
    {
        [JsonPropertyName("id")] public string? Id { get; init; }
        [JsonPropertyName("min")] public int Min { get; init; }
        [JsonPropertyName("max")] public int Max { get; init; }
    }

    private record RePoeSpawnWeight
    {
        [JsonPropertyName("tag")] public string? Tag { get; init; }
        [JsonPropertyName("weight")] public int Weight { get; init; }
    }

    private record RePoeBaseItem
    {
        [JsonPropertyName("domain")] public string? Domain { get; init; }
        [JsonPropertyName("name")] public string? Name { get; init; }
        [JsonPropertyName("item_class")] public string? ItemClass { get; init; }
        [JsonPropertyName("tags")] public List<string>? Tags { get; init; }
        [JsonPropertyName("drop_level")] public int DropLevel { get; init; }
        [JsonPropertyName("release_state")] public string? ReleaseState { get; init; }
        [JsonPropertyName("implicits")] public List<string>? Implicits { get; init; }
    }
}
