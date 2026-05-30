using System.Text.RegularExpressions;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Parsing;

public partial class ItemParser : IItemParser
{
    private const string SectionSeparator = "--------";

    public ParsedItem? Parse(string clipboardText)
    {
        if (string.IsNullOrWhiteSpace(clipboardText))
            return null;

        var sections = SplitSections(clipboardText);
        if (sections.Count == 0)
            return null;

        var header = sections[0];
        if (!TryParseHeader(header, out var itemClass, out var rarity, out var name, out var typeLine))
            return null;

        int? itemLevel = null;
        int? quality = null;
        int? armour = null;
        int? evasion = null;
        int? energyShield = null;
        int? sockets = null;
        int? requiredLevel = null;
        int? gemLevel = null;
        int? mapTier = null;
        int? stackSize = null;
        bool isCorrupted = false;
        bool isIdentified = true;
        var implicitMods = new List<string>();
        var explicitMods = new List<string>();

        var mapTierMatch = MapTierPattern().Match(typeLine);
        if (mapTierMatch.Success && int.TryParse(mapTierMatch.Groups[1].Value, out var parsedMapTier))
            mapTier = parsedMapTier;

        int itemLevelSectionIndex = -1;
        var implicitModSections = new List<List<string>>();
        var explicitModSections = new List<List<string>>();

        for (int i = 1; i < sections.Count; i++)
        {
            var section = sections[i];
            var firstLine = section[0];

            if (firstLine.StartsWith("Quality:"))
            {
                quality = ExtractNumber(firstLine);
                ParseDefenseProperties(section, out armour, out evasion, out energyShield);
            }
            else if (firstLine.StartsWith("Armour:") || firstLine.StartsWith("Evasion:") || firstLine.StartsWith("Energy Shield:"))
            {
                ParseDefenseProperties(section, out armour, out evasion, out energyShield);
            }
            else if (firstLine.StartsWith("Requirements:") || firstLine.StartsWith("Requires:"))
            {
                requiredLevel = ParseRequiredLevel(section);
            }
            else if (firstLine.StartsWith("Sockets:"))
            {
                sockets = ParseSocketCount(firstLine);
            }
            else if (firstLine.StartsWith("Level:") && rarity == ItemRarity.Gem)
            {
                gemLevel = ExtractNumber(firstLine);
                foreach (var line in section)
                {
                    if (line.StartsWith("Quality:"))
                        quality = ExtractNumber(line);
                }
            }
            else if (firstLine.StartsWith("Stack Size:"))
            {
                var stackMatch = StackSizePattern().Match(firstLine);
                if (stackMatch.Success && int.TryParse(stackMatch.Groups[1].Value, out var parsedStack))
                    stackSize = parsedStack;
            }
            else if (firstLine.StartsWith("Item Level:"))
            {
                itemLevel = ExtractNumber(firstLine);
                itemLevelSectionIndex = i;
            }
            else if (firstLine == "Corrupted")
            {
                isCorrupted = true;
            }
            else if (firstLine == "Unidentified")
            {
                isIdentified = false;
            }
            else if (IsModSection(section))
            {
                if (IsImplicitModifierSection(section) || itemLevelSectionIndex < 0 || i < itemLevelSectionIndex)
                {
                    implicitModSections.Add(section);
                }
                else
                {
                    explicitModSections.Add(section);
                }
            }
        }

        if (rarity == ItemRarity.Unique)
            RemoveUniqueFlavourText(explicitModSections);

        foreach (var section in implicitModSections)
            AddParsedModLines(implicitMods, section);
        foreach (var section in explicitModSections)
            AddParsedModLines(explicitMods, section);

        return new ParsedItem
        {
            Name = name,
            TypeLine = typeLine,
            Rarity = rarity,
            ItemClass = itemClass,
            ItemLevel = itemLevel,
            Quality = quality,
            Sockets = sockets,
            IsCorrupted = isCorrupted,
            IsIdentified = isIdentified,
            Armour = armour,
            Evasion = evasion,
            EnergyShield = energyShield,
            RequiredLevel = requiredLevel,
            GemLevel = gemLevel,
            MapTier = mapTier,
            StackSize = stackSize,
            ExplicitMods = explicitMods,
            ImplicitMods = implicitMods,
            RawText = clipboardText
        };
    }

