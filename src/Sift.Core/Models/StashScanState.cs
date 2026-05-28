using Sift.Core.Interfaces;

namespace Sift.Core.Models;

public enum ScanStatus
{
    Idle,
    Scanning,
    Paused,
    Completed,
    Error
}

public record StashScanProgress
{
    public ScanStatus Status { get; init; } = ScanStatus.Idle;
    public int TotalTabs { get; init; }
    public int ScannedTabs { get; init; }
    public int TotalItems { get; init; }
    public int ValuedItems { get; init; }
    public double EstimatedTotalValue { get; init; }
    public string? CurrentTabName { get; init; }
    public string? ErrorMessage { get; init; }
    public IReadOnlyList<ValuableStashItem> Items { get; init; } = [];
}
