using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IScannerPricingService
{
    IReadOnlyDictionary<string, ScannerPriceResult> Results { get; }
    string? CurrentlyPricingHash { get; }
    bool IsProcessing { get; }
    event Action? StateChanged;
    Task InitializeAsync();
    void OnItemCaptured();
    void RemoveResult(string hash);
    void ClearResults();
    Task ReloadSettingsAsync();
}

public record ScannerPriceResult
{
    public string Name { get; init; } = "";
    public string TypeLine { get; init; } = "";
    public ItemRarity Rarity { get; init; }
    public string? Icon { get; init; }
    public double ChaosValue { get; init; }
    public double ListingAmount { get; init; }
    public string ListingCurrency { get; init; } = "chaos";
    public string Confidence { get; init; } = "Low";
    public bool ThresholdLowered { get; init; }
    public int? LoweredThresholdPercent { get; init; }
    public string? SearchNote { get; init; }
    public string? TradeUrl { get; init; }
    public PriceCheckContext? Context { get; init; }
}
