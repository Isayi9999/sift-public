using System.Text.Json.Serialization;

namespace Sift.API.Models;

public class PoeNinjaOverviewResponse
{
    [JsonPropertyName("core")]
    public PoeNinjaCore? Core { get; set; }

    [JsonPropertyName("lines")]
    public List<PoeNinjaOverviewLine>? Lines { get; set; }

    [JsonPropertyName("items")]
    public List<PoeNinjaOverviewItem>? Items { get; set; }
}

public class PoeNinjaCore
{
    [JsonPropertyName("items")]
    public List<PoeNinjaCoreItem>? Items { get; set; }

    [JsonPropertyName("rates")]
    public Dictionary<string, double>? Rates { get; set; }

    [JsonPropertyName("primary")]
    public string? Primary { get; set; }

    [JsonPropertyName("secondary")]
    public string? Secondary { get; set; }
}

public class PoeNinjaCoreItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("image")]
    public string? Image { get; set; }

    [JsonPropertyName("category")]
    public string? Category { get; set; }

    [JsonPropertyName("detailsId")]
    public string? DetailsId { get; set; }
}

public class PoeNinjaOverviewLine
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("primaryValue")]
    public double PrimaryValue { get; set; }

    [JsonPropertyName("volumePrimaryValue")]
    public double VolumePrimaryValue { get; set; }

    [JsonPropertyName("maxVolumeCurrency")]
    public string? MaxVolumeCurrency { get; set; }

    [JsonPropertyName("maxVolumeRate")]
    public double? MaxVolumeRate { get; set; }

    [JsonPropertyName("sparkline")]
    public PoeNinjaSparkline? Sparkline { get; set; }
}

public class PoeNinjaSparkline
{
    [JsonPropertyName("totalChange")]
    public double TotalChange { get; set; }

    [JsonPropertyName("data")]
    public List<double?>? Data { get; set; }
}

public class PoeNinjaOverviewItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("image")]
    public string? Image { get; set; }

    [JsonPropertyName("category")]
    public string? Category { get; set; }

    [JsonPropertyName("detailsId")]
    public string? DetailsId { get; set; }
}

public class PoeNinjaIndexState
{
    [JsonPropertyName("economyLeagues")]
    public List<PoeNinjaLeague>? EconomyLeagues { get; set; }

    [JsonPropertyName("oldEconomyLeagues")]
    public List<PoeNinjaLeague>? OldEconomyLeagues { get; set; }
}

public class PoeNinjaLeague
{
    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("indexed")]
    public bool Indexed { get; set; }
}

public class PoeNinjaDetailsResponse
{
    [JsonPropertyName("item")]
    public PoeNinjaOverviewItem? Item { get; set; }

    [JsonPropertyName("pairs")]
    public List<PoeNinjaExchangePair>? Pairs { get; set; }

    [JsonPropertyName("core")]
    public PoeNinjaCore? Core { get; set; }
}

public class PoeNinjaExchangePair
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("rate")]
    public double? Rate { get; set; }

    [JsonPropertyName("volumePrimaryValue")]
    public double VolumePrimaryValue { get; set; }

    [JsonPropertyName("history")]
    public List<PoeNinjaExchangeHistoryPoint>? History { get; set; }
}

public class PoeNinjaExchangeHistoryPoint
{
    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }

    [JsonPropertyName("rate")]
    public double? Rate { get; set; }

    [JsonPropertyName("volumePrimaryValue")]
    public double VolumePrimaryValue { get; set; }
}
