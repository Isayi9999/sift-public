namespace Sift.Core.Models;

public static class ZoneDisplayName
{
    private static readonly IReadOnlyDictionary<string, string> Overrides =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MapSevenWaters"] = "Confluence",
        };

    public static string Format(string zoneName)
    {
        var classifiedName = ZoneClassifier.ToDisplayName(zoneName);
        if (!string.Equals(classifiedName, zoneName, StringComparison.Ordinal))
            return classifiedName;

        if (Overrides.TryGetValue(zoneName, out var displayName))
            return displayName;

        var name = classifiedName;
        if (name.StartsWith("Map", StringComparison.Ordinal) && name.Length > 3 && char.IsUpper(name[3]))
            name = name[3..];
        else if (name.StartsWith("Hideout", StringComparison.Ordinal))
            return "Hideout";

        var sb = new System.Text.StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c is '_' or '-' || char.IsWhiteSpace(c))
            {
                if (sb.Length > 0 && sb[^1] != ' ')
                    sb.Append(' ');
                continue;
            }

            if (i > 0 &&
                char.IsUpper(c) &&
                !char.IsUpper(name[i - 1]) &&
                name[i - 1] is not '_' and not '-' &&
                !char.IsWhiteSpace(name[i - 1]) &&
                sb.Length > 0 &&
                sb[^1] != ' ')
            {
                sb.Append(' ');
            }

            sb.Append(c);
        }

        var formatted = sb.ToString().Trim();
        return formatted.Length > 0 ? formatted : zoneName;
    }
}
