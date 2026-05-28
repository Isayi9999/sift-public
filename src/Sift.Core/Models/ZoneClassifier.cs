namespace Sift.Core.Models;

public static class ZoneClassifier
{
    private static readonly IReadOnlyDictionary<string, string> GeneratedAreaNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["G1WORLDMAP"] = "Act 1",
        ["G11"] = "The Riverbank",
        ["G12"] = "Clearfell",
        ["G13"] = "Mud Burrow",
        ["G14"] = "The Grelwood",
        ["G15"] = "The Red Vale",
        ["G16"] = "The Grim Tangle",
        ["G17"] = "Cemetery of the Eternals",
        ["G18"] = "Mausoleum of the Praetor",
        ["G19"] = "Tomb of the Consort",
        ["G110"] = "Root Hollow",
        ["G111"] = "Hunting Grounds",
        ["G112"] = "Freythorn",
        ["G1131"] = "Ogham Farmlands",
        ["G1132"] = "Ogham Village",
        ["G114"] = "The Manor Ramparts",
        ["G115"] = "Ogham Manor",
        ["G1TOWN"] = "Clearfell Encampment",

        ["G2WORLDMAP"] = "Act 2",
        ["G21"] = "Vastiri Outskirts",
        ["G2101"] = "Mawdun Quarry",
        ["G2102"] = "Mawdun Mine",
        ["G22"] = "Traitor's Passage",
        ["G23"] = "The Halani Gates",
        ["G23A"] = "The Halani Gates",
        ["G23S"] = "The Halani Gates",
        ["G241"] = "Keth",
        ["G242"] = "The Lost City",
        ["G243"] = "Buried Shrines",
        ["G251"] = "Mastodon Badlands",
        ["G252"] = "The Bone Pits",
        ["G26"] = "Valley of the Titans",
        ["G27"] = "The Titan Grotto",
        ["G28"] = "Deshar",
        ["G28A"] = "Deshar",
        ["G291"] = "Path of Mourning",
        ["G292"] = "The Spires of Deshar",
        ["G211"] = "The Dreadnought's Wake",
        ["G2121"] = "The Dreadnought",
        ["G2122"] = "Dreadnought Vanguard",
        ["G213"] = "Trial of the Sekhemas",
        ["G2TOWN"] = "The Ardura Caravan",

        ["G3WORLDMAP"] = "Act 3",
        ["G31"] = "Sandswept Marsh",
        ["G321"] = "Infested Barrens",
        ["G322"] = "The Matlan Waterways",
        ["G33"] = "Jungle Ruins",
        ["G34"] = "The Venom Crypts",
        ["G35"] = "Chimeral Wetlands",
        ["G361"] = "Jiquani's Machinarium",
        ["G362"] = "Jiquani's Sanctum",
        ["G37"] = "The Azak Bog",
        ["G38"] = "The Drowned City",
        ["G39"] = "The Molten Vault",
        ["G310"] = "The Trial of Chaos",
        ["G310AIRLOCK"] = "The Temple of Chaos",
        ["G311"] = "Apex of Filth",
        ["G312"] = "Temple of Kopec",
        ["G314"] = "Utzaal",
        ["G315"] = "Library of Kamasa",
        ["G316"] = "Aggorat",
        ["G317"] = "The Black Chambers",
        ["G3TOWN"] = "Ziggurat Encampment",

        ["G4WORLDMAP"] = "Act 4",
        ["G411"] = "Isle of Kin",
        ["G412"] = "Volcanic Warrens",
        ["G421"] = "Kedge Bay",
        ["G422"] = "Journey's End",
        ["G431"] = "Whakapanu Island",
        ["G432"] = "Singing Caverns",
        ["G441"] = "Eye of Hinekora",
        ["G442"] = "Halls of the Dead",
        ["G443"] = "Trial of the Ancestors",
        ["G451"] = "Abandoned Prison",
        ["G452"] = "Solitary Confinement",
        ["G47"] = "Shrike Island",
        ["G48A"] = "Arastas",
        ["G48B"] = "Arastas",
        ["G49"] = "Isle of Decay",
        ["G410"] = "The Excavation",
        ["G4111A"] = "Ngakanu",
        ["G4111B"] = "Ngakanu",
        ["G4112"] = "Heart of the Tribe",
        ["G413"] = "Plunder's Point",
        ["G414"] = "Brinerot Cove",
        ["G4TOWN"] = "Kingsmarch",

        ["P11"] = "Scorched Farmlands",
        ["P12"] = "Stones of Serle",
        ["P13"] = "The Blackwood",
        ["P14"] = "Holten",
        ["P15"] = "Wolvenhold",
        ["P16"] = "Holten Estate",
        ["P21"] = "The Khari Crossing",
        ["P22"] = "Pools of Khatal",
        ["P23"] = "Sel Khari Sanctuary",
        ["P25"] = "The Galai Gates",
        ["P26"] = "Qimah",
        ["P27"] = "Qimah Reservoir",
        ["P31"] = "Ashen Forest",
        ["P32"] = "Kriar Village",
        ["P33"] = "Glacial Tarn",
        ["P34"] = "Howling Caves",
        ["P35"] = "Kriar Peaks",
        ["P36"] = "Etched Ravine",
        ["P37"] = "The Cuachic Vault",
    };

    private static readonly HashSet<string> TownZones = new(StringComparer.OrdinalIgnoreCase)
    {
        // Act 1
        "The Clearfell Encampment",
        // Act 2
        "The Mud Burrow",
        // Act 3
        "Ogham Village",
        "Ogham",
        // Act Endings / Hubs
        "Pilgrim Road",
        "Ziggurat Encampment",
        "Keth",
        "The Faridun Docks",
        "Faridun",
        "The Crowbell",
        "Crowbell",
        "Ngakanu",
        "Incursion Hub",
        "IncursionHub",
        "G1 town",
        "G1_town",
        "G2 town",
        "G2_town",
        "G3 town",
        "G3_town",
        "G4 town",
        "G4_town",
    };

    public static bool IsTownOrHideout(string zoneName)
    {
        var displayName = ToDisplayName(zoneName);

        if (displayName.StartsWith("Hideout", StringComparison.OrdinalIgnoreCase))
            return true;

        return TownZones.Contains(zoneName) || TownZones.Contains(displayName);
    }

    public static string ToDisplayName(string zoneName)
    {
        if (string.IsNullOrWhiteSpace(zoneName))
            return zoneName;

        var trimmed = zoneName.Trim();
        return GeneratedAreaNames.TryGetValue(NormalizeAreaId(trimmed), out var displayName)
            ? displayName
            : trimmed;
    }

    public static bool NamesMatch(string first, string second)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
            return false;

        return string.Equals(first, second, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ToDisplayName(first), ToDisplayName(second), StringComparison.OrdinalIgnoreCase) ||
               string.Equals(NormalizeZoneName(ToDisplayName(first)), NormalizeZoneName(ToDisplayName(second)), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeAreaId(string zoneName)
    {
        Span<char> buffer = stackalloc char[zoneName.Length];
        var length = 0;

        foreach (var c in zoneName)
        {
            if (char.IsLetterOrDigit(c))
                buffer[length++] = char.ToUpperInvariant(c);
        }

        return new string(buffer[..length]);
    }

    private static string NormalizeZoneName(string zoneName)
    {
        var normalized = zoneName.Trim();
        return normalized.StartsWith("The ", StringComparison.OrdinalIgnoreCase)
            ? normalized[4..]
            : normalized;
    }
}
