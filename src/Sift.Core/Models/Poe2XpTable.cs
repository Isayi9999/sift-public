namespace Sift.Core.Models;

public static class Poe2XpTable
{
    private static readonly long[] XpPerLevel =
    [
        0,              // level 1
        525,            // level 2
        1760,           // level 3
        3781,           // level 4
        7184,           // level 5
        12186,          // level 6
        19324,          // level 7
        29377,          // level 8
        43181,          // level 9
        61693,          // level 10
        85990,          // level 11
        117506,         // level 12
        157384,         // level 13
        207736,         // level 14
        269997,         // level 15
        346462,         // level 16
        439268,         // level 17
        551295,         // level 18
        685171,         // level 19
        843709,         // level 20
        1030734,        // level 21
        1249629,        // level 22
        1504995,        // level 23
        1800847,        // level 24
        2142652,        // level 25
        2535122,        // level 26
        2984677,        // level 27
        3496798,        // level 28
        4080655,        // level 29
        4742836,        // level 30
        5490247,        // level 31
        6334393,        // level 32
        7283446,        // level 33
        8348398,        // level 34
        9541110,        // level 35
        10874351,       // level 36
        12361842,       // level 37
        14018289,       // level 38
        15859432,       // level 39
        17905634,       // level 40
        20171471,       // level 41
        22679999,       // level 42
        25456123,       // level 43
        28517857,       // level 44
        31897771,       // level 45
        35621447,       // level 46
        39721017,       // level 47
        44225461,       // level 48
        49176560,       // level 49
        54607467,       // level 50
        60565335,       // level 51
        67094245,       // level 52
        74247659,       // level 53
        82075627,       // level 54
        90631041,       // level 55
        99984974,       // level 56
        110197515,      // level 57
        121340161,      // level 58
        133497202,      // level 59
        146749362,      // level 60
        161191120,      // level 61
        176922628,      // level 62
        194049893,      // level 63
        212684946,      // level 64
        232956711,      // level 65
        255001620,      // level 66
        278952403,      // level 67
        304972236,      // level 68
        333233648,      // level 69
        363906163,      // level 70
        397194041,      // level 71
        433312945,      // level 72
        472476370,      // level 73
        514937180,      // level 74
        560961898,      // level 75
        610815862,      // level 76
        664824416,      // level 77
        723298169,      // level 78
        786612664,      // level 79
        855129128,      // level 80
        929261318,      // level 81
        1009443795,     // level 82
        1096169525,     // level 83
        1189918242,     // level 84
        1291270350,     // level 85
        1400795257,     // level 86
        1519130326,     // level 87
        1646943474,     // level 88
        1784977296,     // level 89
        1934009687,     // level 90
        2094900291,     // level 91
        2268549086,     // level 92
        2455921256,     // level 93
        2658074992,     // level 94
        2876116901,     // level 95
        3111280300,     // level 96
        3364828162,     // level 97
        3638186694,     // level 98
        3932818530,     // level 99
        4250334444,     // level 100
    ];

    public static long GetXpForLevel(int level)
    {
        if (level < 1 || level > XpPerLevel.Length)
            return 0;
        return XpPerLevel[level - 1];
    }

    public static long GetXpToNextLevel(int level)
    {
        if (level < 1 || level >= XpPerLevel.Length)
            return 0;
        return XpPerLevel[level] - XpPerLevel[level - 1];
    }

    public static double GetPercentToNextLevel(int level, long currentXp)
    {
        if (level < 1 || level >= XpPerLevel.Length)
            return 0;

        var currentLevelXp = XpPerLevel[level - 1];
        var nextLevelXp = XpPerLevel[level];
        var xpInLevel = nextLevelXp - currentLevelXp;

        if (xpInLevel <= 0) return 0;

        var progress = currentXp - currentLevelXp;
        return Math.Clamp((double)progress / xpInLevel * 100, 0, 100);
    }

    /// <summary>
    /// XP penalty multiplier based on level difference between player and monsters.
    /// Returns a value between 0 and 1, where 1 = no penalty.
    /// Formula: PoE-style safe zone + power curve.
    /// </summary>
    public static double GetXpPenaltyMultiplier(int playerLevel, int areaLevel)
    {
        var effectiveLevel = Math.Max(playerLevel, 68);
        var safeZone = effectiveLevel / 16 + 3;
        var delta = Math.Abs(areaLevel - playerLevel);

        if (delta <= safeZone)
            return 1.0;

        // Penalty curve: (safeZone + 1)^2.5 / (delta + 1)^2.5
        var numerator = Math.Pow(safeZone + 1, 2.5);
        var denominator = Math.Pow(delta + 1, 2.5);
        return Math.Clamp(numerator / denominator, 0.01, 1.0);

    }

    /// <summary>
    /// Normalize XP/hr by dividing out the penalty, giving "penalty-free" map quality.
    /// </summary>
    public static double NormalizeXpPerHour(double rawXpPerHour, int playerLevel, int areaLevel)
    {
        var multiplier = GetXpPenaltyMultiplier(playerLevel, areaLevel);
        return rawXpPerHour / multiplier;
    }
}
