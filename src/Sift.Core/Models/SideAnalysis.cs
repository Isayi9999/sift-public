namespace Sift.Core.Models;

public class SideAnalysis
{
    public required ModSlotType RecommendedFirstSide { get; init; }

    public decimal PrefixTotalCost { get; init; }

    public decimal SuffixTotalCost { get; init; }

    public required IReadOnlyList<ModCostEstimate> ModCosts { get; init; }

    public string Summary => $"Lock {RecommendedFirstSide.ToString().ToLower()}es first " +
        $"(prefix cost: {PrefixTotalCost:F0}c, suffix cost: {SuffixTotalCost:F0}c)";
}

public record ModCostEstimate
{
    public required GoalMod Mod { get; init; }

    public required ModSlotType Side { get; init; }

    public decimal CheapestCost { get; init; }

    public string? AcquisitionMethod { get; init; }

    public bool IsEssenceShortcut { get; init; }
}
