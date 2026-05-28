using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICraftingRecipePlanner
{
    CraftingPlan PlanRecipes(CraftableItem item, CraftingGoal goal, CancellationToken ct = default);

    CraftingRecipe PlanRecipe(CraftableItem item, CraftingGoal goal, CancellationToken ct = default);

    SideAnalysis AnalyzeSides(CraftableItem item, CraftingGoal goal);

    StartingPointEvaluation EvaluateStartingPoint(CraftableItem item, CraftingGoal goal, string? league = null);
}
