using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public record ValuableStashItem
{
    public required string ItemId { get; init; }
    public required string Name { get; init; }
    public required string TypeLine { get; init; }
    public required ItemRarity Rarity { get; init; }
    public int? ItemLevel { get; init; }
    public required string TabId { get; init; }
    public required string TabName { get; init; }
    public double ChaosValue { get; init; }
    public double? DivineValue { get; init; }
    public required string Source { get; init; }
    public required string Confidence { get; init; }
    public double? MinValue { get; init; }
    public double? MaxValue { get; init; }
    public string? Icon { get; init; }
    public DateTimeOffset ValuedAt { get; init; }
}

public interface IStashScanRepository
{
    Task<string?> GetItemHashAsync(string league, string tabId, CancellationToken ct = default);
    Task SaveItemHashAsync(string league, string tabId, string itemHash, CancellationToken ct = default);
    Task SaveValuableItemsAsync(string league, IReadOnlyList<ValuableStashItem> items, CancellationToken ct = default);
    Task<IReadOnlyList<ValuableStashItem>> GetValuableItemsAsync(string league, double minChaosValue, CancellationToken ct = default);
    Task ClearLeagueDataAsync(string league, CancellationToken ct = default);
    Task UpdateItemValueAsync(string league, string itemId, double chaosValue, double? divineValue, string source, string confidence, CancellationToken ct = default);
}