    private static List<List<string>> SplitSections(string text)
    {
        var sections = new List<List<string>>();
        var current = new List<string>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();

            if (line == SectionSeparator)
            {
                if (current.Count > 0)
                {
                    sections.Add(current);
                    current = [];
                }
                continue;
            }

            current.Add(line);
        }

        if (current.Count > 0)
            sections.Add(current);

        return sections;
    }

    private static bool TryParseHeader(
        List<string> header,
        out string? itemClass,
        out ItemRarity rarity,
        out string name,
        out string typeLine)
    {
        itemClass = null;
        rarity = ItemRarity.Normal;
        name = string.Empty;
        typeLine = string.Empty;

        foreach (var line in header)
        {
            if (line.StartsWith("Item Class:"))
                itemClass = line["Item Class:".Length..].Trim();
            else if (line.StartsWith("Rarity:"))
            {
                var rarityText = line["Rarity:".Length..].Trim();
                rarity = ParseRarity(rarityText);
            }
        }

        if (!header.Any(l => l.StartsWith("Rarity:")))
            return false;

        var dataLines = header
            .Where(l => !l.StartsWith("Item Class:") && !l.StartsWith("Rarity:"))
            .ToList();

        if (dataLines.Count >= 2)
        {
            name = dataLines[0];
            typeLine = dataLines[1];
        }
        else if (dataLines.Count == 1)
        {
            name = dataLines[0];
            typeLine = dataLines[0];
        }
        else
        {
            return false;
        }

        return true;
    }

    private static ItemRarity ParseRarity(string text) => text.ToLowerInvariant() switch
    {
        "normal" => ItemRarity.Normal,
        "magic" => ItemRarity.Magic,
        "rare" => ItemRarity.Rare,
        "unique" => ItemRarity.Unique,
        "currency" => ItemRarity.Currency,
        "gem" => ItemRarity.Gem,
        "divination card" => ItemRarity.DivinationCard,
        _ => ItemRarity.Normal
    };

    private static void ParseDefenseProperties(List<string> section, out int? armour, out int? evasion, out int? energyShield)
    {
        armour = null;
        evasion = null;
        energyShield = null;

        foreach (var line in section)
        {
            if (line.StartsWith("Armour:"))
                armour = ExtractNumber(line);
            else if (line.StartsWith("Evasion:") || line.StartsWith("Evasion Rating:"))
                evasion = ExtractNumber(line);
            else if (line.StartsWith("Energy Shield:"))
                energyShield = ExtractNumber(line);
        }
    }

    private static int? ParseRequiredLevel(List<string> section)
    {
        foreach (var line in section)
        {
            if (line.StartsWith("Level:"))
                return ExtractNumber(line);
            if (line.StartsWith("Requires:"))
            {
                var match = RequiresLevelPattern().Match(line);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var level))
                    return level;
            }
        }
        return null;
    }

    private static int? ParseSocketCount(string line)
    {
        var value = line["Sockets:".Length..].Trim();
        if (string.IsNullOrEmpty(value)) return null;
        return value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static int? ExtractNumber(string text)
    {
        var match = NumberPattern().Match(text);
        return match.Success ? int.Parse(match.Value) : null;
    }

    private static bool IsModSection(List<string> section)
    {
        if (section.Count == 0) return false;
        var first = section[0];
        return !first.StartsWith("Item Class:")
               && !first.StartsWith("Rarity:")
               && !first.StartsWith("Quality:")
               && !first.StartsWith("Requirements:")
               && !first.StartsWith("Requires:")
               && !first.StartsWith("Item Level:")
               && !first.StartsWith("Sockets:")
               && !first.StartsWith("Armour:")
               && !first.StartsWith("Evasion:")
               && !first.StartsWith("Energy Shield:")
               && !first.StartsWith("Stack Size:")
               && !first.StartsWith("Level:")
               && first != "Corrupted"
               && first != "Unidentified"
               && first != "Mirrored";
    }

    private static bool IsImplicitModifierSection(List<string> section)
    {
        foreach (var line in section)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            return TryParseModifierMetadataTag(line, out var tag) && tag == "implicit";
        }

        return false;
    }

    private static void AddParsedModLines(List<string> target, List<string> section)
    {
        string? activeTag = null;

        foreach (var line in section)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (TryParseModifierMetadataTag(line, out var tag))
            {
                activeTag = tag;
                continue;
            }

            target.Add(AppendModifierTag(line, activeTag));
        }
    }

    private static bool TryParseModifierMetadataTag(string line, out string? tag)
    {
        tag = null;
        if (!line.StartsWith('{') || !line.EndsWith('}'))
            return false;

        var metadata = line[1..^1].Trim();
        tag = metadata switch
        {
            var text when text.Contains("Desecrated", StringComparison.OrdinalIgnoreCase) => "desecrated",
            var text when text.Contains("Implicit Modifier", StringComparison.OrdinalIgnoreCase) => "implicit",
            var text when text.Contains("Crafted", StringComparison.OrdinalIgnoreCase) => "crafted",
            var text when text.Contains("Fractured", StringComparison.OrdinalIgnoreCase) => "fractured",
            var text when text.Contains("Enchant", StringComparison.OrdinalIgnoreCase) => "enchant",
            var text when text.Contains("Rune", StringComparison.OrdinalIgnoreCase) => "rune",
            var text when text.Contains("Mutated", StringComparison.OrdinalIgnoreCase) => "mutated",
            _ => null
        };

        return true;
    }

    private static string AppendModifierTag(string line, string? tag)
    {
        if (tag is null || TagSuffixPattern().IsMatch(line))
            return line;

        return $"{line} ({tag})";
    }

    private static void RemoveUniqueFlavourText(List<List<string>> explicitModSections)
    {
        for (var i = explicitModSections.Count - 1; i >= 0; i--)
        {
            var section = explicitModSections[i];
            var lastModLine = section.FindLastIndex(IsLikelyStatLine);

            if (lastModLine < 0)
            {
                explicitModSections.RemoveAt(i);
                continue;
            }

            if (lastModLine < section.Count - 1)
                section.RemoveRange(lastModLine + 1, section.Count - lastModLine - 1);

            break;
        }
    }

    private static bool IsLikelyStatLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return false;
        if (NumberPattern().IsMatch(line))
            return true;
        if (line.Contains('(') && line.Contains(')'))
            return true;

        ReadOnlySpan<string> statTerms =
        [
            "Accuracy", "Ailment", "Armour", "Attack", "Attribute", "Bleeding", "Block",
            "Cast", "Chaos", "Charge", "Cold", "Critical", "Curse", "Damage", "Dexterity",
            "Elemental", "Energy Shield", "Evasion", "Fire", "Freeze", "Hit", "Ignite",
            "Intelligence", "Life", "Lightning", "Mana", "Minion", "Movement", "Poison",
            "Poisoned", "Projectile", "Quality", "Rage", "Rarity", "Resistance", "Shock",
            "Skill", "Socket", "Speed", "Spell", "Spirit", "Strength", "Stun", "You",
            "Your"
        ];

        foreach (var term in statTerms)
        {
            if (line.Contains(term, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"Requires:\s*Level\s+(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex RequiresLevelPattern();

    [GeneratedRegex(@"\s*\((augmented|crafted|desecrated|implicit|enchant|fractured|rune|mutated)\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TagSuffixPattern();

    [GeneratedRegex(@"Tier\s+(\d+)")]
    private static partial Regex MapTierPattern();

    [GeneratedRegex(@"Stack Size:\s*(\d+)")]
    private static partial Regex StackSizePattern();
}
