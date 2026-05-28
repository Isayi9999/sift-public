namespace Sift.Core.Models;

public class CraftingPlan
{
    public List<CraftingRecipe> Recipes { get; set; } = [];

    public int RecommendedIndex { get; set; }

    public CraftingRecipe? Recommended => Recipes.Count > RecommendedIndex
        ? Recipes[RecommendedIndex] : null;
}

public class CraftingRecipe
{
    public List<RecipeStep> Steps { get; set; } = [];
    public decimal EstimatedTotalCostChaos { get; set; }
    public decimal RiskAdjustedTotalCostChaos { get; set; }
    public decimal MedianTotalCostChaos { get; set; }
    public decimal P25TotalCostChaos { get; set; }
    public decimal P75TotalCostChaos { get; set; }
    public decimal P90TotalCostChaos { get; set; }
    public double OverallSurvivalRate { get; set; } = 1.0;
    public string Summary { get; set; } = "";

    public string StrategyLabel { get; set; } = "";

    public string StrategySignature { get; set; } = "";

    public bool IsRecommended { get; set; }

    public List<string> MissingPrices { get; set; } = [];

    public List<string> ValidationWarnings { get; set; } = [];
}

public class RecipeStep
{
    public int Order { get; set; }
    public required string Action { get; set; }
    public required string Goal { get; set; }
    public string? OmenName { get; set; }
    public string Mechanic { get; set; } = "";
    public decimal EstimatedCostChaos { get; set; }
    public decimal RiskAdjustedCostChaos { get; set; }
    public decimal P25CostChaos { get; set; }
    public decimal P50CostChaos { get; set; }
    public decimal P75CostChaos { get; set; }
    public decimal P90CostChaos { get; set; }
    public double SuccessProbability { get; set; }
    public int ExpectedAttempts { get; set; }
    public bool IsConditional { get; set; }
    public string? FailureAction { get; set; }
    public RecipeStepType Type { get; set; }
    public ModSlotType? TargetSlotType { get; set; }
    public StepRiskType RiskType { get; set; } = StepRiskType.Soft;

    public double SurvivalProbability { get; set; } = 1.0;

    public int CheckpointSegment { get; set; }

    public decimal? RestartCostChaos { get; set; }

    public decimal? RecoveryCostChaos { get; set; }

    public bool IsBrick { get; set; }

    public decimal CurrencyPricePerUse { get; set; }

    public decimal OmenPricePerUse { get; set; }

    public CraftingPhase Phase { get; set; } = CraftingPhase.BuildPrimary;
}

public enum StepRiskType
{
    Soft,

    Hard,

    HardWithRecovery,
}

public enum CraftingPhase
{
    BuildPrimary,
    DescrateBlocker,
    Fracture,
    BuildSecondary,
    FillOptional,
    Cleanup,
}

public enum RecipeStepType
{
    SpamUntilHit,
    AugmentSlot,
    Augment,
    Fracture,
    AnnulUnwanted,
    OmenAnnul,
    DesecrateCycle,
    DesecratBlocker,
    Regal,
    Transmute,
    FillRemaining,
    Essence,
    ErasureSpam,
    DesecrateDismiss,
    WhittlingCleanup,
    WhittlingRecovery,
    AnnulDown,
    ChaosSlam,
    DesecrateCycleRecovery,
    BaseRecovery,
}
