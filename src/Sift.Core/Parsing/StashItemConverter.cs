using System.Text;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Parsing;

public static class StashItemConverter
{
    public static ParsedItem ToParserItem(StashItem item)
    {
        int? gemLevel = null;
        int? quality = null;
        int? mapTier = null;

        foreach (var prop in item.Properties)
        {
            if (prop.Name == "Level" && int.TryParse(StripAugmented(prop.Value), out var lv))
                gemLevel = lv;
            else if (prop.Name == "Quality" && prop.Value is not null)
            {
                var qStr = prop.Value.Replace("+", "").Replace("%", "").Trim();
                if (int.TryParse(qStr, out var q))
                    quality = q;
            }
            else if (prop.Name == "Map Tier" && int.TryParse(StripAugmented(prop.Value), out var mt))
                mapTier = mt;
        }

        return new ParsedItem
        {
            Name = item.Name,
            TypeLine = item.TypeLine,
            Rarity = item.Rarity,
            ItemLevel = item.ItemLevel,
            Quality = quality,
            IsCorrupted = item.Corrupted,
            IsIdentified = item.Identified,
            Sockets = item.Sockets,
            GemLevel = gemLevel,
            MapTier = mapTier,
            StackSize = item.StackSize,
            ExplicitMods = item.ExplicitMods,
            ImplicitMods = item.ImplicitMods,
            RawText = BuildPseudoClipboardText(item)
        };
    }

    public static string BuildPseudoClipboardText(StashItem item)
    {
        var sb = new StringBuilder();

        sb.AppendLine($"Rarity: {RarityToString(item.Rarity)}");

        if (item.Name != item.TypeLine)
            sb.AppendLine(item.Name);
        sb.AppendLine(item.TypeLine);

        sb.AppendLine("--------");

        foreach (var prop in item.Properties)
        {
            if (prop.Value is not null)
                sb.AppendLine($"{prop.Name}: {prop.Value}");
            else
                sb.AppendLine(prop.Name);
        }

        if (item.Properties.Count > 0)
            sb.AppendLine("--------");

        if (item.Requirements.Count > 0)
        {
            sb.AppendLine("Requirements:");
            foreach (var req in item.Requirements)
            {
                if (req.Value is not null)
                    sb.AppendLine($"{req.Name}: {req.Value}");
            }
            sb.AppendLine("--------");
        }

        if (item.Sockets.HasValue && item.Sockets.Value > 0)
        {
            sb.AppendLine($"Sockets: {string.Join(" ", Enumerable.Repeat("S", item.Sockets.Value))}");
            sb.AppendLine("--------");
        }

        sb.AppendLine($"Item Level: {item.ItemLevel}");
        sb.AppendLine("--------");

        if (item.ImplicitMods.Count > 0)
        {
            foreach (var mod in item.ImplicitMods)
                sb.AppendLine(mod);
            sb.AppendLine("--------");
        }

        foreach (var mod in item.ExplicitMods)
            sb.AppendLine(mod);

        if (item.Corrupted)
        {
            sb.AppendLine("--------");
            sb.AppendLine("Corrupted");
        }

        return sb.ToString();
    }

    private static string RarityToString(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Normal => "Normal",
        ItemRarity.Magic => "Magic",
        ItemRarity.Rare => "Rare",
        ItemRarity.Unique => "Unique",
        ItemRarity.Currency => "Currency",
        ItemRarity.Gem => "Gem",
        ItemRarity.DivinationCard => "Divination Card",
        _ => "Normal"
    };

    private static string? StripAugmented(string? value)
    {
        if (value is null) return null;
        var sb = new StringBuilder();
        foreach (var c in value)
        {
            if (char.IsDigit(c) || c == '-')
                sb.Append(c);
        }
        return sb.Length > 0 ? sb.ToString() : null;
    }
}
