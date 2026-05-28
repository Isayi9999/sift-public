using System.Text.RegularExpressions;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class CraftingItemAnalyzer : ICraftingItemAnalyzer
{
    private readonly IItemParser _parser;
    private readonly ICraftingDataService _data;

    public CraftingItemAnalyzer(IItemParser parser, ICraftingDataService data)
    {
        _parser = parser;
        _data = data;
    }

    public CraftableItem? AnalyzeItem(string clipboardText)
    {
        var parsed = _parser.Parse(clipboardText);
        if (parsed is null) return null;
        if (parsed.Rarity is not (ItemRarity.Normal or ItemRarity.Magic or ItemRarity.Rare))
            return null;
        if (parsed.ItemClass is null || parsed.ItemLevel is null)
            return null;

        var normalizedClass = NormalizeItemClass(parsed.ItemClass);
        var baseItem = _data.FindBaseItem(parsed.TypeLine, normalizedClass);
        if (baseItem is null)
        {
            baseItem = FindBaseByName(parsed.TypeLine);
        }
        if (baseItem is null && parsed.Rarity == ItemRarity.Magic)
        {
            baseItem = _data.FindBaseItemBySubstring(parsed.Name, normalizedClass);
        }
        if (baseItem is null) return null;

        var craftable = new CraftableItem
        {
            BaseItemId = baseItem.Id,
            BaseName = baseItem.Name,
            ItemClass = baseItem.ItemClass,
            Tags = baseItem.Tags.ToList(),
            ItemLevel = parsed.ItemLevel.Value,
            Rarity = parsed.Rarity,
            Sockets = parsed.Sockets,
            Quality = parsed.Quality,
        };

        if (parsed.ExplicitMods.Count > 0)
        {
            var modPool = _data.GetModPool(baseItem.Id, parsed.ItemLevel.Value);
            var lichMods = _data.GetLichModsForItem(craftable);
            var combinedPool = new List<ModDefinition>(modPool.Count + lichMods.Count);
            combinedPool.AddRange(modPool);
            combinedPool.AddRange(lichMods);

            foreach (var rawModText in parsed.ExplicitMods)
            {
                if (rawModText.EndsWith("(enchant)") || rawModText.EndsWith("(implicit)"))
                    continue;
                if (IsFlavorText(rawModText))
                    continue;

                var isCrafted = rawModText.EndsWith("(crafted)", StringComparison.OrdinalIgnoreCase);
                var isDesecrated = rawModText.EndsWith("(desecrated)", StringComparison.OrdinalIgnoreCase);
                var modText = StripAnnotations(rawModText);

                var matched = MatchModText(modText, combinedPool);
                if (matched is not null)
                {
                    var rolledValues = ExtractValues(modText, matched);
                    var countsAsDesecrated = isDesecrated || matched.IsLichExclusive;
                    var crafted = new CraftedMod
                    {
                        Definition = matched,
                        RolledValues = rolledValues,
                        IsCrafted = isCrafted,
                        IsDesecrated = countsAsDesecrated,
                    };

                    if (matched.SlotType == ModSlotType.Prefix)
                        craftable.Prefixes.Add(crafted);
                    else
                        craftable.Suffixes.Add(crafted);

                    if (isCrafted)
                        craftable.HasCraftedModifier = true;
                    if (countsAsDesecrated)
                        craftable.HasDesecrateMod = true;
                }
            }
        }

        return craftable;
    }

    private static readonly string[] FlavorTexts =
        ["Sanctified", "Eater of Worlds", "Searing Exarch", "Elder", "Shaper"];

    private static bool IsFlavorText(string text) =>
        FlavorTexts.Any(f => text.Equals(f, StringComparison.OrdinalIgnoreCase));

    private static string StripAnnotations(string modText)
    {
        return Regex.Replace(modText, @"\s*\((desecrated|crafted|augmented|fractured)\)\s*$", "",
            RegexOptions.IgnoreCase).Trim();
    }

    private CraftingBaseItem? FindBaseByName(string name)
    {
        return _data.GetCraftableBases()
            .FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeItemClass(string itemClass)
    {
        return itemClass.TrimEnd('s') switch
        {
            "Body Armour" => "Body Armour",
            "Boot" => "Boots",
            "Glove" => "Gloves",
            var s => s,
        };
    }

    private static ModDefinition? MatchModText(string modText, List<ModDefinition> pool)
    {
        var normalized = NormalizeModText(modText);

        ModDefinition? bestMatch = null;
        int bestScore = 0;

        foreach (var mod in pool)
        {
            if (mod.Text is null) continue;
            var modNormalized = NormalizeModText(mod.Text);

            if (modNormalized == normalized)
            {
                var values = ExtractNumericValues(modText);
                if (values.Count > 0 && mod.Stats.Count > 0)
                {
                    bool inRange = true;
                    for (int i = 0; i < Math.Min(values.Count, mod.Stats.Count); i++)
                    {
                        if (values[i] < mod.Stats[i].Min || values[i] > mod.Stats[i].Max)
                        {
                            inRange = false;
                            break;
                        }
                    }
                    if (inRange) return mod;
                }

                if (bestMatch is null)
                    bestMatch = mod;
            }
            else if (bestMatch is null)
            {
                var score = ComputeSimilarity(normalized, modNormalized);
                if (score > bestScore && score > 70)
                {
                    bestScore = score;
                    bestMatch = mod;
                }
            }
        }

        return bestMatch;
    }

    private static string NormalizeModText(string text)
    {
        var result = Regex.Replace(text, @"\[[^\]|]+\|([^\]]+)\]", "$1");
        result = Regex.Replace(result, @"\[([^\]]+)\]", "$1");
        result = Regex.Replace(result, @"\(\d+(?:\.\d+)?-\d+(?:\.\d+)?\)", "#");
        result = Regex.Replace(result, @"[\+\-]?\d+(\.\d+)?", "#");
        result = result.Replace("+#", "#").Replace("-#", "#");
        result = Regex.Replace(result, @"\s+", " ").Trim();
        return result.ToLowerInvariant();
    }

    private static List<int> ExtractNumericValues(string text)
    {
        return Regex.Matches(text, @"[\+\-]?(\d+)")
            .Select(m => int.TryParse(m.Groups[1].Value, out var v) ? v : 0)
            .ToList();
    }

    private static List<int> ExtractValues(string modText, ModDefinition mod)
    {
        var values = ExtractNumericValues(modText);
        while (values.Count < mod.Stats.Count)
            values.Add(mod.Stats[values.Count].Min);
        return values.Take(mod.Stats.Count).ToList();
    }

    private static int ComputeSimilarity(string a, string b)
    {
        if (a == b) return 100;
        if (a.Length == 0 || b.Length == 0) return 0;

        var longer = a.Length >= b.Length ? a : b;
        var shorter = a.Length >= b.Length ? b : a;

        if (longer.Contains(shorter))
            return (int)(100.0 * shorter.Length / longer.Length);

        var common = a.Intersect(b).Count();
        return (int)(100.0 * common / Math.Max(a.Length, b.Length));
    }
}
