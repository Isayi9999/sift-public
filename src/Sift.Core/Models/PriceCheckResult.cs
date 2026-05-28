namespace Sift.Core.Models;

public enum PriceConfidence { Low, Medium, High }

public record PriceCheckResult
{
    public ParsedItem? Item { get; init; }
    public TradeQuery? Query { get; init; }
    public IReadOnlyList<TradeListing> Listings { get; init; } = [];
    public IReadOnlyList<TradeListingGroup> Groups { get; init; } = [];
    public int TotalResultCount { get; init; }
    public string? TradeUrl { get; init; }
    public PriceEstimate? Estimate { get; init; }
    public string? Error { get; init; }
    public List<string> Warnings { get; init; } = [];
    public bool IsLoading { get; init; }
    public PriceConfidence Confidence { get; init; }

    public static PriceConfidence ComputeConfidence(int totalResults, IReadOnlyList<TradeListing> listings)
    {
        var volumeScore = totalResults switch
        {
            >= 50 => 2,
            >= 15 => 1,
            _ => 0
        };

        var freshnessScore = 1;
        if (listings.Count > 0)
        {
            var ages = listings
                .Select(l => l.Listed is not null && DateTimeOffset.TryParse(l.Listed, out var dt)
                    ? (DateTimeOffset.UtcNow - dt).TotalHours
                    : double.MaxValue)
                .OrderBy(h => h)
                .ToList();

            var medianAge = ages[ages.Count / 2];
            freshnessScore = medianAge switch
            {
                <= 24 => 2,
                <= 168 => 1,
                _ => 0
            };
        }
        else
        {
            freshnessScore = 0;
        }

        var total = volumeScore + freshnessScore;
        return total switch
        {
            >= 3 => PriceConfidence.High,
            >= 2 => PriceConfidence.Medium,
            _ => PriceConfidence.Low
        };
    }
}

public record TradeListingGroup(PriceAmount Price, int Count);

public record TradeListing
{
    public required string Id { get; init; }
    public required PriceAmount Price { get; init; }
    public string? AccountName { get; init; }
    public string? CharacterName { get; init; }
    public string? ItemName { get; init; }
    public string? IconUrl { get; init; }
    public string? Listed { get; init; }
}

public record PriceAmount(double Amount, string Currency);
