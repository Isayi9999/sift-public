namespace Sift.Core.Models;

public record ExchangeRate
{
    public required string Have { get; init; }
    public required string Want { get; init; }

    public required double Rate { get; init; }

    public double? Volume { get; init; }

    public required string Source { get; init; }

    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}
