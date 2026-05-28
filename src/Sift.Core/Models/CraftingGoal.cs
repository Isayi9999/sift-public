namespace Sift.Core.Models;

public class CraftingGoal
{
    public List<GoalMod> DesiredMods { get; set; } = [];

    public List<GoalMod> OptionalPool { get; set; } = [];

    public bool AllowAdditionalMods { get; set; } = true;

    public CraftingOptimization Optimization { get; set; } = CraftingOptimization.Probability;
}

public enum CraftingOptimization
{
    Cost,

    Probability,
}

public record GoalMod
{
    public required string ModGroup { get; init; }

    public string? ExclusionGroup { get; init; }

    public string Family => ExclusionGroup ?? ModGroup;

    public string? DisplayText { get; init; }

    public ModSlotType? SlotType { get; init; }

    public int? MinTier { get; init; }

    public int? MinStatValue { get; init; }
}
