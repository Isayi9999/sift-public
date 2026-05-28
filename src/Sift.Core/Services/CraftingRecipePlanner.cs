using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Trading;

namespace Sift.Core.Services;

public class CraftingRecipePlanner : ICraftingRecipePlanner
{
    private readonly ICraftingEngine _engine;
    private readonly ICraftingDataService _data;
    private readonly IStatDataService? _statData;
    private CraftingOptimization _optimization;
    private bool _forceEssence;
    private bool _suppressOptionalDesecrate;
    private HashSet<string> _missingPrices = [];

    public CraftingRecipePlanner(ICraftingEngine engine, ICraftingDataService data, IStatDataService? statData = null)
    {
        _engine = engine;
        _data = data;
        _statData = statData;
    }

    public CraftingPlan PlanRecipes(CraftableItem item, CraftingGoal goal, CancellationToken ct = default)
    {
        _optimization = goal.Optimization;
        _missingPrices = [];
        var missingMods = goal.DesiredMods.Where(g => !ItemHasMod(item, g)).ToList();
        if (missingMods.Count == 0 && goal.OptionalPool.Count == 0)
        {
            var empty = new CraftingRecipe
            {
                Summary = "Item already meets all goals.",
                StrategyLabel = "Complete",
                StrategySignature = "complete",
                IsRecommended = true,
            };
            return new CraftingPlan { Recipes = [empty] };
        }

        if (missingMods.Count == 0 && goal.OptionalPool.Count > 0)
        {
            var recipe = PlanRecipeCore(item, goal, ct,
                forcePrimarySide: ModSlotType.Prefix, forceFracture: false,
                forceChaosSlam: false);
            recipe.IsRecommended = true;
            return new CraftingPlan { Recipes = [recipe] };
        }

        bool hasEssenceOption = missingMods.Any(m => HasUsableEssenceShortcut(item, m));

        var recipes = new List<CraftingRecipe>();
        decimal bestCost = decimal.MaxValue;
        const decimal PruneFactor = 3m;

        foreach (var candidate in EnumerateStrategyCandidates(hasEssenceOption))
        {
            if (ct.IsCancellationRequested) break;

            var recipe = PlanRecipeCore(item, goal, ct,
                forcePrimarySide: candidate.PrimarySide,
                forceFracture: candidate.ForceFracture,
                forceChaosSlam: candidate.ForceChaosSlam,
                forceEssence: candidate.ForceEssence,
                suppressOptionalDesecrate: candidate.SuppressOptionalDesecrate);

            ValidateRecipeCompletion(item, goal, recipe);

            var canPrune = !candidate.ForceChaosSlam &&
                candidate.ForceFracture != true &&
                !candidate.ForceEssence;
            if (canPrune && bestCost < decimal.MaxValue && recipe.RiskAdjustedTotalCostChaos > bestCost * PruneFactor)
                continue;

            recipes.Add(recipe);
            if (recipe.RiskAdjustedTotalCostChaos < bestCost)
                bestCost = recipe.RiskAdjustedTotalCostChaos;
        }

        if (recipes.Count == 0 && !ct.IsCancellationRequested)
        {
            var fallback = PlanRecipeCore(item, goal, ct);
            ValidateRecipeCompletion(item, goal, fallback);
            recipes.Add(fallback);
        }

        recipes = recipes
            .GroupBy(GenerateStrategySignature)
            .Select(g => g.OrderBy(r => r.RiskAdjustedTotalCostChaos).First())
            .OrderBy(r => r.RiskAdjustedTotalCostChaos)
            .Take(MaxRecipes)
            .ToList();
        DisambiguateStrategyLabels(recipes);

        var missingPriceList = _missingPrices.OrderBy(n => n).ToList();
        if (recipes.Count > 0)
        {
            recipes[0].IsRecommended = true;
            foreach (var r in recipes)
                r.MissingPrices = missingPriceList;
        }

        return new CraftingPlan { Recipes = recipes, RecommendedIndex = 0 };
    }

    private const int MaxRecipes = 10;

    private sealed record StrategyCandidate(
        ModSlotType PrimarySide,
        bool? ForceFracture,
        bool ForceChaosSlam = false,
        bool ForceEssence = false,
        bool SuppressOptionalDesecrate = false);

    private static IEnumerable<StrategyCandidate> EnumerateStrategyCandidates(bool hasEssenceOption)
    {
        foreach (var side in new[] { ModSlotType.Prefix, ModSlotType.Suffix })
        {
            yield return new StrategyCandidate(side, ForceFracture: false);
            yield return new StrategyCandidate(side, ForceFracture: false, SuppressOptionalDesecrate: true);

            yield return new StrategyCandidate(side, ForceFracture: true);
            yield return new StrategyCandidate(side, ForceFracture: true, SuppressOptionalDesecrate: true);
            yield return new StrategyCandidate(side, ForceFracture: true, ForceChaosSlam: true);

            if (!hasEssenceOption) continue;

            yield return new StrategyCandidate(side, ForceFracture: false, ForceEssence: true);
            yield return new StrategyCandidate(side, ForceFracture: true, ForceEssence: true);
            yield return new StrategyCandidate(side, ForceFracture: true, ForceChaosSlam: true, ForceEssence: true);
        }
    }

    private static string GenerateStrategySignature(CraftingRecipe recipe)
        => string.IsNullOrWhiteSpace(recipe.StrategySignature)
            ? recipe.StrategyLabel
            : recipe.StrategySignature;

    private static string BuildStrategySignature(string label, ModSlotType primarySide, IEnumerable<RecipeStep> steps)
    {
        var stepSignature = string.Join("|", steps
            .OrderBy(s => s.Order)
            .Select(s => string.Join(":",
                s.Type,
                s.TargetSlotType?.ToString() ?? "",
                NormalizeSignaturePart(s.Action),
                NormalizeSignaturePart(s.OmenName ?? ""),
                NormalizeSignaturePart(s.Goal))));

        return $"{label}|primary:{primarySide}|{stepSignature}";
    }

    private static string NormalizeSignaturePart(string value) =>
        value.Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();

    private static void DisambiguateStrategyLabels(List<CraftingRecipe> recipes)
    {
        foreach (var group in recipes.GroupBy(r => r.StrategyLabel).Where(g => g.Count() > 1))
        {
            int index = 1;
            foreach (var recipe in group)
            {
                recipe.StrategyLabel = $"{recipe.StrategyLabel} Variant {index++}";
            }
        }
    }

    private static bool StepUsesEssence(RecipeStep step) =>
        step.Type == RecipeStepType.Essence ||
        (step.Type == RecipeStepType.Regal &&
         step.Action.Contains("Essence", StringComparison.OrdinalIgnoreCase));

    private static bool ConsumesCraftedModifierSlot(RecipeStep step) => StepUsesEssence(step);

    private static bool HasCraftedModifierSlotConsumed(CraftableItem item, IEnumerable<RecipeStep> steps) =>
        item.HasCraftedModifier || steps.Any(ConsumesCraftedModifierSlot);

    private static bool IsCraftedModifierSlotAvailable(CraftableItem item, IEnumerable<RecipeStep> steps) =>
        !HasCraftedModifierSlotConsumed(item, steps);

    private static bool IsUnrevealedFractureBlocker(RecipeStep step) =>
        step.Type == RecipeStepType.DesecratBlocker &&
        step.Goal.Contains("unrevealed", StringComparison.OrdinalIgnoreCase) &&
        step.Goal.Contains("fracture", StringComparison.OrdinalIgnoreCase);

    private static bool IsEssenceApplicableToItem(EssenceDefinition essence, CraftableItem item) =>
        essence.ApplicableItemClasses.Count == 0 ||
        essence.ApplicableItemClasses.Any(c => c.Equals(item.ItemClass, StringComparison.OrdinalIgnoreCase));

    private bool HasUsableEssenceShortcut(CraftableItem item, GoalMod mod)
    {
        if (item.HasCraftedModifier) return false;

        return _data.FindEssenceForMod(mod.ModGroup, item.ItemClass)
            .Any(e => (e.IsTargetedChaos || e.Tier == EssenceTier.Greater) &&
                      IsEssenceApplicableToItem(e, item) &&
                      EssenceCanSatisfyGoal(item, mod, e));
    }

    private EssenceDefinition? GetCheapestGreaterEssence(CraftableItem item, GoalMod mod)
    {
        return _data.FindEssenceForMod(mod.ModGroup, item.ItemClass)
            .Where(e => e.Tier == EssenceTier.Greater)
            .Where(e => IsEssenceApplicableToItem(e, item))
            .Where(e => EssenceCanSatisfyGoal(item, mod, e))
            .OrderBy(e => GetPrice(e.Name))
            .FirstOrDefault();
    }

    private GoalMod? SelectGreaterEssenceRegalGoal(CraftableItem item, IEnumerable<GoalMod> candidates, bool force)
    {
        var ranked = new List<(decimal Savings, decimal RollCost, GoalMod Mod)>();

        foreach (var mod in candidates.DistinctBy(m => m.ModGroup))
        {
            var essence = GetCheapestGreaterEssence(item, mod);
            if (essence is null) continue;

            var essenceCost = GetPrice(essence.Name);
            var rollCost = EstimateBestEarlyRollCost(item, mod);
            if (!force && essenceCost >= rollCost) continue;

            ranked.Add((rollCost - essenceCost, rollCost, mod));
        }

        return ranked.Count == 0
            ? null
            : ranked
                .OrderByDescending(x => x.Savings)
                .ThenByDescending(x => x.RollCost)
                .First()
                .Mod;
    }

    private decimal EstimateBestEarlyRollCost(CraftableItem item, GoalMod mod)
    {
        var (_, transProb, transCost) = SelectBestTier(item, mod, CurrencyMechanic.Transmutation);
        var (_, regalProb, regalCost) = SelectBestTier(item, mod, CurrencyMechanic.Regal);

        var best = decimal.MaxValue;
        if (transProb > 0) best = Math.Min(best, transCost);
        if (regalProb > 0) best = Math.Min(best, regalCost);

        return best == decimal.MaxValue ? GetPrice("Regal Orb") * 999 : best;
    }

    private bool EssenceCanSatisfyGoal(CraftableItem item, GoalMod mod, EssenceDefinition essence)
    {
        if (!mod.MinTier.HasValue && !mod.MinStatValue.HasValue)
            return true;

        var (_, essenceText) = essence.GetModForItemClass(item.ItemClass);
        var slotType = mod.SlotType ?? InferSlotType(item, mod);
        var matchingTiers = _data.GetEligibleMods(item, slotType)
            .Where(m => m.Group.Equals(mod.ModGroup, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matchingTiers.Count == 0)
            return true;

        var acceptable = matchingTiers.Where(m =>
            (!mod.MinTier.HasValue || m.Tier <= mod.MinTier.Value) &&
            (!mod.MinStatValue.HasValue || m.Stats.Any(s => s.Max >= mod.MinStatValue.Value))).ToList();

        if (acceptable.Count == 0)
            return false;

        var essenceRange = ExtractFirstIntegerRange(essenceText);
        if (essenceRange is null)
            return true;

        var exactTier = matchingTiers.FirstOrDefault(m =>
            m.Stats.Any(s => s.Min == essenceRange.Value.Min && s.Max == essenceRange.Value.Max));

        return exactTier is null || acceptable.Any(m => m.ModId == exactTier.ModId);
    }

    private static (int Min, int Max)? ExtractFirstIntegerRange(string text)
    {
        var open = text.IndexOf('(');
        if (open < 0) return null;
        var close = text.IndexOf(')', open + 1);
        if (close <= open) return null;

        var range = text.Substring(open + 1, close - open - 1);
        var dash = range.IndexOf('-');
        if (dash < 0) return null;

        return int.TryParse(range[..dash], out var min) &&
               int.TryParse(range[(dash + 1)..], out var max)
            ? (min, max)
            : null;
    }

    private static IEnumerable<RecipeStep> CombineSteps(IEnumerable<RecipeStep>? priorSteps, IEnumerable<RecipeStep> currentSteps) =>
        priorSteps is null ? currentSteps : priorSteps.Concat(currentSteps);

    private static void MarkGoalsAcquiredFromSteps(IEnumerable<GoalMod> goals, IEnumerable<RecipeStep> steps,
        HashSet<string> acquiredSoFar)
    {
        var stepList = steps.ToList();
        foreach (var goal in goals)
        {
            var goalText = goal.DisplayText ?? goal.ModGroup;
            if (stepList.Any(step => GoalTextContains(step.Goal, goalText) ||
                                     GoalTextContains(step.Goal, goal.ModGroup)))
                acquiredSoFar.Add(goal.ModGroup);
        }
    }

    private bool ValidateRecipeCompletion(CraftableItem item, CraftingGoal goal, CraftingRecipe recipe)
    {
        if (goal.DesiredMods.Count == 0)
            return true;

        var acquired = ReplayAcquiredGoals(item, goal, recipe.Steps);
        var missing = goal.DesiredMods
            .Where(g => !acquired.Contains(g.ModGroup))
            .Select(g => g.DisplayText ?? g.ModGroup)
            .ToList();

        if (missing.Count == 0)
            return true;

        recipe.ValidationWarnings.Add($"Recipe does not prove final goal coverage: {string.Join(", ", missing)}.");
        return false;
    }

    private HashSet<string> ReplayAcquiredGoals(CraftableItem item, CraftingGoal goal, IEnumerable<RecipeStep> steps)
    {
        var acquired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var desired in goal.DesiredMods)
        {
            if (ItemHasMod(item, desired))
                acquired.Add(desired.ModGroup);
        }

        var fractured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var step in steps.OrderBy(s => s.Order))
        {
            var matchedGoals = goal.DesiredMods
                .Where(g => StepMentionsGoal(step, g))
                .ToList();

            switch (step.Type)
            {
                case RecipeStepType.Fracture:
                    var fracturedGoal = matchedGoals.FirstOrDefault(g => acquired.Contains(g.ModGroup))
                        ?? matchedGoals.FirstOrDefault();
                    if (fracturedGoal is not null)
                    {
                        fractured.Add(fracturedGoal.ModGroup);
                        acquired.Add(fracturedGoal.ModGroup);
                    }
                    break;

                case RecipeStepType.AnnulDown:
                    acquired.RemoveWhere(g => !fractured.Contains(g));
                    break;

                case RecipeStepType.ErasureSpam:
                    var erasedSide = step.TargetSlotType ?? matchedGoals
                        .Select(g => g.SlotType ?? InferSlotType(item, g))
                        .FirstOrDefault();
                    RemoveNonFracturedGoalsOnSide(item, goal, acquired, fractured, erasedSide);
                    foreach (var matched in matchedGoals)
                        acquired.Add(matched.ModGroup);
                    break;

                case RecipeStepType.Transmute:
                case RecipeStepType.Augment:
                case RecipeStepType.Regal:
                case RecipeStepType.AugmentSlot:
                case RecipeStepType.DesecrateCycle:
                case RecipeStepType.Essence:
                case RecipeStepType.SpamUntilHit:
                case RecipeStepType.ChaosSlam:
                    foreach (var matched in matchedGoals)
                        acquired.Add(matched.ModGroup);
                    break;
            }
        }

        return acquired;
    }

    private void RemoveNonFracturedGoalsOnSide(CraftableItem item, CraftingGoal goal,
        HashSet<string> acquired, HashSet<string> fractured, ModSlotType side)
    {
        foreach (var modGroup in goal.DesiredMods
                     .Where(g => (g.SlotType ?? InferSlotType(item, g)) == side)
                     .Select(g => g.ModGroup)
                     .ToList())
        {
            if (!fractured.Contains(modGroup))
                acquired.Remove(modGroup);
        }
    }

    private static bool StepMentionsGoal(RecipeStep step, GoalMod goal)
    {
        var label = goal.DisplayText ?? goal.ModGroup;
        return GoalTextContains(step.Goal, label) || GoalTextContains(step.Goal, goal.ModGroup);
    }

    private static bool GoalTextContains(string text, string label)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(label))
            return false;

        var index = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
        while (index >= 0)
        {
            var beforeOk = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var afterIndex = index + label.Length;
            var afterOk = afterIndex >= text.Length || !char.IsLetterOrDigit(text[afterIndex]);
            if (beforeOk && afterOk)
                return true;

            index = text.IndexOf(label, index + 1, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    public CraftingRecipe PlanRecipe(CraftableItem item, CraftingGoal goal, CancellationToken ct = default)
    {
        _optimization = goal.Optimization;
        _missingPrices = [];
        var recipe = PlanRecipeCore(item, goal, ct);
        ValidateRecipeCompletion(item, goal, recipe);
        recipe.MissingPrices = _missingPrices.OrderBy(n => n).ToList();
        return recipe;
    }

    private CraftingRecipe PlanRecipeCore(CraftableItem item, CraftingGoal goal, CancellationToken ct = default,
        ModSlotType? forcePrimarySide = null, bool? forceFracture = null, bool forceChaosSlam = false,
        bool forceEssence = false, bool suppressOptionalDesecrate = false)
    {
        _forceEssence = forceEssence;
        _suppressOptionalDesecrate = suppressOptionalDesecrate;
        var recipe = new CraftingRecipe();
        var steps = new List<RecipeStep>();
        int order = 1;

        var missingMods = goal.DesiredMods
            .Where(g => !ItemHasMod(item, g))
            .ToList();

        if (missingMods.Count == 0 && goal.OptionalPool.Count == 0)
        {
            recipe.Summary = "Item already meets all goals.";
            return recipe;
        }

        if (missingMods.Count == 0 && goal.OptionalPool.Count > 0)
        {
            int poolOrder = 1;
            var poolSteps = PlanOptionalPoolSlots(item, goal, goal.DesiredMods,
                new HashSet<string>(goal.DesiredMods.Select(m => m.ModGroup)),
                [], ref poolOrder);
            foreach (var s in poolSteps)
            {
                s.Phase = CraftingPhase.FillOptional;
                s.RiskAdjustedCostChaos = s.EstimatedCostChaos;
                CalculateStepPercentiles(s);
            }
            steps.AddRange(poolSteps);
            recipe.Steps = steps;
            recipe.EstimatedTotalCostChaos = steps.Sum(s => s.EstimatedCostChaos);
            recipe.RiskAdjustedTotalCostChaos = steps.Sum(s => s.RiskAdjustedCostChaos);
            recipe.OverallSurvivalRate = 1.0;
            recipe.MissingPrices = _missingPrices.OrderBy(n => n).ToList();
            var poolNames = goal.OptionalPool.Select(g => g.DisplayText ?? g.ModGroup).ToList();
            recipe.Summary = $"{steps.Count}-step recipe filling optional pool slots ({string.Join(", ", poolNames.Take(3))}). " +
                             $"Estimated cost: {steps.Sum(s => s.EstimatedCostChaos):F0}c.";
            recipe.StrategyLabel = "Pool-only";
            recipe.StrategySignature = BuildStrategySignature(recipe.StrategyLabel, ModSlotType.Prefix, steps);
            var dist = SimulateRecipeCost(steps);
            recipe.P25TotalCostChaos = dist.P25;
            recipe.MedianTotalCostChaos = dist.P50;
            recipe.P75TotalCostChaos = dist.P75;
            recipe.P90TotalCostChaos = dist.P90;
            return recipe;
        }

        var orderedMods = OrderByDifficulty(item, missingMods);

        var sideAnalysis = AnalyzeSides(item, goal);
        var primarySide = forcePrimarySide ?? sideAnalysis.RecommendedFirstSide;

        var acquiredSoFar = new HashSet<string>();
        {
            var useSingleFractureSetup = forceFracture == true && forceChaosSlam;
            decimal cumulativeInvestment;
            var startingSteps = useSingleFractureSetup
                ? PlanSingleTargetFractureSetup(item, orderedMods, primarySide, ref order,
                    out cumulativeInvestment)
                : PlanStartingPath(item, orderedMods, primarySide, ref order,
                    out cumulativeInvestment, avoidSecondaryGoalTargets: forceChaosSlam);
            steps.AddRange(startingSteps);

            foreach (var step in startingSteps)
            {
                var targeted = orderedMods.FirstOrDefault(m =>
                    step.Goal.Contains(m.DisplayText ?? m.ModGroup, StringComparison.OrdinalIgnoreCase));
                if (targeted is not null)
                    acquiredSoFar.Add(targeted.ModGroup);
            }
        }

        bool desecrateUsed = item.HasDesecrateMod;
        bool blockerInPlace = false;
        GoalMod? deferredToRedesecrate = null;
        if (!forceChaosSlam)
        {
            var primaryStepCount = steps.Count(s =>
                IsTargetingPrefix(s, orderedMods) == (primarySide == ModSlotType.Prefix));
            int maxPrimarySlots = primarySide == ModSlotType.Prefix ? item.MaxPrefixes : item.MaxSuffixes;

            var remainingPrimaryGoals = orderedMods
                .Count(m => !acquiredSoFar.Contains(m.ModGroup) &&
                            (m.SlotType ?? InferSlotType(item, m)) == primarySide);

            if (primaryStepCount >= 2 && primaryStepCount + remainingPrimaryGoals < maxPrimarySlots)
            {
                var blockerStep = PlanDesecratBlocker(item, primarySide, goal, ref order,
                    acquiredSoFar: acquiredSoFar);
                if (blockerStep is not null)
                {
                    if (forceFracture != false)
                        blockerStep.Phase = CraftingPhase.DescrateBlocker;
                    steps.Add(blockerStep);
                    desecrateUsed = true;
                    blockerInPlace = true;
                }
            }
            else if (primaryStepCount >= 2 && remainingPrimaryGoals > 0)
            {
                var candidateGoals = orderedMods
                    .Where(m => !acquiredSoFar.Contains(m.ModGroup) &&
                                (m.SlotType ?? InferSlotType(item, m)) == primarySide &&
                                !IsLichExclusiveMod(item, m, primarySide))
                    .ToList();

                if (candidateGoals.Count > 0)
                {
                    var tentativeOrder = order;
                    var tentativeBlocker = PlanDesecratBlocker(item, primarySide, goal, ref tentativeOrder,
                        acquiredSoFar: acquiredSoFar);

                    if (tentativeBlocker is not null)
                    {
                        var blockerCost = tentativeBlocker.EstimatedCostChaos;
                        var dismissCost = GetPrice("Omen of Light");

                        GoalMod? bestCandidate = null;
                        decimal bestSavings = 0;

                        foreach (var candidate in candidateGoals)
                        {
                            var (_, exaltProb, routeACost) = SelectBestTier(item, candidate, CurrencyMechanic.Exalted);
                            if (HasPendingLichExclusiveGoal(item, goal, acquiredSoFar, candidate.ModGroup))
                                continue;

                            var desOrder = 1;
                            var desSteps = PlanDesecrateCycle(item, candidate, primarySide, ref desOrder,
                                exaltCostThreshold: null);
                            var redesecrateCost = desSteps?[0].EstimatedCostChaos ?? decimal.MaxValue;
                            var routeBCost = blockerCost + dismissCost + redesecrateCost;

                            var savings = routeACost - routeBCost;
                            if (savings > bestSavings)
                            {
                                bestSavings = savings;
                                bestCandidate = candidate;
                            }
                        }

                        if (bestCandidate is not null)
                        {
                            var blockerStep = PlanDesecratBlocker(item, primarySide, goal, ref order,
                                acquiredSoFar: acquiredSoFar);
                            if (blockerStep is not null)
                            {
                                var deferName = bestCandidate.DisplayText ?? bestCandidate.ModGroup;
                                blockerStep.Mechanic += $"\n→ Temporary: will dismiss for {deferName} via desecrate";
                                if (forceFracture != false)
                                    blockerStep.Phase = CraftingPhase.DescrateBlocker;
                                steps.Add(blockerStep);
                                desecrateUsed = true;
                                blockerInPlace = true;
                                deferredToRedesecrate = bestCandidate;
                            }
                        }
                    }
                }
            }
        }

        bool deferredDesecratePlaced = false;

        if (forceFracture == false)
        {
            var allRemainingMods = orderedMods
                .Where(m => !acquiredSoFar.Contains(m.ModGroup))
                .ToList();

            var essenceMods = allRemainingMods
                .Where(m => IsEssenceExclusiveMod(item, m, m.SlotType ?? InferSlotType(item, m)))
                .ToList();
            var nonEssenceMods = allRemainingMods
                .Where(m => !IsEssenceExclusiveMod(item, m, m.SlotType ?? InferSlotType(item, m)))
                .OrderByDescending(m => GetGoalModLevel(item, m))
                .ToList();
            var unifiedMods = essenceMods.Concat(nonEssenceMods).ToList();

            foreach (var mod in unifiedMods)
            {
                if (ct.IsCancellationRequested) break;
                if (deferredToRedesecrate is not null && mod.ModGroup == deferredToRedesecrate.ModGroup)
                    continue;
                var slotType = mod.SlotType ?? InferSlotType(item, mod);
                var (projP, projS) = ProjectSlotOccupancy(item, steps, orderedMods);
                bool oppSideFull = slotType == ModSlotType.Prefix
                    ? projS >= item.MaxSuffixes
                    : projP >= item.MaxPrefixes;

                if (slotType != primarySide)
                {
                    var orderBackup = order;
                    var desecrateBackup = desecrateUsed;
                    var standardSteps = PlanModAcquisition(item, mod, slotType, acquiredSoFar, goal,
                        ref desecrateUsed, ref order, oppositeSideFull: oppSideFull,
                        projectedPrefixes: projP, projectedSuffixes: projS,
                        craftedModifierSlotAvailable: IsCraftedModifierSlotAvailable(item, steps));
                    var standardCanAcquire = standardSteps.Count > 0;
                    var standardCost = standardCanAcquire
                        ? standardSteps.Sum(s => s.EstimatedCostChaos)
                        : decimal.MaxValue;

                    var erasureOrder = orderBackup;
                    var erasureStep = PlanErasureSpam(item, mod, slotType, ref erasureOrder);

                    if (erasureStep is not null)
                    {
                        var destroyedGoals = goal.DesiredMods
                            .Where(g => acquiredSoFar.Contains(g.ModGroup) &&
                                        (g.SlotType ?? InferSlotType(item, g)) == slotType)
                            .ToList();
                        bool canReacquire = destroyedGoals.All(g =>
                            !IsLichExclusiveMod(item, g, slotType));

                        if (canReacquire)
                        {
                            var reacquireCost = destroyedGoals.Count > 0
                                ? EstimateReacquisitionCost(item, destroyedGoals, slotType, goal, desecrateBackup,
                                    IsCraftedModifierSlotAvailable(item, steps))
                                : 0m;
                            var totalErasureCost = erasureStep.EstimatedCostChaos + reacquireCost;

                            if (totalErasureCost < standardCost)
                            {
                                order = erasureOrder;
                                desecrateUsed = desecrateBackup;
                                erasureStep.Phase = CraftingPhase.BuildSecondary;
                                steps.Add(erasureStep);
                                acquiredSoFar.Add(mod.ModGroup);

                                if (destroyedGoals.Count > 0)
                                {
                                    foreach (var d in destroyedGoals)
                                        acquiredSoFar.Remove(d.ModGroup);
                                    foreach (var destroyed in destroyedGoals)
                                    {
                                        var reacquireSteps = PlanModAcquisition(item, destroyed, slotType,
                                            acquiredSoFar, goal, ref desecrateUsed, ref order,
                                            oppositeSideFull: true, forceSlotFull: true,
                                            craftedModifierSlotAvailable: IsCraftedModifierSlotAvailable(item, steps));
                                        foreach (var s in reacquireSteps) s.Phase = CraftingPhase.BuildSecondary;
                                        steps.AddRange(reacquireSteps);
                                        acquiredSoFar.Add(destroyed.ModGroup);
                                    }
                                }
                                continue;
                            }
                        }
                    }

                    if (!standardCanAcquire) continue;

                    foreach (var s in standardSteps) s.Phase = CraftingPhase.BuildSecondary;
                    steps.AddRange(standardSteps);
                    acquiredSoFar.Add(mod.ModGroup);
                }
                else
                {
                    var acquisitionSteps = PlanModAcquisition(item, mod, slotType, acquiredSoFar, goal,
                        ref desecrateUsed, ref order,
                        projectedPrefixes: projP, projectedSuffixes: projS,
                        craftedModifierSlotAvailable: IsCraftedModifierSlotAvailable(item, steps));
                    if (acquisitionSteps.Count == 0) continue;
                    foreach (var s in acquisitionSteps) s.Phase = CraftingPhase.BuildSecondary;
                    steps.AddRange(acquisitionSteps);
                    acquiredSoFar.Add(mod.ModGroup);
                }
            }

            var loopSteps = steps.Where(s => s.Phase is CraftingPhase.BuildPrimary or CraftingPhase.BuildSecondary).ToList();
            var lastPrimaryIdx = -1;
            for (int i = loopSteps.Count - 1; i >= 0; i--)
            {
                if (loopSteps[i].Phase == CraftingPhase.BuildPrimary) { lastPrimaryIdx = i; break; }
            }
            if (lastPrimaryIdx > 0)
            {
                foreach (var s in loopSteps.Take(lastPrimaryIdx))
                {
                    if (s.Phase == CraftingPhase.BuildSecondary)
                        s.Phase = CraftingPhase.BuildPrimary;
                }
            }
        }
        else
        {
        var goalModCosts = new Dictionary<string, (decimal cost, GoalMod mod)>();

        foreach (var step in steps)
        {
            if (step.Type is RecipeStepType.DesecratBlocker or RecipeStepType.DesecrateCycle or RecipeStepType.Essence) continue;
            var matchingGoal = orderedMods.FirstOrDefault(m =>
                step.Goal.Contains(m.DisplayText ?? m.ModGroup, StringComparison.OrdinalIgnoreCase));
            if (matchingGoal is not null)
            {
                var matchSlot = matchingGoal.SlotType ?? InferSlotType(item, matchingGoal);
                if (matchSlot == primarySide)
                    goalModCosts[matchingGoal.ModGroup] = (step.EstimatedCostChaos, matchingGoal);
            }
        }

        var remainingPrimaryMods = orderedMods
            .Where(m => !acquiredSoFar.Contains(m.ModGroup))
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) == primarySide)
            .ToList();

        var essenceFirst = remainingPrimaryMods.Where(m => IsEssenceExclusiveMod(item, m, primarySide)).ToList();
        var nonEssence = remainingPrimaryMods
            .Where(m => !IsEssenceExclusiveMod(item, m, primarySide))
            .OrderByDescending(m => GetGoalModLevel(item, m))
            .ToList();
        var orderedPrimaryMods = essenceFirst.Concat(nonEssence).ToList();
        if (forceChaosSlam && goalModCosts.Count > 0)
            orderedPrimaryMods = [];

        foreach (var mod in orderedPrimaryMods)
        {
            if (ct.IsCancellationRequested) break;
            if (deferredToRedesecrate is not null && mod.ModGroup == deferredToRedesecrate.ModGroup)
                continue;

            var slotType = mod.SlotType ?? InferSlotType(item, mod);
            var (projP, projS) = ProjectSlotOccupancy(item, steps, orderedMods);

            var acquisitionSteps = PlanModAcquisition(item, mod, slotType, acquiredSoFar, goal, ref desecrateUsed, ref order,
                projectedPrefixes: projP, projectedSuffixes: projS,
                craftedModifierSlotAvailable: IsCraftedModifierSlotAvailable(item, steps));
            if (acquisitionSteps.Count == 0) continue;
            steps.AddRange(acquisitionSteps);
            acquiredSoFar.Add(mod.ModGroup);

            var mainStep = acquisitionSteps.Last();
            if (mainStep.Type is not (RecipeStepType.DesecrateCycle or RecipeStepType.Essence))
            {
                goalModCosts[mod.ModGroup] = (mainStep.EstimatedCostChaos, mod);
            }
        }

        var fractureCandidates = goalModCosts
            .OrderByDescending(kv => kv.Value.cost)
            .Select(kv => kv.Value)
            .ToList();

        GoalMod? deferredDesecrateMod = null;
        RecipeStep? deferredRevealStep = null;

        if (fractureCandidates.Count > 0 && !blockerInPlace)
        {
            var desecrateCycleStep = steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
            if (desecrateCycleStep != null)
            {
                deferredDesecrateMod = orderedMods.FirstOrDefault(m =>
                    desecrateCycleStep.Goal?.Contains(m.DisplayText ?? m.ModGroup, StringComparison.OrdinalIgnoreCase) == true);

                if (deferredDesecrateMod != null)
                {
                    var deferSlotType = deferredDesecrateMod.SlotType ?? InferSlotType(item, deferredDesecrateMod);
                    var bonePrice = GetPrice(desecrateCycleStep.Action);

                    deferredRevealStep = new RecipeStep
                    {
                        Action = desecrateCycleStep.Action,
                        Goal = desecrateCycleStep.Goal,
                        Mechanic = $"Reveal at Well of Souls — {desecrateCycleStep.Mechanic}",
                        Type = RecipeStepType.DesecrateCycle,
                        TargetSlotType = deferSlotType,
                        EstimatedCostChaos = Math.Max(0, desecrateCycleStep.EstimatedCostChaos - bonePrice),
                        SuccessProbability = desecrateCycleStep.SuccessProbability,
                        ExpectedAttempts = desecrateCycleStep.ExpectedAttempts,
                        OmenName = desecrateCycleStep.OmenName,
                    };

                    var stepIdx = steps.IndexOf(desecrateCycleStep);
                    steps[stepIdx] = new RecipeStep
                    {
                        Order = desecrateCycleStep.Order,
                        Action = desecrateCycleStep.Action,
                        Goal = "Desecrate (unrevealed) for fracture",
                        Mechanic = $"{desecrateCycleStep.Action} ({bonePrice:F0}c) — place on item, keep unrevealed. " +
                                   $"Unrevealed mod can't be fractured → better odds. " +
                                   $"Reveal at Well of Souls after fracture for {deferredDesecrateMod.DisplayText ?? deferredDesecrateMod.ModGroup}.",
                        Type = RecipeStepType.DesecratBlocker,
                        TargetSlotType = deferSlotType,
                        EstimatedCostChaos = bonePrice,
                        SuccessProbability = 1.0,
                        ExpectedAttempts = 1,
                        Phase = CraftingPhase.DescrateBlocker,
                    };

                    if (stepIdx + 1 < steps.Count && steps[stepIdx + 1].Type == RecipeStepType.DesecrateCycleRecovery)
                        steps.RemoveAt(stepIdx + 1);

                    blockerInPlace = true;
                }
            }
        }

        var preFractureCost = steps.Sum(s => s.EstimatedCostChaos);
        RecipeStep? fractureStep = null;
        var (projPrefixes, projSuffixes) = ProjectSlotOccupancy(item, steps, orderedMods);
        int projectedModCount = projPrefixes + projSuffixes;
        if (forceChaosSlam && forceFracture == true && item.Rarity == ItemRarity.Normal &&
            !blockerInPlace && !desecrateUsed && projectedModCount == 3 && fractureCandidates.Count > 0)
        {
            var setupOrder = order;
            var fractureBlockerStep = PlanUnrevealedFractureBlocker(item, ref setupOrder);
            if (fractureBlockerStep is not null)
            {
                var tentativeFractureOrder = setupOrder;
                var tentativePreFractureCost = preFractureCost + fractureBlockerStep.EstimatedCostChaos;
                var tentativeFracture = ConsiderFracture(item, orderedMods, fractureCandidates,
                    desecrateAvailable: false, blockerInPlace: true,
                    fullRestartCost: tentativePreFractureCost,
                    order: ref tentativeFractureOrder,
                    projectedModCount: projectedModCount + 1,
                    force: forceFracture == true,
                    suggestAlternatives: !forceChaosSlam);

                if (tentativeFracture is not null)
                {
                    order = setupOrder;
                    fractureBlockerStep.Phase = CraftingPhase.DescrateBlocker;
                    steps.Add(fractureBlockerStep);
                    blockerInPlace = true;
                    desecrateUsed = true;

                    (projPrefixes, projSuffixes) = ProjectSlotOccupancy(item, steps, orderedMods);
                    projectedModCount = projPrefixes + projSuffixes;
                    preFractureCost = tentativePreFractureCost;
                }
            }
        }
        if (fractureCandidates.Count > 0)
        {
            fractureStep = ConsiderFracture(item, orderedMods, fractureCandidates,
                !desecrateUsed, blockerInPlace, preFractureCost, ref order,
                projectedModCount, force: forceFracture == true,
                suggestAlternatives: !forceChaosSlam);
        }
        if (fractureStep is not null)
        {
            fractureStep.Phase = CraftingPhase.Fracture;
            steps.Add(fractureStep);
        }

        var allSecondaryGoals = orderedMods
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) != primarySide)
            .ToList();
        var secondaryGoals = allSecondaryGoals
            .Where(m => !acquiredSoFar.Contains(m.ModGroup))
            .ToList();
        bool useChaosSlam = forceChaosSlam && fractureStep is not null &&
            allSecondaryGoals.Count > 0 && deferredRevealStep is null;

        if (deferredRevealStep != null && !useChaosSlam)
        {
            if (fractureStep != null)
            {
                deferredRevealStep.Order = order++;
                deferredRevealStep.Phase = CraftingPhase.BuildSecondary;
                steps.Add(deferredRevealStep);
                deferredDesecratePlaced = true;
            }
            else
            {
                var placementStep = steps.FirstOrDefault(s =>
                    s.Type == RecipeStepType.DesecratBlocker &&
                    s.Goal.Contains("unrevealed", StringComparison.OrdinalIgnoreCase));
                if (placementStep != null)
                {
                    var stepIdx = steps.IndexOf(placementStep);
                    deferredRevealStep.Order = placementStep.Order;
                    deferredRevealStep.EstimatedCostChaos += placementStep.EstimatedCostChaos;
                    deferredRevealStep.Mechanic = deferredRevealStep.Mechanic
                        .Replace("Reveal at Well of Souls — ", "");
                    steps[stepIdx] = deferredRevealStep;
                }
                blockerInPlace = false;
            }
        }
        if (useChaosSlam)
        {
            var chaosSteps = PlanChaosSlam(item, allSecondaryGoals, primarySide, goal, ref order, steps, orderedMods,
                acquiredSoFar);
            foreach (var s in chaosSteps) s.Phase = CraftingPhase.BuildSecondary;
            steps.AddRange(chaosSteps);
            acquiredSoFar.Clear();
            var fractureStepForState = steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
            var fracturedGoal = fractureStepForState is not null
                ? orderedMods.FirstOrDefault(m =>
                    fractureStepForState.Goal.Contains(m.DisplayText ?? m.ModGroup, StringComparison.OrdinalIgnoreCase))
                : null;
            if (fracturedGoal is not null)
                acquiredSoFar.Add(fracturedGoal.ModGroup);
            MarkGoalsAcquiredFromSteps(orderedMods, chaosSteps, acquiredSoFar);
        }
        else
        {
            var (secProjP, secProjS) = ProjectSlotOccupancy(item, steps, orderedMods);
            var secondarySteps = PlanSecondarySide(item, secondaryGoals, primarySide, goal, ref desecrateUsed, ref order, acquiredSoFar,
                projectedPrefixes: secProjP, projectedSuffixes: secProjS,
                priorSteps: steps);
            foreach (var s in secondarySteps) s.Phase = CraftingPhase.BuildSecondary;
            steps.AddRange(secondarySteps);
            MarkGoalsAcquiredFromSteps(secondaryGoals, secondarySteps, acquiredSoFar);
        }
        }

        if (goal.OptionalPool.Count > 0)
        {
            var optionalSteps = PlanOptionalPoolSlots(item, goal, orderedMods, acquiredSoFar, steps, ref order);
            foreach (var s in optionalSteps) s.Phase = CraftingPhase.FillOptional;
            steps.AddRange(optionalSteps);
        }

        bool chaosSlammed = steps.Any(s => s.Type == RecipeStepType.ChaosSlam);
        var hasBlocker = steps.Any(s => s.Type == RecipeStepType.DesecratBlocker &&
                                        !(chaosSlammed && IsUnrevealedFractureBlocker(s)));
        var (phase5ProjP, phase5ProjS) = ProjectSlotOccupancy(item, steps, orderedMods);
        bool allSlotsFull = chaosSlammed && phase5ProjP >= item.MaxPrefixes && phase5ProjS >= item.MaxSuffixes;
        if (hasBlocker && !deferredDesecratePlaced && !allSlotsFull)
        {
            var dismissStep = PlanDesecrateDismiss(primarySide, ref order);
            dismissStep.Phase = CraftingPhase.Cleanup;
            steps.Add(dismissStep);
            desecrateUsed = false;

            var redesecrateSteps = PlanRedesecrate(item, orderedMods, primarySide, acquiredSoFar,
                ref desecrateUsed, ref order);
            foreach (var s in redesecrateSteps) s.Phase = CraftingPhase.Cleanup;
            steps.AddRange(redesecrateSteps);
        }

        var whittlingSteps = PlanWhittlingCleanup(item, steps, orderedMods, primarySide,
            acquiredSoFar, goal, ref order);
        foreach (var s in whittlingSteps) s.Phase = CraftingPhase.Cleanup;
        steps.AddRange(whittlingSteps);

        var fillSteps = PlanFillRemaining(item, steps, orderedMods, ref order);
        foreach (var s in fillSteps) s.Phase = CraftingPhase.Cleanup;
        steps.AddRange(fillSteps);

        ClassifyStepRisks(steps);

        AnalyzeRecoveryPaths(item, steps, orderedMods, goal);

        ComputeSurvivalProbabilities(steps);

        foreach (var step in steps)
            CalculateStepPercentiles(step);

        CalculateRiskAdjustedCosts(steps);

        RefineWithRiskAdjustedCosts(steps);

        recipe.Steps = steps.OrderBy(s => s.Order).ToList();
        recipe.EstimatedTotalCostChaos = steps.Sum(s => s.EstimatedCostChaos);
        recipe.RiskAdjustedTotalCostChaos = steps.Sum(s => s.RiskAdjustedCostChaos);
        recipe.OverallSurvivalRate = CalculateOverallSurvivalRate(steps);

        var distribution = SimulateRecipeCost(steps);
        recipe.P25TotalCostChaos = distribution.P25;
        recipe.MedianTotalCostChaos = distribution.P50;
        recipe.P75TotalCostChaos = distribution.P75;
        recipe.P90TotalCostChaos = distribution.P90;

        var sideName = primarySide == ModSlotType.Prefix ? "prefix-first" : "suffix-first";
        var hasFracture = steps.Any(s => s.Type == RecipeStepType.Fracture);
        var hasErasure = steps.Any(s => s.Type == RecipeStepType.ErasureSpam);
        var hasDesecrate = steps.Any(s => s.Type == RecipeStepType.DesecrateCycle);
        var hasEssence = steps.Any(StepUsesEssence);
        var hasChaosSlam = steps.Any(s => s.Type == RecipeStepType.ChaosSlam);

        var parts = new List<string>();
        if (hasEssence) parts.Add("Essence");
        if (hasDesecrate) parts.Add("Desecrate");
        if (hasChaosSlam) parts.Add("Chaos Slam");
        else if (hasErasure) parts.Add("Erasure");
        var methodLabel = parts.Count > 0 ? string.Join(" + ", parts) : "Exalt";

        recipe.StrategyLabel = $"{methodLabel} ({sideName})" + (hasFracture ? " + Fracture" : "");
        recipe.StrategySignature = BuildStrategySignature(recipe.StrategyLabel, primarySide, steps);
        recipe.Summary = BuildSummary(steps, orderedMods);
        if (goal.OptionalPool.Count > 0)
        {
            var poolNames = goal.OptionalPool.Select(g => g.DisplayText ?? g.ModGroup).Take(3);
            recipe.Summary += $" + optional pool ({string.Join(", ", poolNames)})";
        }

        return recipe;
    }

    public SideAnalysis AnalyzeSides(CraftableItem item, CraftingGoal goal)
    {
        _optimization = goal.Optimization;
        var modCosts = new List<ModCostEstimate>();

        foreach (var mod in goal.DesiredMods)
        {
            var side = mod.SlotType ?? InferSlotType(item, mod);

            var (bestCurrency, exaltProb, exaltCost) = SelectBestTier(item, mod, CurrencyMechanic.Exalted);
            var bestCost = exaltProb > 0 ? exaltCost : decimal.MaxValue;
            var bestMethod = bestCurrency.Name;
            bool isEssence = false;

            var essences = _data.FindEssenceForMod(mod.ModGroup, item.ItemClass);
            var rareEssences = essences
                .Where(e => e.IsTargetedChaos || e.Tier == EssenceTier.Greater)
                .Where(e => IsEssenceApplicableToItem(e, item))
                .Where(e => EssenceCanSatisfyGoal(item, mod, e))
                .ToList();

            if (!item.HasCraftedModifier && rareEssences.Count > 0)
            {
                var cheapestEssence = rareEssences.OrderBy(e => GetPrice(e.Name)).First();
                var essencePrice = GetPrice(cheapestEssence.Name);

                if (essencePrice < bestCost)
                {
                    bestCost = essencePrice;
                    bestMethod = cheapestEssence.Name;
                    isEssence = true;
                }
            }

            bool isLich = IsLichExclusiveMod(item, mod, side);
            if (isLich)
            {
                var boneCost = GetBoneTiers(item).Min(b => GetPrice(b.Name));
                var omenOfLightCost = GetPrice("Omen of Light");
                var desecrateCost = (boneCost + omenOfLightCost) * 3;
                if (desecrateCost < bestCost)
                {
                    bestCost = desecrateCost;
                    bestMethod = "Desecrate Cycle";
                }
            }

            if (bestCost == decimal.MaxValue)
                bestCost = GetPrice(bestCurrency.Name) * 999;

            modCosts.Add(new ModCostEstimate
            {
                Mod = mod,
                Side = side,
                CheapestCost = bestCost,
                AcquisitionMethod = bestMethod,
                IsEssenceShortcut = isEssence,
            });
        }

        var prefixTotal = modCosts.Where(m => m.Side == ModSlotType.Prefix).Sum(m => m.CheapestCost);
        var suffixTotal = modCosts.Where(m => m.Side == ModSlotType.Suffix).Sum(m => m.CheapestCost);

        var recommendedSide = prefixTotal >= suffixTotal ? ModSlotType.Prefix : ModSlotType.Suffix;

        return new SideAnalysis
        {
            RecommendedFirstSide = recommendedSide,
            PrefixTotalCost = prefixTotal,
            SuffixTotalCost = suffixTotal,
            ModCosts = modCosts,
        };
    }

    public StartingPointEvaluation EvaluateStartingPoint(CraftableItem item, CraftingGoal goal, string? league = null)
    {
        if (string.IsNullOrWhiteSpace(league)) league = null;

        _optimization = goal.Optimization;
        var orderedMods = OrderByDifficulty(item, goal.DesiredMods);

        var rollableMods = orderedMods
            .Where(m =>
            {
                var slot = m.SlotType ?? InferSlotType(item, m);
                return !IsLichExclusiveMod(item, m, slot) && !IsEssenceExclusiveMod(item, m, slot);
            })
            .ToList();
        var hardestMod = rollableMods.Count > 0 ? rollableMods[0] : orderedMods[0];

        var modsForExpensiveEval = rollableMods.Count > 0 ? rollableMods : orderedMods;
        var mostExpensiveMod = modsForExpensiveEval
            .Select(mod =>
            {
                var (_, _, cost) = SelectBestTier(item, mod, CurrencyMechanic.Exalted);
                return (mod, cost);
            })
            .OrderByDescending(x => x.cost)
            .First()
            .mod;

        var scenarios = new List<StartingScenario>
        {
            EvaluateBaseTrade(item, hardestMod, league),
            EvaluateMagicBaseTrade(item, hardestMod, league),
            EvaluateNormalTransmute(item, hardestMod),
            EvaluateFracturedRare(item, mostExpensiveMod, league),
        };

        var ordered = scenarios.OrderBy(s => s.EstimatedCost).ToList();
        var recommended = ordered[0] with { IsRecommended = true };
        ordered[0] = recommended;

        return new StartingPointEvaluation
        {
            Recommended = recommended,
            AllScenarios = ordered,
        };
    }

    private StartingScenario EvaluateBaseTrade(CraftableItem item, GoalMod hardestMod, string? league)
    {
        var (bestCurrency, transProb, transCost) = SelectBestTier(item, hardestMod, CurrencyMechanic.Transmutation);
        var baseCost = EstimateBaseReplacementCost(item);
        var estimatedCost = baseCost > 0 ? baseCost + GetPrice(bestCurrency.Name) : transCost;
        var modName = hardestMod.DisplayText ?? hardestMod.ModGroup;
        var tradeQuery = league is not null ? BuildBaseTradeQuery(item, league) : null;
        var targetText = DescribeBaseMarketProfile(item);
        var methodLabel = item.BaseMarketProfile == CraftingBaseMarketProfile.Normal
            ? "Buy Base"
            : "Buy Exceptional Base";

        return new StartingScenario
        {
            Type = StartingScenarioType.BaseFromTrade,
            EstimatedCost = estimatedCost,
            Description = $"Buy {targetText} and craft from white (~{estimatedCost:F0}c estimate)",
            MethodLabel = methodLabel,
            TargetModName = targetText,
            DetailText = transProb > 0
                ? $"Trade-check selected base; first target via {bestCurrency.Name} at {transProb:P1} per use"
                : "Trade-check selected base price before choosing restart vs annul recovery",
            TradeQuery = tradeQuery,
        };
    }

    private StartingScenario EvaluateMagicBaseTrade(CraftableItem item, GoalMod hardestMod, string? league)
    {
        var (_, transProb, transCost) = SelectBestTier(item, hardestMod, CurrencyMechanic.Transmutation);

        const decimal tradeMarkup = 1.5m;
        var estimatedTradeCost = transCost * tradeMarkup;

        var modName = hardestMod.DisplayText ?? hardestMod.ModGroup;
        var tradeQuery = league is not null ? BuildScenarioTradeQuery(item, hardestMod, league, rarity: "magic") : null;
        return new StartingScenario
        {
            Type = StartingScenarioType.MagicBaseFromTrade,
            EstimatedCost = estimatedTradeCost,
            Description = transProb > 0
                ? $"Buy Magic {item.BaseName} with {modName} from trade (~{estimatedTradeCost:F0}c, " +
                  $"based on {transCost:F0}c transmute cost + trade markup)"
                : $"Buy Magic {item.BaseName} with {modName} from trade (estimated {estimatedTradeCost:F0}c)",
            MethodLabel = "Buy Magic Base",
            TargetModName = modName,
            DetailText = transProb > 0
                ? $"Based on {transCost:F0}c transmute cost + trade markup"
                : null,
            TradeQuery = tradeQuery,
        };
    }

    private StartingScenario EvaluateNormalTransmute(CraftableItem item, GoalMod hardestMod)
    {
        var (bestCurrency, transProb, transCost) = SelectBestTier(item, hardestMod, CurrencyMechanic.Transmutation);
        var expected = transProb > 0 ? (int)Math.Ceiling(1.0 / transProb) : 999;

        var modName = hardestMod.DisplayText ?? hardestMod.ModGroup;
        return new StartingScenario
        {
            Type = StartingScenarioType.NormalBaseTransmute,
            EstimatedCost = transCost,
            Description = $"Normal {item.BaseName} + {bestCurrency.Name} for {modName} " +
                          $"({transProb:P1} per use, ~{expected} attempts, {transCost:F0}c expected)",
            MethodLabel = "Transmute",
            TargetModName = modName,
            DetailText = $"{transProb:P1} per use, ~{expected} attempts via {bestCurrency.Name}",
        };
    }

    private StartingScenario EvaluateFracturedRare(CraftableItem item, GoalMod expensiveMod, string? league)
    {
        var (_, _, exaltCost) = SelectBestTier(item, expensiveMod, CurrencyMechanic.Exalted);
        var fracturePrice = GetPrice("Fracturing Orb");

        const decimal tradeMarkup = 1.3m;
        var estimatedTradeCost = (exaltCost + fracturePrice * 3) * tradeMarkup;

        var modName = expensiveMod.DisplayText ?? expensiveMod.ModGroup;
        var tradeQuery = league is not null ? BuildScenarioTradeQuery(item, expensiveMod, league, rarity: "rare", fractured: true) : null;
        return new StartingScenario
        {
            Type = StartingScenarioType.FracturedRareFromTrade,
            EstimatedCost = estimatedTradeCost,
            Description = $"Buy Fractured {item.BaseName} with {modName} locked (~{estimatedTradeCost:F0}c, " +
                          $"based on {exaltCost:F0}c craft + {fracturePrice:F0}c×3 fracture + markup)",
            MethodLabel = "Buy Fractured Rare",
            TargetModName = modName,
            DetailText = $"Craft cost {exaltCost:F0}c + {fracturePrice:F0}c×3 fracture + markup",
            TradeQuery = tradeQuery,
        };
    }

    private TradeQuery BuildBaseTradeQuery(CraftableItem item, string league)
    {
        var category = TradeQueryBuilder.MapItemClassToCategory(item.ItemClass);
        var sockets = item.BaseMarketProfile == CraftingBaseMarketProfile.ExceptionalSockets
            ? Math.Clamp(item.ExceptionalSockets ?? item.Sockets ?? 2, 2, 3)
            : (int?)null;
        var quality = item.BaseMarketProfile == CraftingBaseMarketProfile.ExceptionalQuality
            ? Math.Max(23, item.ExceptionalQuality ?? item.Quality ?? 23)
            : (int?)null;

        return new TradeQuery
        {
            League = league,
            Type = item.BaseName,
            Category = category,
            InstantBuyout = true,
            Filters = new TradeQueryFilters
            {
                Rarity = "normal",
                ItemLevel = new MinMax(Min: item.ItemLevel),
                Sockets = sockets is not null ? new MinMax(Min: sockets.Value, Max: sockets.Value) : null,
                Quality = quality is not null ? new MinMax(Min: quality.Value) : null,
            },
        };
    }

    private TradeQuery? BuildScenarioTradeQuery(CraftableItem item, GoalMod mod, string league,
        string rarity, bool fractured = false)
    {
        var slotType = mod.SlotType ?? InferSlotType(item, mod);
        var pool = _data.GetEligibleMods(item, slotType);
        var modDef = pool.FirstOrDefault(m => m.Group == mod.ModGroup && (mod.MinTier is null || m.Tier == mod.MinTier))
                     ?? pool.FirstOrDefault(m => m.Group == mod.ModGroup);
        if (modDef is null)
            return null;

        var statFilters = new List<StatFilter>();
        if (_statData is not null && !string.IsNullOrEmpty(modDef.Text))
        {
            var tradeStatId = _statData.ResolveModTemplate(modDef.Text);
            if (tradeStatId is not null)
                statFilters.Add(new StatFilter(tradeStatId, new MinMax(Min: modDef.Stats[0].Min)));
        }

        var category = TradeQueryBuilder.MapItemClassToCategory(item.ItemClass);

        return new TradeQuery
        {
            League = league,
            Type = item.BaseName,
            Category = category,
            InstantBuyout = true,
            Filters = new TradeQueryFilters
            {
                Rarity = rarity,
                Fractured = fractured ? true : null,
            },
            Stats = statFilters,
        };
    }

    private List<GoalMod> OrderByDifficulty(CraftableItem item, List<GoalMod> mods)
    {
        return mods
            .Select(mod =>
            {
                var prob = _engine.ProbabilityOfExalt(item, mod);
                return (mod, prob);
            })
            .OrderBy(x => x.prob)
            .Select(x => x.mod)
            .ToList();
    }

    private int GetGoalModLevel(CraftableItem item, GoalMod mod)
    {
        var slotType = mod.SlotType ?? InferSlotType(item, mod);
        var pool = _data.GetDesecratableModPool(item, slotType);
        var matching = pool.Where(m => m.Group == mod.ModGroup).ToList();
        if (matching.Count == 0)
        {
            pool = _data.GetEligibleMods(item, slotType);
            matching = pool.Where(m => m.Group == mod.ModGroup).ToList();
        }
        if (matching.Count == 0) return 0;

        if (mod.MinTier is { } selectedTier)
        {
            var atTier = matching.FirstOrDefault(m => m.Tier == selectedTier);
            return atTier?.RequiredLevel ?? matching.Min(m => m.RequiredLevel);
        }
        return matching.Min(m => m.RequiredLevel);
    }

    private ModSlotType InferSlotType(CraftableItem item, GoalMod mod)
    {
        var prefixPool = _data.GetEligibleMods(item, ModSlotType.Prefix);
        var suffixPool = _data.GetEligibleMods(item, ModSlotType.Suffix);

        bool inPrefix = prefixPool.Any(m => m.Group == mod.ModGroup);
        bool inSuffix = suffixPool.Any(m => m.Group == mod.ModGroup);

        if (inPrefix && !inSuffix) return ModSlotType.Prefix;
        if (inSuffix && !inPrefix) return ModSlotType.Suffix;
        return ModSlotType.Prefix;
    }

    private List<RecipeStep> PlanStartingPath(CraftableItem item, List<GoalMod> orderedMods,
        ModSlotType primarySide, ref int order, out decimal cumulativeInvestment,
        bool avoidSecondaryGoalTargets = false)
    {
        var steps = new List<RecipeStep>();
        cumulativeInvestment = 0;

        var rollableMods = orderedMods
            .Where(m =>
            {
                var slot = m.SlotType ?? InferSlotType(item, m);
                return !IsLichExclusiveMod(item, m, slot) && !IsEssenceExclusiveMod(item, m, slot);
            })
            .ToList();

        var primaryMods = rollableMods
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) == primarySide)
            .ToList();
        var secondarySide = primarySide == ModSlotType.Prefix ? ModSlotType.Suffix : ModSlotType.Prefix;
        var secondaryMods = rollableMods
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) == secondarySide)
            .ToList();

        var essenceRegalCandidatePool = avoidSecondaryGoalTargets ? primaryMods : rollableMods;
        var reservedGreaterEssenceGoal = !item.HasCraftedModifier
            ? SelectGreaterEssenceRegalGoal(item, essenceRegalCandidatePool, _forceEssence)
            : null;

        var transmuteCandidates = primaryMods
            .Where(m => reservedGreaterEssenceGoal is null ||
                        !m.ModGroup.Equals(reservedGreaterEssenceGoal.ModGroup, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var transmuteGoal = transmuteCandidates.Count > 0
            ? transmuteCandidates[0]
            : (primaryMods.Count > 0 ? primaryMods[0] : (rollableMods.Count > 0 ? rollableMods[0] : orderedMods[0]));
        var transmuteSide = transmuteGoal.SlotType ?? InferSlotType(item, transmuteGoal);
        var transRetryPolicy = BuildEarlyBaseRetryPolicy(item, modsToClear: 1);
        var (transCurrency, transProb, transCost, transRecoveryCost) = SelectBestTierWithRetryCost(
            item, transmuteGoal, CurrencyMechanic.Transmutation, transRetryPolicy?.PerFailureCostChaos ?? 0m);
        var transExpected = transProb > 0 ? (int)Math.Ceiling(1.0 / transProb) : 999;
        var transStep = new RecipeStep
        {
            Order = order++,
            Action = transCurrency.Name,
            Goal = $"Hit {transmuteGoal.DisplayText ?? transmuteGoal.ModGroup}",
            Mechanic = FormatTierMechanic(transCurrency, transProb, transExpected),
            Type = RecipeStepType.Transmute,
            TargetSlotType = transmuteSide,
            EstimatedCostChaos = transCost,
            SuccessProbability = transProb,
            ExpectedAttempts = transExpected,
            CurrencyPricePerUse = GetPrice(transCurrency.Name),
        };
        var beforeTransCount = steps.Count;
        AddStartingStepWithRetryPolicy(steps, transStep, transRetryPolicy,
            $"failed {transCurrency.Name}", transRecoveryCost, ref order);
        cumulativeInvestment += steps.Skip(beforeTransCount).Sum(s => s.EstimatedCostChaos);

        var augSide = transmuteSide == ModSlotType.Prefix ? ModSlotType.Suffix : ModSlotType.Prefix;
        var augSideMods = transmuteSide == primarySide
            ? (avoidSecondaryGoalTargets ? new List<GoalMod>() : secondaryMods)
            : primaryMods;
        GoalMod? augGoal = augSideMods.FirstOrDefault(m =>
            m.ModGroup != transmuteGoal.ModGroup &&
            (reservedGreaterEssenceGoal is null ||
             !m.ModGroup.Equals(reservedGreaterEssenceGoal.ModGroup, StringComparison.OrdinalIgnoreCase)));
        if (augGoal is not null)
        {
            var augRetryPolicy = BuildEarlyBaseRetryPolicy(item, modsToClear: 2);
            var (augCurrency, augProb, augCost, augRecoveryCost) = SelectBestAugmentationTierWithRetryCost(
                item, augGoal, augSide, augRetryPolicy?.PerFailureCostChaos ?? 0m);
            var augExpected = augProb > 0 ? (int)Math.Ceiling(1.0 / augProb) : 999;

            var augStep = new RecipeStep
            {
                Order = order++,
                Action = augCurrency.Name,
                Goal = $"Hit {augGoal.DisplayText ?? augGoal.ModGroup}",
                Mechanic = FormatTierMechanic(augCurrency, augProb, augExpected),
                Type = RecipeStepType.Augment,
                TargetSlotType = augSide,
                EstimatedCostChaos = augCost,
                SuccessProbability = augProb,
                ExpectedAttempts = augExpected,
                CurrencyPricePerUse = GetPrice(augCurrency.Name),
            };
            var beforeAugCount = steps.Count;
            AddStartingStepWithRetryPolicy(steps, augStep, augRetryPolicy,
                $"failed {augCurrency.Name}", augRecoveryCost, ref order);
            cumulativeInvestment += steps.Skip(beforeAugCount).Sum(s => s.EstimatedCostChaos);
        }
        else
        {
            var augPrice = GetPrice("Orb of Augmentation");
            cumulativeInvestment += augPrice;
            steps.Add(new RecipeStep
            {
                Order = order++,
                Action = "Orb of Augmentation",
                Goal = "Add second modifier (opposite side)",
                Mechanic = $"Augment ({augPrice:F0}c) — random {augSide.ToString().ToLowerInvariant()}",
                Type = RecipeStepType.Augment,
                TargetSlotType = augSide,
                EstimatedCostChaos = augPrice,
                SuccessProbability = 1.0,
                ExpectedAttempts = 1,
            });
        }

        var regalCandidates = rollableMods
            .Where(m => m.ModGroup != transmuteGoal.ModGroup
                && m.ModGroup != augGoal?.ModGroup)
            .ToList();
        if (avoidSecondaryGoalTargets)
        {
            regalCandidates = regalCandidates
                .Where(m => (m.SlotType ?? InferSlotType(item, m)) == primarySide)
                .ToList();
        }
        var craftedModifierSlotAvailable = !item.HasCraftedModifier;
        GoalMod? regalGoal = craftedModifierSlotAvailable &&
                              reservedGreaterEssenceGoal is not null &&
                              regalCandidates.Any(m => m.ModGroup.Equals(
                                  reservedGreaterEssenceGoal.ModGroup, StringComparison.OrdinalIgnoreCase))
            ? reservedGreaterEssenceGoal
            : null;
        regalGoal ??= craftedModifierSlotAvailable
            ? SelectGreaterEssenceRegalGoal(item, regalCandidates, _forceEssence)
            : null;
        regalGoal ??= regalCandidates.FirstOrDefault();
        var regalStep = EvaluateRegalOptions(item, regalGoal, primarySide, cumulativeInvestment, ref order,
            craftedModifierSlotAvailable);
        cumulativeInvestment += regalStep.EstimatedCostChaos;
        steps.Add(regalStep);

        return steps;
    }

    private List<RecipeStep> PlanSingleTargetFractureSetup(CraftableItem item, List<GoalMod> orderedMods,
        ModSlotType primarySide, ref int order, out decimal cumulativeInvestment)
    {
        var steps = new List<RecipeStep>();
        cumulativeInvestment = 0;

        var rollableMods = orderedMods
            .Where(m =>
            {
                var slot = m.SlotType ?? InferSlotType(item, m);
                return !IsLichExclusiveMod(item, m, slot) && !IsEssenceExclusiveMod(item, m, slot);
            })
            .ToList();

        var primaryMods = rollableMods
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) == primarySide)
            .ToList();

        var targetPool = primaryMods.Count > 0 ? primaryMods : rollableMods;
        var essenceTarget = !item.HasCraftedModifier
            ? SelectGreaterEssenceRegalGoal(item, targetPool, _forceEssence)
            : null;
        var target = essenceTarget ?? targetPool.FirstOrDefault() ?? orderedMods[0];
        var targetSide = target.SlotType ?? InferSlotType(item, target);

        if (essenceTarget is not null)
        {
            var setupSide = targetSide == ModSlotType.Prefix ? ModSlotType.Suffix : ModSlotType.Prefix;
            var transPrice = GetPrice("Orb of Transmutation");
            steps.Add(new RecipeStep
            {
                Order = order++,
                Action = "Orb of Transmutation",
                Goal = $"Prepare magic base ({setupSide.ToString().ToLowerInvariant()} setup)",
                Mechanic = $"Transmute ({transPrice:F0}c) - any setup modifier. Target T1 is reserved for Greater Essence.",
                Type = RecipeStepType.Transmute,
                TargetSlotType = setupSide,
                EstimatedCostChaos = transPrice,
                SuccessProbability = 1.0,
                ExpectedAttempts = 1,
                CurrencyPricePerUse = transPrice,
            });
            cumulativeInvestment += transPrice;

            var augPrice = GetPrice("Orb of Augmentation");
            steps.Add(new RecipeStep
            {
                Order = order++,
                Action = "Orb of Augmentation",
                Goal = $"Add second setup modifier ({targetSide.ToString().ToLowerInvariant()} side)",
                Mechanic = $"Augment ({augPrice:F0}c) - get the magic item to 2 mods before Greater Essence.",
                Type = RecipeStepType.Augment,
                TargetSlotType = targetSide,
                EstimatedCostChaos = augPrice,
                SuccessProbability = 1.0,
                ExpectedAttempts = 1,
                CurrencyPricePerUse = augPrice,
            });
            cumulativeInvestment += augPrice;

            var essenceRegal = EvaluateRegalOptions(item, target, primarySide, cumulativeInvestment,
                ref order, craftedModifierSlotAvailable: true);
            cumulativeInvestment += essenceRegal.EstimatedCostChaos;
            steps.Add(essenceRegal);

            return steps;
        }

        var transRetryPolicy = BuildEarlyBaseRetryPolicy(item, modsToClear: 1);
        var (transCurrency, transProb, transCost, transRecoveryCost) = SelectBestTierWithRetryCost(
            item, target, CurrencyMechanic.Transmutation, transRetryPolicy?.PerFailureCostChaos ?? 0m);
        var transExpected = transProb > 0 ? (int)Math.Ceiling(1.0 / transProb) : 999;
        var transStep = new RecipeStep
        {
            Order = order++,
            Action = transCurrency.Name,
            Goal = $"Hit {target.DisplayText ?? target.ModGroup}",
            Mechanic = FormatTierMechanic(transCurrency, transProb, transExpected),
            Type = RecipeStepType.Transmute,
            TargetSlotType = targetSide,
            EstimatedCostChaos = transCost,
            SuccessProbability = transProb,
            ExpectedAttempts = transExpected,
            CurrencyPricePerUse = GetPrice(transCurrency.Name),
        };

        var beforeTransCount = steps.Count;
        AddStartingStepWithRetryPolicy(steps, transStep, transRetryPolicy,
            $"failed {transCurrency.Name}", transRecoveryCost, ref order);
        cumulativeInvestment += steps.Skip(beforeTransCount).Sum(s => s.EstimatedCostChaos);

        var augSide = targetSide == ModSlotType.Prefix ? ModSlotType.Suffix : ModSlotType.Prefix;
        var augPriceRandom = GetPrice("Orb of Augmentation");
        steps.Add(new RecipeStep
        {
            Order = order++,
            Action = "Orb of Augmentation",
            Goal = $"Add second setup modifier ({augSide.ToString().ToLowerInvariant()} side)",
            Mechanic = $"Augment ({augPriceRandom:F0}c) - setup mod only; fracture success is still only {target.DisplayText ?? target.ModGroup}.",
            Type = RecipeStepType.Augment,
            TargetSlotType = augSide,
            EstimatedCostChaos = augPriceRandom,
            SuccessProbability = 1.0,
            ExpectedAttempts = 1,
            CurrencyPricePerUse = augPriceRandom,
        });
        cumulativeInvestment += augPriceRandom;

        var randomRegal = EvaluateRegalOptions(item, null, primarySide, cumulativeInvestment,
            ref order, craftedModifierSlotAvailable: false);
        randomRegal.Goal = "Add third setup modifier";
        randomRegal.Mechanic += " - setup mod only; wrong fracture outcomes restart.";
        cumulativeInvestment += randomRegal.EstimatedCostChaos;
        steps.Add(randomRegal);

        return steps;
    }

    private RecipeStep EvaluateRegalOptions(CraftableItem item, GoalMod? regalGoal,
        ModSlotType primarySide, decimal cumulativeInvestment, ref int order,
        bool craftedModifierSlotAvailable)
    {
        var optionA = EvaluatePlainRegal(item, regalGoal, primarySide, cumulativeInvestment);

        var optionB = craftedModifierSlotAvailable
            ? EvaluateEssenceCrystallisation(item, regalGoal, primarySide)
            : null;

        var best = optionA;
        if (optionB is not null && (_forceEssence || optionB.Value.cost < best.cost))
            best = optionB.Value;

        var step = new RecipeStep
        {
            Order = order++,
            Action = best.action,
            Goal = best.goal,
            OmenName = best.omenName,
            Mechanic = best.mechanic,
            Type = best.stepType,
            EstimatedCostChaos = best.cost,
            SuccessProbability = best.prob,
            ExpectedAttempts = best.expected,
        };
        if (regalGoal is not null)
            step.TargetSlotType = regalGoal.SlotType ?? InferSlotType(item, regalGoal);
        return step;
    }

    private (string action, string goal, string? omenName, string mechanic,
        RecipeStepType stepType, decimal cost, double prob, int expected)
        EvaluatePlainRegal(CraftableItem item, GoalMod? regalGoal,
            ModSlotType primarySide, decimal cumulativeInvestment)
    {
        if (regalGoal is not null)
        {
            var (regalCurrency, regalProb, regalCost) = SelectBestTier(item, regalGoal, CurrencyMechanic.Regal);
            var regalExpected = regalProb > 0 ? (int)Math.Ceiling(1.0 / regalProb) : 999;

            var pWrongSide = ProbabilityOfWrongSide(item, primarySide);
            var restartCost = pWrongSide > 0 && pWrongSide < 1.0
                ? (decimal)(pWrongSide / (1.0 - pWrongSide)) * cumulativeInvestment
                : 0m;
            var totalCost = regalCost + restartCost;

            var mechanic = FormatTierMechanic(regalCurrency, regalProb, regalExpected);
            if (restartCost > 0)
                mechanic += $" [+{restartCost:F0}c restart risk]";

            return (regalCurrency.Name,
                $"Hit {regalGoal.DisplayText ?? regalGoal.ModGroup}",
                null, mechanic, RecipeStepType.Regal, totalCost, regalProb, regalExpected);
        }

        var regalPrice = GetPrice("Regal Orb");
        var pWrong = ProbabilityOfWrongSide(item, primarySide);
        var restart = pWrong > 0 && pWrong < 1.0
            ? (decimal)(pWrong / (1.0 - pWrong)) * cumulativeInvestment
            : 0m;
        var cost = regalPrice + restart;
        var mech = $"Regal ({regalPrice:F0}c) — random mod";
        if (restart > 0)
            mech += $" [+{restart:F0}c restart risk]";

        return ("Regal Orb", "Upgrade to Rare", null, mech,
            RecipeStepType.Regal, cost, 1.0, 1);
    }

    private (string action, string goal, string? omenName, string mechanic,
        RecipeStepType stepType, decimal cost, double prob, int expected)?
        EvaluateEssenceCrystallisation(CraftableItem item, GoalMod? regalGoal, ModSlotType primarySide)
    {
        if (regalGoal is null) return null;

        var essences = _data.FindEssenceForMod(regalGoal.ModGroup, item.ItemClass);
        var greaterEssences = essences
            .Where(e => e.Tier == EssenceTier.Greater)
            .Where(e => IsEssenceApplicableToItem(e, item))
            .Where(e => EssenceCanSatisfyGoal(item, regalGoal, e))
            .ToList();

        if (greaterEssences.Count == 0) return null;

        var cheapestEssence = greaterEssences.OrderBy(e => GetPrice(e.Name)).First();
        var essencePrice = GetPrice(cheapestEssence.Name);

        var mechanic = $"{cheapestEssence.Name} ({essencePrice:F0}c)"
            + $" — guaranteed {regalGoal.DisplayText ?? regalGoal.ModGroup}";

        return (cheapestEssence.Name,
            $"Guarantee {regalGoal.DisplayText ?? regalGoal.ModGroup}",
            null, mechanic,
            RecipeStepType.Regal, essencePrice, 1.0, 1);
    }

    private double ProbabilityOfWrongSide(CraftableItem item, ModSlotType primarySide)
    {
        var prefixPool = _data.GetEligibleMods(item, ModSlotType.Prefix);
        var suffixPool = _data.GetEligibleMods(item, ModSlotType.Suffix);
        var primaryWeight = (primarySide == ModSlotType.Prefix ? prefixPool : suffixPool).Sum(m => m.Weight);
        var totalWeight = prefixPool.Sum(m => m.Weight) + suffixPool.Sum(m => m.Weight);
        if (totalWeight == 0) return 0;
        return 1.0 - (double)primaryWeight / totalWeight;
    }

    private int CalculateWhittlingThreshold(CraftableItem item, CraftingGoal goal,
        HashSet<string>? acquiredSoFar = null)
    {
        int minLevel = int.MaxValue;
        foreach (var mod in goal.DesiredMods)
        {
            if (acquiredSoFar is not null && !acquiredSoFar.Contains(mod.ModGroup))
                continue;
            var slotType = mod.SlotType ?? InferSlotType(item, mod);
            var pool = _data.GetDesecratableModPool(item, slotType);
            var matching = pool.Where(m => m.Group == mod.ModGroup).ToList();
            if (matching.Count > 0)
            {
                int tierLevel;
                if (mod.MinTier is { } selectedTier)
                {
                    var atTier = matching.FirstOrDefault(m => m.Tier == selectedTier);
                    tierLevel = atTier?.RequiredLevel ?? matching.Min(m => m.RequiredLevel);
                }
                else
                {
                    tierLevel = matching.Min(m => m.RequiredLevel);
                }

                if (tierLevel < minLevel)
                    minLevel = tierLevel;
            }
        }
        return minLevel == int.MaxValue ? 0 : minLevel;
    }

    private double ComputeWhittlingFailureProbability(CraftableItem item, ModSlotType slotType,
        int threshold, IEnumerable<GoalMod> goalMods)
    {
        var pool = _data.GetEligibleMods(item, slotType);
        var goalFamilies = goalMods
            .Select(m => m.Family)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nonGoalPool = pool.Where(m => !goalFamilies.Contains(m.Family)).ToList();
        if (nonGoalPool.Count == 0) return 0.0;

        var totalWeight = nonGoalPool.Sum(m => (long)m.Weight);
        if (totalWeight == 0) return 0.0;

        var dangerousWeight = nonGoalPool
            .Where(m => m.RequiredLevel >= threshold)
            .Sum(m => (long)m.Weight);

        return (double)dangerousWeight / totalWeight;
    }

    private RecipeStep? PlanDesecratBlocker(CraftableItem item, ModSlotType primarySide,
        CraftingGoal goal, ref int order, bool oppositeSideFull = false,
        HashSet<string>? acquiredSoFar = null)
    {
        var threshold = CalculateWhittlingThreshold(item, goal, acquiredSoFar);
        if (threshold <= 1) return null;

        var goalFamilies = goal.DesiredMods.Select(m => m.Family).ToHashSet();
        var omenOfLightPrice = GetPrice("Omen of Light");
        var abyssalEchoesPrice = GetPrice("Omen of Abyssal Echoes");

        var necromancyOmen = GetNecromancyOmen(primarySide);
        var necromancyPrice = necromancyOmen is not null ? GetPrice(necromancyOmen.Name) : 0m;

        var boneTiers = GetBoneTiers(item);

        RecipeStep? bestStep = null;
        decimal bestCost = decimal.MaxValue;
        List<ModDefinition>? bestSafePool = null;

        foreach (var bone in boneTiers)
        {
            if (item.ItemLevel > bone.MaxIlvl) continue;

            var bonePrice = GetPrice(bone.Name);
            var pool = GetDesecrateCyclePool(item, primarySide, bone.MinModLevel, bone.MaxIlvl);
            if (pool.Count == 0) continue;

            var safePool = pool
                .Where(m => m.RequiredLevel < threshold)
                .Where(m => !m.IsLichExclusive)
                .Where(m => !goalFamilies.Contains(m.Family))
                .ToList();
            if (safePool.Count == 0) continue;

            var safeWeight = safePool.Sum(m => m.Weight);
            var exclusiveWeight = pool.Where(m => m.IsLichExclusive).Sum(m => m.Weight);
            var normalWeight = pool.Where(m => !m.IsLichExclusive).Sum(m => m.Weight);

            foreach (var useEchoes in new[] { false, true })
            {
                foreach (var useNecromancy in new[] { false, true })
                {
                    if (useNecromancy && necromancyOmen is null) continue;
                    if (useNecromancy && oppositeSideFull) continue;

                    int reveals = useEchoes ? 6 : 3;
                    double pCycleHit = CalculateWellOfSoulsProbability(
                        safeWeight, exclusiveWeight, normalWeight, isTargetExclusive: false, reveals);

                    double pEffective = (useNecromancy || oppositeSideFull) ? pCycleHit : 0.5 * pCycleHit;
                    if (pEffective <= 0) continue;

                    var echoesPerCycle = useEchoes ? abyssalEchoesPrice : 0m;
                    var necromancyPerCycle = useNecromancy ? necromancyPrice : 0m;
                    var expectedCycles = (int)Math.Ceiling(1.0 / pEffective);
                    var costPerCycle = bonePrice + echoesPerCycle + necromancyPerCycle
                        + (decimal)(1.0 - pEffective) * omenOfLightPrice;
                    var totalCost = costPerCycle * ExpectedTrials(pEffective);

                    if (totalCost < bestCost)
                    {
                        bestCost = totalCost;
                        bestSafePool = safePool;
                        var sideName = primarySide.ToString().ToLower();
                        var echoesSuffix = useEchoes
                            ? $" + Abyssal Echoes ({abyssalEchoesPrice:F0}c, 6 options)"
                            : "";
                        var necromancySuffix = useNecromancy
                            ? $" + {necromancyOmen!.Name} ({necromancyPrice:F0}c, forces {sideName})"
                            : "";

                        var top3Blockers = safePool
                            .GroupBy(m => m.Group)
                            .Select(g => (Group: g.Key, Weight: g.Sum(m => m.Weight),
                                Text: g.First().Text ?? g.First().Name))
                            .OrderByDescending(x => x.Weight)
                            .Take(3)
                            .ToList();
                        var blockerList = string.Join(", ",
                            top3Blockers.Select(b => $"{b.Text} (w:{b.Weight:N0})"));

                        var omenNames = new List<string>();
                        if (useEchoes) omenNames.Add("Omen of Abyssal Echoes");
                        if (useNecromancy) omenNames.Add(necromancyOmen!.Name);

                        bestStep = new RecipeStep
                        {
                            Order = order,
                            Action = bone.Name,
                            Goal = $"Fill 3rd {sideName} with whittling-safe blocker",
                            Mechanic = $"{bone.Name} ({bonePrice:F0}c){echoesSuffix}{necromancySuffix} — pick one of these high-weight blockers at Well of Souls: " +
                                       $"{blockerList}. " +
                                       $"Must be below level {threshold} for Whittling safety. " +
                                       $"Blocking a common mod improves future exalt/chaos odds. " +
                                       $"Removable later via Omen of Whittling.",
                            Type = RecipeStepType.DesecratBlocker,
                            TargetSlotType = primarySide,
                            EstimatedCostChaos = totalCost,
                            SuccessProbability = pEffective,
                            ExpectedAttempts = expectedCycles,
                            OmenName = omenNames.Count > 0 ? string.Join(" + ", omenNames) : null,
                        };
                    }
                }
            }
        }

        if (bestStep is null) return null;
        order++;
        return bestStep;
    }

    private RecipeStep? PlanUnrevealedFractureBlocker(CraftableItem item, ref int order)
    {
        var bones = GetBoneTiers(item)
            .Where(b => item.ItemLevel <= b.MaxIlvl)
            .OrderBy(b => GetPrice(b.Name))
            .ToList();
        if (bones.Count == 0) return null;

        var bone = bones[0];
        var bonePrice = GetPrice(bone.Name);
        return new RecipeStep
        {
            Order = order++,
            Action = bone.Name,
            Goal = "Add unrevealed desecrate blocker for fracture",
            Mechanic = $"{bone.Name} ({bonePrice:F0}c) - keep unrevealed until after fracture. " +
                       "Fracturing Orb requires at least 4 modifiers; the unrevealed desecrate modifier counts as setup " +
                       "but cannot be fractured, improving the target odds. Prefix/suffix side does not matter for this setup.",
            Type = RecipeStepType.DesecratBlocker,
            EstimatedCostChaos = bonePrice,
            SuccessProbability = 1.0,
            ExpectedAttempts = 1,
            CurrencyPricePerUse = bonePrice,
        };
    }

    private (CurrencyDefinition currency, double prob, decimal cost) SelectBestTier(
        CraftableItem item, GoalMod mod, CurrencyMechanic mechanic)
    {
        var tiers = _data.GetCurrencyTiers(mechanic);
        CurrencyDefinition? bestCurrency = null;
        double bestProb = 0;
        decimal bestCost = decimal.MaxValue;

        foreach (var currency in tiers)
        {
            var prob = _engine.ProbabilityOfExalt(item, mod, currency.MinModLevel);
            if (prob <= 0) continue;

            var price = GetPrice(currency.Name);
            var totalCost = price * ExpectedTrials(prob);

            bool isBetter = _optimization == CraftingOptimization.Probability
                ? prob > bestProb
                : totalCost < bestCost;

            if (isBetter)
            {
                bestCurrency = currency;
                bestProb = prob;
                bestCost = totalCost;
            }
        }

        if (bestCurrency is null)
        {
            bestCurrency = tiers.FirstOrDefault(t => t.Tier is null)
                ?? tiers.First();
            bestProb = 0;
            bestCost = GetPrice(bestCurrency.Name);
        }

        return (bestCurrency, bestProb, bestCost);
    }

    private sealed record BaseRetryPolicy(
        decimal BaseCostChaos,
        decimal AnnulCostChaos,
        decimal PerFailureCostChaos,
        bool PreserveBase,
        int ModsToClear,
        decimal AnnulPrice);

    private decimal EstimateBaseReplacementCost(CraftableItem item)
    {
        if (item.BaseMarketPriceChaos is > 0m)
            return item.BaseMarketPriceChaos.Value;

        var profileKey = BuildBaseMarketPriceKey(item);
        var profilePrice = _data.GetMarketPrice(profileKey);
        if (profilePrice > 0m)
            return profilePrice;

        var basePrice = _data.GetMarketPrice(item.BaseName);
        return basePrice > 0m ? basePrice : 0m;
    }

    private static string BuildBaseMarketPriceKey(CraftableItem item)
    {
        var baseKey = $"{item.BaseName} ilvl {item.ItemLevel}+";
        return item.BaseMarketProfile switch
        {
            CraftingBaseMarketProfile.ExceptionalSockets =>
                $"{baseKey} exceptional {Math.Clamp(item.ExceptionalSockets ?? item.Sockets ?? 2, 2, 3)} socket base",
            CraftingBaseMarketProfile.ExceptionalQuality =>
                $"{baseKey} exceptional {Math.Max(23, item.ExceptionalQuality ?? item.Quality ?? 23)}% quality base",
            _ => $"{baseKey} base",
        };
    }

    private static string DescribeBaseMarketProfile(CraftableItem item)
    {
        var baseText = $"{item.BaseName} ilvl {item.ItemLevel}+";
        return item.BaseMarketProfile switch
        {
            CraftingBaseMarketProfile.ExceptionalSockets =>
                $"{baseText} ({Math.Clamp(item.ExceptionalSockets ?? item.Sockets ?? 2, 2, 3)} sockets)",
            CraftingBaseMarketProfile.ExceptionalQuality =>
                $"{baseText} ({Math.Max(23, item.ExceptionalQuality ?? item.Quality ?? 23)}%+ quality)",
            _ => baseText,
        };
    }

    private BaseRetryPolicy? BuildEarlyBaseRetryPolicy(CraftableItem item, int modsToClear)
    {
        if (item.Rarity != ItemRarity.Normal && item.TotalMods > 0)
            return null;

        if (item.BaseMarketProfile == CraftingBaseMarketProfile.Normal
            && item.BaseMarketPriceChaos is not > 0m)
            return null;

        var baseCost = EstimateBaseReplacementCost(item);
        if (baseCost <= 0m)
            return null;

        var annulPrice = GetPrice("Orb of Annulment");
        var clearCost = annulPrice * Math.Max(1, modsToClear);
        var preserveBase = baseCost > clearCost;
        var perFailureCost = preserveBase ? clearCost : baseCost;

        return new BaseRetryPolicy(
            BaseCostChaos: baseCost,
            AnnulCostChaos: clearCost,
            PerFailureCostChaos: perFailureCost,
            PreserveBase: preserveBase,
            ModsToClear: Math.Max(1, modsToClear),
            AnnulPrice: annulPrice);
    }

    private (CurrencyDefinition currency, double prob, decimal currencyCost, decimal recoveryCost)
        SelectBestTierWithRetryCost(CraftableItem item, GoalMod mod, CurrencyMechanic mechanic,
            decimal perFailureCostChaos)
    {
        var tiers = _data.GetCurrencyTiers(mechanic);
        CurrencyDefinition? bestCurrency = null;
        double bestProb = 0;
        decimal bestCurrencyCost = decimal.MaxValue;
        decimal bestRecoveryCost = 0m;
        decimal bestComparisonCost = decimal.MaxValue;

        foreach (var currency in tiers)
        {
            var prob = _engine.ProbabilityOfExalt(item, mod, currency.MinModLevel);
            if (prob <= 0) continue;

            var price = GetPrice(currency.Name);
            var currencyCost = price * ExpectedTrials(prob);
            var recoveryCost = perFailureCostChaos * ExpectedFailures(prob);
            var comparisonCost = currencyCost + recoveryCost;

            bool isBetter = _optimization == CraftingOptimization.Probability
                ? prob > bestProb
                : comparisonCost < bestComparisonCost;

            if (isBetter)
            {
                bestCurrency = currency;
                bestProb = prob;
                bestCurrencyCost = currencyCost;
                bestRecoveryCost = recoveryCost;
                bestComparisonCost = comparisonCost;
            }
        }

        if (bestCurrency is null)
        {
            bestCurrency = tiers.FirstOrDefault(t => t.Tier is null)
                ?? tiers.First();
            bestProb = 0;
            bestCurrencyCost = GetPrice(bestCurrency.Name);
            bestRecoveryCost = 0m;
        }

        return (bestCurrency, bestProb, bestCurrencyCost, bestRecoveryCost);
    }

    private (CurrencyDefinition currency, double prob, decimal currencyCost, decimal recoveryCost)
        SelectBestAugmentationTierWithRetryCost(CraftableItem item, GoalMod augGoal, ModSlotType augSide,
            decimal perFailureCostChaos)
    {
        var tiers = _data.GetCurrencyTiers(CurrencyMechanic.Augmentation);
        CurrencyDefinition? bestCurrency = null;
        double bestProb = 0;
        decimal bestCurrencyCost = decimal.MaxValue;
        decimal bestRecoveryCost = 0m;
        decimal bestComparisonCost = decimal.MaxValue;

        foreach (var currency in tiers)
        {
            var pool = _data.GetEligibleMods(item, augSide, currency.MinModLevel);
            var totalWeight = pool.Sum(m => m.Weight);
            if (totalWeight <= 0) continue;

            var goalWeight = pool
                .Where(m => m.Group == augGoal.ModGroup
                    && (!augGoal.MinTier.HasValue || m.Tier <= augGoal.MinTier.Value))
                .Sum(m => m.Weight);
            var prob = (double)goalWeight / totalWeight;
            if (prob <= 0) continue;

            var price = GetPrice(currency.Name);
            var currencyCost = price * ExpectedTrials(prob);
            var recoveryCost = perFailureCostChaos * ExpectedFailures(prob);
            var comparisonCost = currencyCost + recoveryCost;

            bool isBetter = _optimization == CraftingOptimization.Probability
                ? prob > bestProb
                : comparisonCost < bestComparisonCost;

            if (isBetter)
            {
                bestCurrency = currency;
                bestProb = prob;
                bestCurrencyCost = currencyCost;
                bestRecoveryCost = recoveryCost;
                bestComparisonCost = comparisonCost;
            }
        }

        if (bestCurrency is null)
        {
            bestCurrency = tiers.FirstOrDefault(t => t.Tier is null)
                ?? tiers.First();
            bestProb = 0;
            bestCurrencyCost = GetPrice(bestCurrency.Name);
            bestRecoveryCost = 0m;
        }

        return (bestCurrency, bestProb, bestCurrencyCost, bestRecoveryCost);
    }

    private static decimal ExpectedFailures(double prob) =>
        prob > 0 ? (decimal)((1.0 - prob) / prob) : 999m;

    private static void AddStartingStepWithRetryPolicy(List<RecipeStep> steps, RecipeStep primaryStep,
        BaseRetryPolicy? retryPolicy, string failedAction, decimal expectedRecoveryCost, ref int order)
    {
        if (retryPolicy is null
            || expectedRecoveryCost <= 0m
            || primaryStep.SuccessProbability <= 0
            || primaryStep.SuccessProbability >= 1.0)
        {
            steps.Add(primaryStep);
            return;
        }

        primaryStep.IsConditional = true;
        primaryStep.RestartCostChaos = retryPolicy.BaseCostChaos;
        primaryStep.RecoveryCostChaos = retryPolicy.PreserveBase
            ? retryPolicy.AnnulCostChaos
            : retryPolicy.BaseCostChaos;
        primaryStep.FailureAction = retryPolicy.PreserveBase
            ? $"If {failedAction}: selected base ~{retryPolicy.BaseCostChaos:F0}c, annul-down ~{retryPolicy.AnnulCostChaos:F0}c. Annul fully down and retry."
            : $"If {failedAction}: selected base ~{retryPolicy.BaseCostChaos:F0}c is cheaper than annul-down ~{retryPolicy.AnnulCostChaos:F0}c. Restart with a fresh base.";

        steps.Add(primaryStep);

        var expectedFailures = ExpectedFailures(primaryStep.SuccessProbability);
        if (retryPolicy.PreserveBase)
        {
            var expectedAnnuls = Math.Max(1, (int)Math.Ceiling(expectedFailures * retryPolicy.ModsToClear));
            steps.Add(new RecipeStep
            {
                Order = order++,
                Action = "Orb of Annulment",
                Goal = "Annul down and retry",
                Mechanic = $"After misses, use ~{retryPolicy.ModsToClear} annul(s) to return the expensive base to white instead of replacing it.",
                Type = RecipeStepType.BaseRecovery,
                EstimatedCostChaos = expectedRecoveryCost,
                SuccessProbability = 1.0,
                ExpectedAttempts = expectedAnnuls,
                IsConditional = true,
                CurrencyPricePerUse = retryPolicy.AnnulPrice,
            });
        }
        else
        {
            var expectedRestarts = Math.Max(1, (int)Math.Ceiling(expectedFailures));
            steps.Add(new RecipeStep
            {
                Order = order++,
                Action = "Restart Base",
                Goal = "Restart if fail",
                Mechanic = "Fresh base is cheaper than annulling back to white for this selected base profile.",
                Type = RecipeStepType.BaseRecovery,
                EstimatedCostChaos = expectedRecoveryCost,
                SuccessProbability = 1.0,
                ExpectedAttempts = expectedRestarts,
                IsConditional = true,
            });
        }
    }

    private static string FormatTierMechanic(CurrencyDefinition currency, double prob, int expectedAttempts)
    {
        var tierLabel = currency.Tier is not null
            ? $" (min mod level {currency.MinModLevel})"
            : "";
        return $"{currency.Name}{tierLabel} — {prob:P3} per use, ~{expectedAttempts} attempts";
    }

    private List<RecipeStep> PlanModAcquisition(CraftableItem item, GoalMod mod, ModSlotType slotType,
        HashSet<string> acquiredSoFar, CraftingGoal fullGoal, ref bool desecrateUsed, ref int order,
        bool oppositeSideFull = false, bool forceSlotFull = false,
        int projectedPrefixes = -1, int projectedSuffixes = -1,
        bool craftedModifierSlotAvailable = true)
    {
        var result = new List<RecipeStep>();

        bool isLichExclusive = IsLichExclusiveMod(item, mod, slotType);
        if (isLichExclusive)
        {
            if (!desecrateUsed)
            {
                var desecrateSteps = PlanDesecrateCycle(item, mod, slotType, ref order,
                    exaltCostThreshold: null, oppositeSideFull);
                if (desecrateSteps is not null)
                {
                    desecrateUsed = true;
                    result.AddRange(desecrateSteps);
                    return result;
                }
            }
            return result;
        }

        bool isEssenceExclusive = IsEssenceExclusiveMod(item, mod, slotType);
        if (isEssenceExclusive)
        {
            var essenceStep = ConsiderEssencePath(item, mod, ref order, force: true, slotType: slotType,
                acquiredSoFar: acquiredSoFar, fullGoal: fullGoal,
                projectedPrefixes: projectedPrefixes, projectedSuffixes: projectedSuffixes,
                craftedModifierSlotAvailable: craftedModifierSlotAvailable);
            if (essenceStep is not null)
                result.Add(essenceStep);
            return result;
        }

        var essenceAlt = ConsiderEssencePath(item, mod, ref order, slotType: slotType,
            acquiredSoFar: acquiredSoFar, fullGoal: fullGoal,
            projectedPrefixes: projectedPrefixes, projectedSuffixes: projectedSuffixes,
            craftedModifierSlotAvailable: craftedModifierSlotAvailable);
        if (essenceAlt is not null)
        {
            result.Add(essenceAlt);
        }
        else
        {
            bool slotFull = forceSlotFull || (slotType == ModSlotType.Prefix ? !item.HasOpenPrefix : !item.HasOpenSuffix);
            if (slotFull)
            {
                result.Add(PlanAnnulStep(item, slotType, acquiredSoFar, fullGoal, ref order));
            }
            result.AddRange(PlanExaltStep(item, mod, slotType, ref desecrateUsed, ref order, oppositeSideFull, fullGoal, acquiredSoFar));
        }
        return result;
    }

    private List<RecipeStep> PlanExaltStep(CraftableItem item, GoalMod mod, ModSlotType slotType,
        ref bool desecrateUsed, ref int order, bool oppositeSideFull = false, CraftingGoal? fullGoal = null,
        HashSet<string>? acquiredSoFar = null)
    {
        var tiers = _data.GetCurrencyTiers(CurrencyMechanic.Exalted);
        var omenName = slotType == ModSlotType.Prefix
            ? "Omen of Sinistral Exaltation"
            : "Omen of Dextral Exaltation";
        var omen = _data.GetOmens().FirstOrDefault(o => o.Name == omenName);
        var omenPrice = omen is not null ? GetPrice(omen.Name) : 0m;
        double omenProb = 0;
        if (omen is not null)
        {
            var exaltCurrency = _data.GetCurrency("exalted_orb");
            if (exaltCurrency is not null)
                omenProb = _engine.ProbabilityWithOmen(item, mod, exaltCurrency, omen);
        }

        var tentativeRecoveryOrder = order + 1;
        CurrencyDefinition? bestExalt = null;
        double bestProb = 0;
        decimal bestExaltCost = decimal.MaxValue;
        decimal bestPerAttempt = 0;
        bool useOmen = false;
        decimal bestOmenPrice = 0;
        (RecipeStep? recoveryStep, string? parentFailureHint) whittlingRecovery = (null, null);
        decimal bestTotalWithRecovery = decimal.MaxValue;

        foreach (var tier in tiers)
        {
            var prob = _engine.ProbabilityOfExalt(item, mod, tier.MinModLevel);
            if (prob <= 0) continue;
            var price = GetPrice(tier.Name);
            var expected = (int)Math.Ceiling(1.0 / prob);
            var totalExalt = price * ExpectedTrials(prob);

            var recovery = CalculateExaltWhittlingRecovery(
                item, mod, slotType, prob, expected, price, fullGoal, tentativeRecoveryOrder, acquiredSoFar);
            var totalWithRecovery = totalExalt + (recovery.recoveryStep?.EstimatedCostChaos ?? 0m);

            bool isBetter = _optimization == CraftingOptimization.Probability
                ? prob > bestProb
                : totalWithRecovery < bestTotalWithRecovery;

            if (isBetter)
            {
                bestExalt = tier;
                bestProb = prob;
                bestExaltCost = totalExalt;
                bestPerAttempt = price;
                useOmen = false;
                bestOmenPrice = 0;
                whittlingRecovery = recovery;
                bestTotalWithRecovery = totalWithRecovery;
            }
        }

        if (omen is not null && omenProb > 0)
        {
            var baseExaltOrb = tiers.FirstOrDefault(t => t.Tier is null) ?? tiers.First();
            var basePrice = GetPrice(baseExaltOrb.Name);
            var perAttempt = basePrice + omenPrice;
            var expected = (int)Math.Ceiling(1.0 / omenProb);
            var totalExalt = perAttempt * ExpectedTrials(omenProb);

            var recovery = CalculateExaltWhittlingRecovery(
                item, mod, slotType, omenProb, expected, perAttempt, fullGoal, tentativeRecoveryOrder, acquiredSoFar);
            var totalWithRecovery = totalExalt + (recovery.recoveryStep?.EstimatedCostChaos ?? 0m);

            bool isBetter = totalWithRecovery < bestTotalWithRecovery;

            if (isBetter)
            {
                bestExalt = baseExaltOrb;
                bestProb = omenProb;
                bestExaltCost = totalExalt;
                bestPerAttempt = perAttempt;
                useOmen = true;
                bestOmenPrice = omenPrice;
                whittlingRecovery = recovery;
                bestTotalWithRecovery = totalWithRecovery;
            }
        }

        if (bestExalt is null)
        {
            bestExalt = tiers.FirstOrDefault(t => t.Tier is null) ?? tiers.First();
            bestProb = 0;
            bestExaltCost = GetPrice(bestExalt.Name);
            bestPerAttempt = bestExaltCost;
        }

        var chosenExpected = bestProb > 0 ? (int)Math.Ceiling(1.0 / bestProb) : 999;
        var exaltPrice = GetPrice(bestExalt.Name);
        var exaltWithRecoveryCost = bestTotalWithRecovery < decimal.MaxValue ? bestTotalWithRecovery : bestExaltCost;

        var shouldReserveDesecrateForLich = fullGoal is not null &&
            HasPendingLichExclusiveGoal(item, fullGoal, acquiredSoFar, mod.ModGroup);
        if (!_suppressOptionalDesecrate && !desecrateUsed && !shouldReserveDesecrateForLich)
        {
            var desecrateCycleSteps = PlanDesecrateCycle(item, mod, slotType, ref order,
                exaltCostThreshold: exaltWithRecoveryCost, oppositeSideFull);
            if (desecrateCycleSteps is not null)
            {
                desecrateUsed = true;
                return desecrateCycleSteps;
            }
        }

        var parentOrder = order++;
        var recoveryOrder = order;

        if (whittlingRecovery.recoveryStep is not null)
            whittlingRecovery.recoveryStep.Order = recoveryOrder;

        RecipeStep exaltStep;
        if (useOmen)
        {
            exaltStep = new RecipeStep
            {
                Order = parentOrder,
                Action = bestExalt.Name,
                Goal = $"Hit {mod.DisplayText ?? mod.ModGroup}",
                OmenName = omenName,
                Mechanic = $"Exalt ({exaltPrice:F0}c) + {omenName} ({bestOmenPrice:F0}c) = {bestPerAttempt:F0}c/attempt × ~{chosenExpected}",
                Type = RecipeStepType.AugmentSlot,
                TargetSlotType = slotType,
                EstimatedCostChaos = bestExaltCost,
                SuccessProbability = bestProb,
                ExpectedAttempts = chosenExpected,
                CurrencyPricePerUse = exaltPrice,
                OmenPricePerUse = bestOmenPrice,
            };
        }
        else
        {
            exaltStep = new RecipeStep
            {
                Order = parentOrder,
                Action = bestExalt.Name,
                Goal = $"Hit {mod.DisplayText ?? mod.ModGroup}",
                Mechanic = FormatTierMechanic(bestExalt, bestProb, chosenExpected),
                Type = RecipeStepType.AugmentSlot,
                TargetSlotType = slotType,
                EstimatedCostChaos = bestExaltCost,
                SuccessProbability = bestProb,
                ExpectedAttempts = chosenExpected,
                CurrencyPricePerUse = exaltPrice,
            };
        }

        if (whittlingRecovery.parentFailureHint is not null)
            exaltStep.FailureAction = whittlingRecovery.parentFailureHint;

        var steps = new List<RecipeStep> { exaltStep };

        if (whittlingRecovery.recoveryStep is not null)
        {
            order++;
            steps.Add(whittlingRecovery.recoveryStep);
        }

        return steps;
    }

    private (RecipeStep? recoveryStep, string? parentFailureHint) CalculateExaltWhittlingRecovery(
        CraftableItem item, GoalMod mod, ModSlotType slotType,
        double hitProb, int expectedAttempts, decimal perAttemptCost, CraftingGoal? fullGoal,
        int recoveryOrder, HashSet<string>? acquiredSoFar = null)
    {
        if (fullGoal is null || expectedAttempts <= 1)
            return (null, null);

        var whittlingOmen = _data.GetOmenByEffect(OmenEffect.ChaosWhittling);
        if (whittlingOmen is null)
            return (null, null);

        var threshold = CalculateWhittlingThreshold(item, fullGoal, acquiredSoFar);
        if (threshold <= 1)
            return (null, null);

        var pool = _data.GetEligibleMods(item, slotType);
        var nonGoalPool = pool.Where(m => m.Family != mod.Family).ToList();
        if (nonGoalPool.Count == 0)
            return (null, null);

        var totalWeight = nonGoalPool.Sum(m => (long)m.Weight);
        var whittleableWeight = nonGoalPool.Where(m => m.RequiredLevel < threshold).Sum(m => (long)m.Weight);
        var pWhittleSafe = totalWeight > 0 ? (double)whittleableWeight / totalWeight : 0;

        if (pWhittleSafe < 0.01)
            return (null, null);

        var whittlingPrice = GetPrice(whittlingOmen.Name);
        var chaosPrice = GetPrice("Chaos Orb");
        var cleanupCost = whittlingPrice + chaosPrice;
        var expectedMisses = Math.Max(0, expectedAttempts - 1);

        var erasureEffect = slotType == ModSlotType.Prefix
            ? OmenEffect.ChaosSuffixErase
            : OmenEffect.ChaosPrefixErase;
        var erasureOmen = _data.GetOmenByEffect(erasureEffect);

        var samesideGoalCount = fullGoal.DesiredMods
            .Count(g => g.ModGroup != mod.ModGroup &&
                        (g.SlotType ?? InferSlotType(item, g)) == slotType);

        bool useErasure = false;
        if (erasureOmen is not null && samesideGoalCount == 0)
        {
            var erasurePrice = GetPrice(erasureOmen.Name);
            var erasureCostPerCycle = erasurePrice + chaosPrice;
            var erasureTotalCost = erasureCostPerCycle * expectedMisses;

            var whittlingTotalCost = (decimal)pWhittleSafe * cleanupCost * expectedMisses;

            if (erasureTotalCost < whittlingTotalCost || pWhittleSafe < 0.8)
                useErasure = true;
        }

        if (useErasure && erasureOmen is not null)
        {
            var erasurePrice = GetPrice(erasureOmen.Name);
            var erasureCostPerCycle = erasurePrice + chaosPrice;
            var erasureTotalCost = erasureCostPerCycle * expectedMisses;
            var protectedSide = slotType == ModSlotType.Prefix ? "suffixes" : "prefixes";

            var recoveryStep = new RecipeStep
            {
                Order = recoveryOrder,
                Action = "Erasure Recovery",
                Goal = $"Remove bad mod after exalt miss ({mod.DisplayText ?? mod.ModGroup})",
                OmenName = erasureOmen.Name,
                Mechanic = $"{erasureOmen.Name} ({erasurePrice:F0}c) + Chaos ({chaosPrice:F0}c) = " +
                           $"{erasureCostPerCycle:F0}c/cycle — rerolls {(slotType == ModSlotType.Prefix ? "prefixes" : "suffixes")}, protects {protectedSide}",
                Type = RecipeStepType.WhittlingRecovery,
                TargetSlotType = slotType,
                IsConditional = true,
                EstimatedCostChaos = erasureTotalCost,
                SuccessProbability = 1.0,
                ExpectedAttempts = expectedMisses,
                CurrencyPricePerUse = chaosPrice,
                OmenPricePerUse = erasurePrice,
            };

            return (recoveryStep, null);
        }

        bool useScopedWhittling = false;
        int scopedThreshold = 0;
        double scopedPWhittleSafe = 0;
        decimal scopedCleanupCost = 0;
        if (erasureOmen is not null && pWhittleSafe < 0.95 && acquiredSoFar is not null)
        {
            var samesideAcquired = new HashSet<string>(
                fullGoal.DesiredMods
                    .Where(g => acquiredSoFar.Contains(g.ModGroup) &&
                                (g.SlotType ?? InferSlotType(item, g)) == slotType)
                    .Select(g => g.ModGroup));

            if (samesideAcquired.Count > 0 || acquiredSoFar.Count == 0)
            {
                scopedThreshold = CalculateWhittlingThreshold(item, fullGoal, samesideAcquired);

                if (scopedThreshold > threshold && scopedThreshold > 1)
                {
                    scopedPWhittleSafe = totalWeight > 0
                        ? (double)nonGoalPool.Where(m => m.RequiredLevel < scopedThreshold).Sum(m => (long)m.Weight) / totalWeight
                        : 0;

                    if (scopedPWhittleSafe > pWhittleSafe)
                    {
                        var erasurePrice = GetPrice(erasureOmen.Name);
                        scopedCleanupCost = whittlingPrice + erasurePrice + chaosPrice;
                        var scopedTotalCost = (decimal)scopedPWhittleSafe * scopedCleanupCost * expectedMisses;
                        var pureTotalCost = (decimal)pWhittleSafe * cleanupCost * expectedMisses;

                        if (scopedPWhittleSafe > pWhittleSafe + 0.1 || (scopedPWhittleSafe >= 0.9 && pWhittleSafe < 0.8))
                            useScopedWhittling = true;
                    }
                }
            }
        }

        if (useScopedWhittling && erasureOmen is not null)
        {
            var erasurePrice = GetPrice(erasureOmen.Name);
            var scopedCostPerCycle = scopedCleanupCost;
            var scopedTotalCost = (decimal)scopedPWhittleSafe * scopedCostPerCycle * expectedMisses;
            var scopedPctLabel = scopedPWhittleSafe >= 0.99 ? "all" : $"{scopedPWhittleSafe:P0}";
            var protectedSide = slotType == ModSlotType.Prefix ? "suffixes" : "prefixes";

            var scopedMechanic =
                $"{whittlingOmen.Name} ({whittlingPrice:F0}c) + {erasureOmen.Name} ({erasurePrice:F0}c) + Chaos ({chaosPrice:F0}c) = " +
                $"{scopedCostPerCycle:F0}c/cycle (scoped to {(slotType == ModSlotType.Prefix ? "prefixes" : "suffixes")} only; " +
                $"mod level < {scopedThreshold}; {scopedPctLabel} of pool)";

            string? scopedParentHint = null;
            if (scopedPWhittleSafe < 0.8)
                scopedParentHint = $"On miss: {1 - scopedPWhittleSafe:P0} of misses need annul/restart instead of whittling.";

            var scopedStep = new RecipeStep
            {
                Order = recoveryOrder,
                Action = "Whittling Recovery",
                Goal = $"Remove bad mod after exalt miss ({mod.DisplayText ?? mod.ModGroup})",
                OmenName = $"{whittlingOmen.Name} + {erasureOmen.Name}",
                Mechanic = scopedMechanic,
                Type = RecipeStepType.WhittlingRecovery,
                TargetSlotType = slotType,
                IsConditional = true,
                EstimatedCostChaos = scopedTotalCost,
                SuccessProbability = scopedPWhittleSafe,
                ExpectedAttempts = expectedMisses,
                CurrencyPricePerUse = chaosPrice,
                OmenPricePerUse = whittlingPrice + erasurePrice,
            };

            if (scopedPWhittleSafe < 0.8)
                scopedStep.FailureAction = $"{1 - scopedPWhittleSafe:P0} of misses produce mods with level >= {scopedThreshold} — cannot whittle safely, need annul or restart.";

            return (scopedStep, scopedParentHint);
        }

        var whittlingCleanupCost = (decimal)pWhittleSafe * cleanupCost * expectedMisses;

        var pctLabel = pWhittleSafe >= 0.99 ? "all" : $"{pWhittleSafe:P0}";
        var mechanic =
            $"{whittlingOmen.Name} ({whittlingPrice:F0}c) + Chaos ({chaosPrice:F0}c) = " +
            $"{cleanupCost:F0}c/cycle (works if mod level < {threshold}; {pctLabel} of pool)";

        string? parentHint = null;
        if (pWhittleSafe < 0.8)
            parentHint = $"On miss: {1 - pWhittleSafe:P0} of misses need annul/restart instead of whittling.";

        var whittlingStep = new RecipeStep
        {
            Order = recoveryOrder,
            Action = "Whittling Recovery",
            Goal = $"Remove bad mod after exalt miss ({mod.DisplayText ?? mod.ModGroup})",
            OmenName = whittlingOmen.Name,
            Mechanic = mechanic,
            Type = RecipeStepType.WhittlingRecovery,
            TargetSlotType = slotType,
            IsConditional = true,
            EstimatedCostChaos = whittlingCleanupCost,
            SuccessProbability = pWhittleSafe,
            ExpectedAttempts = expectedMisses,
            CurrencyPricePerUse = chaosPrice,
            OmenPricePerUse = whittlingPrice,
        };

        if (pWhittleSafe < 0.8)
            whittlingStep.FailureAction = $"{1 - pWhittleSafe:P0} of misses produce mods with level >= {threshold} — cannot whittle safely, need annul or restart.";

        return (whittlingStep, parentHint);
    }

    private List<RecipeStep>? PlanDesecrateCycle(CraftableItem item, GoalMod mod,
        ModSlotType slotType, ref int order, decimal? exaltCostThreshold,
        bool oppositeSideFull = false)
    {
        var omenOfLightPrice = GetPrice("Omen of Light");
        var abyssalEchoesPrice = GetPrice("Omen of Abyssal Echoes");

        var necromancyOmen = GetNecromancyOmen(slotType);
        var necromancyPrice = necromancyOmen is not null ? GetPrice(necromancyOmen.Name) : 0m;

        var targetMod = _data.GetDesecratableModPool(item, slotType)
            .FirstOrDefault(m => m.Group == mod.ModGroup);
        var lichOmen = targetMod?.IsLichExclusive == true ? GetLichTargetingOmen(targetMod.LichType) : null;
        var lichOmenPrice = lichOmen is not null ? GetPrice(lichOmen.Name) : 0m;

        var boneTiers = GetBoneTiers(item);

        RecipeStep? bestStep = null;
        decimal bestCost = decimal.MaxValue;

        foreach (var bone in boneTiers)
        {
            if (item.ItemLevel > bone.MaxIlvl) continue;

            var bonePrice = GetPrice(bone.Name);

            var pool = GetDesecrateCyclePool(item, slotType, bone.MinModLevel, bone.MaxIlvl);

            var targetMods = pool.Where(m => m.Group == mod.ModGroup).ToList();
            if (targetMods.Count == 0) continue;

            var targetWeight = targetMods.Sum(m => m.Weight);
            bool isTargetExclusive = targetMods.All(m => m.IsLichExclusive);
            var exclusiveWeight = pool.Where(m => m.IsLichExclusive).Sum(m => m.Weight);
            var normalWeight = pool.Where(m => !m.IsLichExclusive).Sum(m => m.Weight);

            foreach (var useEchoes in new[] { false, true })
            {
                foreach (var useNecromancy in new[] { false, true })
                {
                    foreach (var useLichOmen in new[] { false, true })
                    {
                        if (useNecromancy && necromancyOmen is null) continue;
                        if (useNecromancy && oppositeSideFull) continue;
                        if (useLichOmen && lichOmen is null) continue;
                        if (useLichOmen && !isTargetExclusive) continue;

                        int reveals = useEchoes ? 6 : 3;

                        double pCycleHit;
                        if (useLichOmen)
                        {
                            var lichTypeWeight = pool.Where(m => m.IsLichExclusive && m.LichType == targetMod!.LichType).Sum(m => m.Weight);
                            if (lichTypeWeight == 0) continue;
                            double pSlot = (double)targetWeight / lichTypeWeight;
                            pCycleHit = 1.0 - Math.Pow(1.0 - pSlot, reveals);
                        }
                        else
                        {
                            pCycleHit = CalculateWellOfSoulsProbability(
                                targetWeight, exclusiveWeight, normalWeight, isTargetExclusive, reveals);
                        }
                        if (pCycleHit <= 0) continue;

                        double pCycleEffective = (useNecromancy || oppositeSideFull) ? pCycleHit : 0.5 * pCycleHit;

                        var echoesPerCycle = useEchoes ? abyssalEchoesPrice : 0m;
                        var necromancyPerCycle = useNecromancy ? necromancyPrice : 0m;
                        var lichOmenPerCycle = useLichOmen ? lichOmenPrice : 0m;
                        var costPerCycle = bonePrice + echoesPerCycle + necromancyPerCycle + lichOmenPerCycle
                            + (decimal)(1.0 - pCycleEffective) * omenOfLightPrice;
                        var expectedCycles = (int)Math.Ceiling(1.0 / pCycleEffective);
                        var totalCost = costPerCycle * ExpectedTrials(pCycleEffective);

                        if (totalCost < bestCost)
                        {
                            bestCost = totalCost;
                            var sideName = slotType.ToString().ToLower();
                            var mechDesc = $"{bone.Name} ({bonePrice:F0}c)";
                            if (bone.MinModLevel.HasValue)
                                mechDesc += $" [min mod lvl {bone.MinModLevel}]";
                            if (useEchoes)
                                mechDesc += $" + Abyssal Echoes ({abyssalEchoesPrice:F0}c, 6 options)";
                            if (useNecromancy)
                                mechDesc += $" + {necromancyOmen!.Name} ({necromancyPrice:F0}c, forces {sideName})";
                            if (useLichOmen)
                                mechDesc += $" + {lichOmen!.Name} ({lichOmenPrice:F0}c, targets {targetMod!.LichType})";
                            mechDesc += $" + Omen of Light ({omenOfLightPrice:F0}c on miss) = ~{costPerCycle:F0}c/cycle × ~{expectedCycles}";
                            if (exaltCostThreshold is null)
                                mechDesc += " [Lich-exclusive]";

                            var omenNames = new List<string>();
                            if (useEchoes) omenNames.Add("Omen of Abyssal Echoes");
                            if (useNecromancy) omenNames.Add(necromancyOmen!.Name);
                            if (useLichOmen) omenNames.Add(lichOmen!.Name);

                            bestStep = new RecipeStep
                            {
                                Order = order,
                                Action = bone.Name,
                                Goal = $"Hit {mod.DisplayText ?? mod.ModGroup}",
                                Mechanic = mechDesc,
                                Type = RecipeStepType.DesecrateCycle,
                                TargetSlotType = slotType,
                                EstimatedCostChaos = totalCost,
                                SuccessProbability = pCycleEffective,
                                ExpectedAttempts = expectedCycles,
                                OmenName = omenNames.Count > 0 ? string.Join(" + ", omenNames) : null,
                            };
                        }
                    }
                }
            }
        }

        if (bestStep is null) return null;

        if (exaltCostThreshold.HasValue && bestCost >= exaltCostThreshold.Value) return null;

        bestStep.Order = order;
        var pMiss = 1.0 - bestStep.SuccessProbability;

        var recoveryStep = new RecipeStep
        {
            Order = order + 1,
            Action = "Omen of Light",
            Goal = "Dismiss & Retry",
            Mechanic = $"On miss ({pMiss:P0}): Annulment + Omen of Light ({omenOfLightPrice:F0}c) removes undesired mod, repeat desecrate",
            Type = RecipeStepType.DesecrateCycleRecovery,
            TargetSlotType = slotType,
            EstimatedCostChaos = 0m,
            SuccessProbability = 1.0,
        };

        order += 2;
        return [bestStep, recoveryStep];
    }

    internal static double CalculateWellOfSoulsProbability(
        int targetWeight, int exclusiveWeight, int normalWeight,
        bool isTargetExclusive, int reveals = 3)
    {
        if (exclusiveWeight == 0)
        {
            if (normalWeight == 0) return 0;
            double pSlot = (double)targetWeight / normalWeight;
            return 1.0 - Math.Pow(1.0 - pSlot, reveals);
        }

        const double exclusiveSlotChance = 0.5;
        int randomSlots = reveals - 1;

        if (isTargetExclusive)
        {
            double pInExclSlot = (double)targetWeight / exclusiveWeight;
            double pMissGuaranteed = 1.0 - pInExclSlot;
            double pMissRandom = 1.0 - exclusiveSlotChance * pInExclSlot;
            return 1.0 - pMissGuaranteed * Math.Pow(pMissRandom, randomSlots);
        }
        else
        {
            double pInNormSlot = normalWeight > 0 ? (double)targetWeight / normalWeight : 0;
            double pMissRandom = 1.0 - (1.0 - exclusiveSlotChance) * pInNormSlot;
            return 1.0 - Math.Pow(pMissRandom, randomSlots);
        }
    }

    private List<ModDefinition> GetDesecrateCyclePool(CraftableItem item, ModSlotType slotType,
        int? minModLevel, int maxIlvl)
    {
        var pool = _data.GetDesecratableModPool(item, slotType);
        var effectiveIlvl = Math.Min(item.ItemLevel, maxIlvl);

        return pool
            .Where(m => m.RequiredLevel <= effectiveIlvl)
            .Where(m => !minModLevel.HasValue || m.RequiredLevel >= minModLevel.Value)
            .ToList();
    }

    private bool IsLichExclusiveMod(CraftableItem item, GoalMod mod, ModSlotType slotType)
    {
        var pool = _data.GetDesecratableModPool(item, slotType);
        var matching = pool.Where(m => m.Group == mod.ModGroup).ToList();
        return matching.Count > 0 && matching.All(m => m.IsLichExclusive);
    }

    private bool HasPendingLichExclusiveGoal(CraftableItem item, CraftingGoal goal,
        HashSet<string>? acquiredSoFar, string? excludingModGroup = null)
    {
        foreach (var goalMod in goal.DesiredMods)
        {
            if (goalMod.ModGroup == excludingModGroup) continue;
            if (acquiredSoFar?.Contains(goalMod.ModGroup) == true) continue;

            var slotType = goalMod.SlotType ?? InferSlotType(item, goalMod);
            if (IsLichExclusiveMod(item, goalMod, slotType))
                return true;
        }

        return false;
    }

    private bool IsEssenceExclusiveMod(CraftableItem item, GoalMod mod, ModSlotType slotType)
    {
        var essenceMods = _data.GetEssenceModsForItem(item);
        return essenceMods.Any(m => m.Group == mod.ModGroup && m.SlotType == slotType);
    }

    private RecipeStep PlanAnnulStep(CraftableItem item, ModSlotType slotType,
        HashSet<string> acquiredSoFar, CraftingGoal fullGoal, ref int order)
    {
        var annulPrice = GetPrice("Orb of Annulment");
        var totalMods = item.TotalMods;

        var goalFamilies = fullGoal.DesiredMods.Select(g => g.Family).ToHashSet();
        var protectedFamilies = new HashSet<string>(acquiredSoFar);
        protectedFamilies.UnionWith(goalFamilies);

        var modsInSlot = slotType == ModSlotType.Prefix ? item.Prefixes : item.Suffixes;
        var nonGoalModsInSlot = modsInSlot.Count(m => !protectedFamilies.Contains(m.Definition.Family));

        double plainProb = totalMods > 0 ? (double)nonGoalModsInSlot / totalMods : 0;

        var omenName = slotType == ModSlotType.Prefix
            ? "Omen of Sinistral Annulment"
            : "Omen of Dextral Annulment";
        var omen = _data.GetOmens().FirstOrDefault(o => o.Name == omenName);
        var omenPrice = omen is not null ? GetPrice(omen.Name) : 0m;

        double omenProb = omen is not null && modsInSlot.Count > 0
            ? (double)nonGoalModsInSlot / modsInSlot.Count
            : 0;

        var plainExpected = plainProb > 0 ? (int)Math.Ceiling(1.0 / plainProb) : 999;
        var omenExpected = omenProb > 0 ? (int)Math.Ceiling(1.0 / omenProb) : 999;
        var plainTotalCost = annulPrice * ExpectedTrials(plainProb);
        var omenTotalCost = (annulPrice + omenPrice) * ExpectedTrials(omenProb);

        bool useOmen = omen is not null && omenProb > 0 && omenTotalCost < plainTotalCost;

        var prob = useOmen ? omenProb : plainProb;
        var expected = useOmen ? omenExpected : plainExpected;
        var cost = useOmen ? omenTotalCost : plainTotalCost;
        var slotName = slotType.ToString().ToLower();

        string annulMechanic;
        if (useOmen)
        {
            var costPerAttempt = annulPrice + omenPrice;
            annulMechanic = $"Annul ({annulPrice:F0}c) + {omenName} ({omenPrice:F0}c) = {costPerAttempt:F0}c/attempt × ~{expected}. Targets {slotName} only.";
        }
        else
        {
            annulMechanic = $"Annul ({annulPrice:F0}c/attempt × ~{expected}), hoping to remove a non-goal {slotName}";
        }

        return new RecipeStep
        {
            Order = order++,
            Action = "Orb of Annulment",
            Goal = $"Clear {slotName} slot",
            OmenName = useOmen ? omenName : null,
            Mechanic = annulMechanic,
            Type = useOmen ? RecipeStepType.OmenAnnul : RecipeStepType.AnnulUnwanted,
            TargetSlotType = slotType,
            EstimatedCostChaos = cost,
            SuccessProbability = prob,
            ExpectedAttempts = expected,
            IsConditional = true,
            FailureAction = "If annul removes a goal mod, restart recipe from scratch",
        };
    }

    private RecipeStep? ConsiderEssencePath(CraftableItem item, GoalMod mod, ref int order, bool force = false,
        ModSlotType? slotType = null, HashSet<string>? acquiredSoFar = null, CraftingGoal? fullGoal = null,
        int projectedPrefixes = -1, int projectedSuffixes = -1,
        bool craftedModifierSlotAvailable = true)
    {
        if (!craftedModifierSlotAvailable) return null;

        var essences = _data.FindEssenceForMod(mod.ModGroup, item.ItemClass);
        if (essences.Count == 0) return null;

        var rareEssences = essences
            .Where(e => e.IsTargetedChaos)
            .Where(e => e.ApplicableItemClasses.Count == 0 ||
                        e.ApplicableItemClasses.Any(c => c.Equals(item.ItemClass, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (rareEssences.Count == 0) return null;

        var bestEssence = rareEssences.OrderBy(e => GetPrice(e.Name)).First();
        var essencePrice = GetPrice(bestEssence.Name);
        var essenceCost = essencePrice;

        if (!force && !_forceEssence)
        {
            var (_, exaltProb, exaltCost) = SelectBestTier(item, mod, CurrencyMechanic.Exalted);
            if (essenceCost >= exaltCost && exaltProb > 0) return null;
        }

        int prefixGoalsAtRisk = 0, suffixGoalsAtRisk = 0;
        bool hasRisk = false;

        if (acquiredSoFar is not null && fullGoal is not null && acquiredSoFar.Count > 0)
        {
            foreach (var group in acquiredSoFar)
            {
                var goalMod = fullGoal.DesiredMods.FirstOrDefault(g => g.ModGroup == group);
                if (goalMod is null) continue;
                var goalSlot = goalMod.SlotType ?? InferSlotType(item, goalMod);
                if (goalSlot == ModSlotType.Prefix) prefixGoalsAtRisk++;
                else suffixGoalsAtRisk++;
            }
            hasRisk = prefixGoalsAtRisk > 0 || suffixGoalsAtRisk > 0;
        }

        int totalGoalsAcquired = prefixGoalsAtRisk + suffixGoalsAtRisk;
        int estimatedPrefixMods, estimatedSuffixMods, estimatedTotalMods;

        if (projectedPrefixes >= 0 && projectedSuffixes >= 0)
        {
            estimatedPrefixMods = Math.Max(projectedPrefixes, prefixGoalsAtRisk);
            estimatedSuffixMods = Math.Max(projectedSuffixes, suffixGoalsAtRisk);
            estimatedTotalMods = estimatedPrefixMods + estimatedSuffixMods;
        }
        else
        {
            estimatedTotalMods = Math.Max(totalGoalsAcquired + 1, 3);
            estimatedPrefixMods = Math.Max(prefixGoalsAtRisk, 1);
            estimatedSuffixMods = Math.Max(suffixGoalsAtRisk, 1);
        }

        string? omenName = null;
        decimal omenCost = 0;

        if (hasRisk)
        {
            var crystallisationOmens = _data.GetOmensForCurrency("Essence");
            var prefixRemovalOmen = crystallisationOmens.FirstOrDefault(o => o.EffectType == OmenEffect.ForcePrefix);
            var suffixRemovalOmen = crystallisationOmens.FirstOrDefault(o => o.EffectType == OmenEffect.ForceSuffix);

            double noOmenSurvival = 1.0 - (double)totalGoalsAcquired / estimatedTotalMods;
            OmenDefinition? bestOmen = null;
            double bestOmenSurvival = noOmenSurvival;

            foreach (var (omen, goalsOnSide, totalOnSide) in new[]
            {
                (prefixRemovalOmen, prefixGoalsAtRisk, estimatedPrefixMods),
                (suffixRemovalOmen, suffixGoalsAtRisk, estimatedSuffixMods),
            })
            {
                if (omen is null) continue;
                double omenSurvival = totalOnSide > 0 ? 1.0 - (double)goalsOnSide / totalOnSide : 1.0;
                if (omenSurvival > bestOmenSurvival)
                {
                    bestOmen = omen;
                    bestOmenSurvival = omenSurvival;
                }
            }

            if (bestOmen is not null)
            {
                var omenPrice = GetPrice(bestOmen.Name);
                omenName = bestOmen.Name;
                omenCost = omenPrice;
                essenceCost += omenCost;
            }
        }

        double survivalBase = 1.0;
        if (hasRisk)
        {
            if (omenName is not null)
            {
                bool omensRemovesPrefix = omenName.Contains("Sinistral", StringComparison.OrdinalIgnoreCase);
                int goalsOnOmenSide = omensRemovesPrefix ? prefixGoalsAtRisk : suffixGoalsAtRisk;
                int totalOnOmenSide = omensRemovesPrefix ? estimatedPrefixMods : estimatedSuffixMods;
                survivalBase = totalOnOmenSide > 0 ? 1.0 - (double)goalsOnOmenSide / totalOnOmenSide : 1.0;
            }
            else
            {
                survivalBase = 1.0 - (double)totalGoalsAcquired / estimatedTotalMods;
            }
        }

        var (_, itemClassModText) = bestEssence.GetModForItemClass(item.ItemClass);
        var mechanicText = $"{bestEssence.Name} ({essencePrice:F0}c) — guaranteed {itemClassModText}, removes 1 random mod";
        if (omenName is not null)
        {
            var removalSide = omenName.Contains("Sinistral", StringComparison.OrdinalIgnoreCase) ? "prefix" : "suffix";
            mechanicText = $"{bestEssence.Name} ({essencePrice:F0}c) + {omenName} ({omenCost:F0}c) " +
                           $"— forces {removalSide} removal, protecting {(removalSide == "prefix" ? "suffix" : "prefix")} goal mods";
        }
        else if (hasRisk)
        {
            mechanicText += $" — WARNING: {totalGoalsAcquired} goal mod(s) at risk of removal";
        }

        return new RecipeStep
        {
            Order = order++,
            Action = bestEssence.Name,
            Goal = $"Guarantee {mod.DisplayText ?? mod.ModGroup}",
            OmenName = omenName,
            Mechanic = mechanicText,
            Type = RecipeStepType.Essence,
            TargetSlotType = slotType,
            EstimatedCostChaos = essenceCost,
            SuccessProbability = survivalBase,
            ExpectedAttempts = 1,
            IsConditional = hasRisk,
            FailureAction = hasRisk
                ? "If essence removes a goal mod, re-exalt the lost mod"
                : null,
            CurrencyPricePerUse = essencePrice,
            OmenPricePerUse = omenCost,
        };
    }

    private RecipeStep? PlanSpamStep(CraftableItem item, GoalMod mod, ref int order, ModSlotType? slotType = null)
    {
        if (slotType.HasValue &&
            (IsLichExclusiveMod(item, mod, slotType.Value) || IsEssenceExclusiveMod(item, mod, slotType.Value)))
            return null;

        var (bestChaos, hitProb, totalCost) = SelectBestTier(item, mod, CurrencyMechanic.Chaos);
        var expectedAttempts = hitProb > 0 ? (int)Math.Ceiling(1.0 / hitProb) : 999;

        return new RecipeStep
        {
            Order = order++,
            Action = bestChaos.Name,
            Goal = $"Hit {mod.DisplayText ?? mod.ModGroup}",
            Mechanic = FormatTierMechanic(bestChaos, hitProb, expectedAttempts),
            Type = RecipeStepType.SpamUntilHit,
            TargetSlotType = slotType,
            EstimatedCostChaos = totalCost,
            SuccessProbability = hitProb,
            ExpectedAttempts = expectedAttempts,
            CurrencyPricePerUse = GetPrice(bestChaos.Name),
        };
    }

    private List<RecipeStep> PlanSecondarySide(CraftableItem item, List<GoalMod> secondaryMods,
        ModSlotType primarySide, CraftingGoal goal, ref bool desecrateUsed, ref int order,
        HashSet<string>? priorAcquired = null,
        int projectedPrefixes = -1, int projectedSuffixes = -1,
        IEnumerable<RecipeStep>? priorSteps = null)
    {
        var result = new List<RecipeStep>();
        if (secondaryMods.Count == 0) return result;

        var secondarySide = primarySide == ModSlotType.Prefix ? ModSlotType.Suffix : ModSlotType.Prefix;
        var acquiredSoFar = new HashSet<string>(priorAcquired ?? []);

        var essenceFirstMods = secondaryMods
            .Where(m => IsEssenceExclusiveMod(item, m, secondarySide))
            .Concat(secondaryMods
                .Where(m => !IsEssenceExclusiveMod(item, m, secondarySide))
                .OrderByDescending(m => GetGoalModLevel(item, m)))
            .ToList();

        int projP = projectedPrefixes;
        int projS = projectedSuffixes;

        foreach (var mod in essenceFirstMods)
        {
            var orderBackup = order;
            var desecrateBackup = desecrateUsed;
            var standardSteps = PlanModAcquisition(item, mod, secondarySide, acquiredSoFar, goal,
                ref desecrateUsed, ref order, oppositeSideFull: true,
                projectedPrefixes: projP, projectedSuffixes: projS,
                craftedModifierSlotAvailable: IsCraftedModifierSlotAvailable(item, CombineSteps(priorSteps, result)));
            var standardCanAcquire = standardSteps.Count > 0;
            var standardCost = standardCanAcquire
                ? standardSteps.Sum(s => s.EstimatedCostChaos)
                : decimal.MaxValue;

            var erasureOrder = orderBackup;
            var erasureStep = PlanErasureSpam(item, mod, secondarySide, ref erasureOrder);

            if (erasureStep is not null)
            {
                var destroyedGoals = goal.DesiredMods
                    .Where(g => acquiredSoFar.Contains(g.ModGroup) &&
                                (g.SlotType ?? InferSlotType(item, g)) == secondarySide)
                    .ToList();

                bool canReacquire = destroyedGoals.All(g =>
                    !IsLichExclusiveMod(item, g, secondarySide));

                if (canReacquire)
                {
                    var reacquireCost = destroyedGoals.Count > 0
                        ? EstimateReacquisitionCost(item, destroyedGoals, secondarySide, goal, desecrateBackup,
                            IsCraftedModifierSlotAvailable(item, CombineSteps(priorSteps, result)))
                        : 0m;
                    var totalErasureCost = erasureStep.EstimatedCostChaos + reacquireCost;

                    if (totalErasureCost < standardCost)
                    {
                        order = erasureOrder;
                        desecrateUsed = desecrateBackup;
                        result.Add(erasureStep);
                        acquiredSoFar.Add(mod.ModGroup);

                        if (destroyedGoals.Count > 0)
                        {
                            foreach (var d in destroyedGoals)
                                acquiredSoFar.Remove(d.ModGroup);
                            foreach (var destroyed in destroyedGoals)
                            {
                                var reacquireSteps = PlanModAcquisition(item, destroyed, secondarySide,
                                    acquiredSoFar, goal, ref desecrateUsed, ref order,
                                    oppositeSideFull: true, forceSlotFull: true,
                                    craftedModifierSlotAvailable: IsCraftedModifierSlotAvailable(item, CombineSteps(priorSteps, result)));
                                result.AddRange(reacquireSteps);
                                acquiredSoFar.Add(destroyed.ModGroup);
                            }
                        }

                        if (projP >= 0 && projS >= 0)
                        {
                            if (secondarySide == ModSlotType.Prefix)
                                projP = item.MaxPrefixes;
                            else
                                projS = item.MaxSuffixes;
                        }
                        continue;
                    }
                }
            }

            if (!standardCanAcquire) continue;

            result.AddRange(standardSteps);
            acquiredSoFar.Add(mod.ModGroup);

            if (projP >= 0 && projS >= 0)
            {
                if (secondarySide == ModSlotType.Prefix)
                    projP = Math.Min(item.MaxPrefixes, projP + 1);
                else
                    projS = Math.Min(item.MaxSuffixes, projS + 1);
            }
        }

        return result;
    }

    private List<RecipeStep> PlanChaosSlam(CraftableItem item, List<GoalMod> secondaryGoals,
        ModSlotType primarySide, CraftingGoal goal, ref int order,
        List<RecipeStep>? priorSteps = null, List<GoalMod>? allGoalMods = null,
        HashSet<string>? priorAcquired = null)
    {
        var result = new List<RecipeStep>();
        var secondarySide = primarySide == ModSlotType.Prefix ? ModSlotType.Suffix : ModSlotType.Prefix;

        var annulPrice = GetPrice("Orb of Annulment");
        int modsToAnnul;
        if (priorSteps is not null && allGoalMods is not null)
        {
            var (projP, projS) = ProjectSlotOccupancy(item, priorSteps, allGoalMods);
            modsToAnnul = Math.Max(0, projP + projS - 2);
        }
        else
        {
            modsToAnnul = 2;
        }
        var annulTotalCost = annulPrice * modsToAnnul;

        result.Add(new RecipeStep
        {
            Order = order++,
            Action = "Orb of Annulment",
            Goal = "Strip to 2 mods: fractured + 1 setup mod",
            Mechanic = $"Annul ({annulPrice:F0}c) x{modsToAnnul}. Fractured mod is immune. " +
                       "Keep 1 non-fractured mod so Chaos can reroll it. " +
                       "All non-fractured pre-chaos goals are treated as lost and replanned after the slam.",
            Type = RecipeStepType.AnnulDown,
            TargetSlotType = primarySide,
            EstimatedCostChaos = annulTotalCost,
            SuccessProbability = 1.0,
            ExpectedAttempts = modsToAnnul,
            CurrencyPricePerUse = annulPrice,
        });

        var rollableGoals = secondaryGoals
            .Where(m =>
            {
                var slot = m.SlotType ?? InferSlotType(item, m);
                return !IsLichExclusiveMod(item, m, slot) && !IsEssenceExclusiveMod(item, m, slot);
            })
            .ToList();
        if (rollableGoals.Count == 0) return result;

        var slamTarget = rollableGoals.OrderBy(m => EstimateHitProbability(item, m)).First();
        var slamStep = PlanSpamStep(item, slamTarget, ref order, slotType: secondarySide);
        if (slamStep is null) return result;

        double slamProb = slamStep.SuccessProbability;
        int slamAttempts = slamProb > 0 ? (int)Math.Ceiling(1.0 / slamProb) : 999;

        slamStep.ExpectedAttempts = slamAttempts;
        slamStep.EstimatedCostChaos = slamStep.CurrencyPricePerUse * ExpectedTrials(slamProb);
        slamStep.Mechanic = $"Chaos slam — replaces the 1 non-fractured mod each use. " +
                            $"Target hardest secondary mod. {FormatTierMechanic(
                                _data.GetCurrencyTiers(CurrencyMechanic.Chaos).First(),
                                slamProb, slamAttempts)}";
        slamStep.Type = RecipeStepType.ChaosSlam;
        result.Add(slamStep);

        string? fracturedModGroup = null;
        if (priorSteps is not null && allGoalMods is not null)
        {
            var fractureStepRef = priorSteps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
            if (fractureStepRef != null)
            {
                var fracturedGoal = allGoalMods.FirstOrDefault(m =>
                    fractureStepRef.Goal.Contains(m.DisplayText ?? m.ModGroup, StringComparison.OrdinalIgnoreCase));
                fracturedModGroup = fracturedGoal?.ModGroup;
            }
        }

        var acquired = new HashSet<string>();
        if (fracturedModGroup != null) acquired.Add(fracturedModGroup);
        acquired.Add(slamTarget.ModGroup);

        var remainingGoals = (allGoalMods ?? secondaryGoals)
            .Where(m => !acquired.Contains(m.ModGroup))
            .ToList();

        if (remainingGoals.Count > 0)
        {
            bool desecrateUsed = item.HasDesecrateMod ||
                CombineSteps(priorSteps, result)
                    .Any(s => s.Type is RecipeStepType.DesecratBlocker or RecipeStepType.DesecrateCycle);

            bool erasureSafe = false;

            int occupiedSlots = 2;
            int maxSlots = item.MaxPrefixes + item.MaxSuffixes;

            int chaosProjP = primarySide == ModSlotType.Prefix ? 1 : 1;
            int chaosProjS = primarySide == ModSlotType.Prefix ? 1 : 1;

            foreach (var mod in remainingGoals)
            {
                var slot = mod.SlotType ?? InferSlotType(item, mod);
                bool slotsAreFull = occupiedSlots >= maxSlots;

                var orderBackup = order;
                var desecrateBackup = desecrateUsed;
                var standardSteps = PlanModAcquisition(item, mod, slot, acquired, goal,
                    ref desecrateUsed, ref order, oppositeSideFull: true, forceSlotFull: slotsAreFull,
                    projectedPrefixes: chaosProjP, projectedSuffixes: chaosProjS,
                    craftedModifierSlotAvailable: IsCraftedModifierSlotAvailable(item, CombineSteps(priorSteps, result)));
                var standardCanAcquire = standardSteps.Count > 0;
                var standardCost = standardCanAcquire
                    ? standardSteps.Sum(s => s.EstimatedCostChaos)
                    : decimal.MaxValue;

                if (erasureSafe && slot != primarySide)
                {
                    var erasureOrder = orderBackup;
                    var erasureStep = PlanErasureSpam(item, mod, slot, ref erasureOrder);
                    if (erasureStep is not null && erasureStep.EstimatedCostChaos < standardCost)
                    {
                        order = erasureOrder;
                        desecrateUsed = desecrateBackup;
                        result.Add(erasureStep);
                        acquired.Add(mod.ModGroup);
                        erasureSafe = false;
                        continue;
                    }
                }

                if (!standardCanAcquire) continue;

                foreach (var step in standardSteps)
                {
                    if (step.Type is RecipeStepType.AnnulUnwanted or RecipeStepType.OmenAnnul)
                        occupiedSlots--;
                    else if (step.Type is RecipeStepType.AugmentSlot or RecipeStepType.DesecrateCycle
                             or RecipeStepType.Essence)
                        occupiedSlots++;
                }

                result.AddRange(standardSteps);
                acquired.Add(mod.ModGroup);
                if (slot == secondarySide) erasureSafe = false;
            }
        }

        return result;
    }

    private double EstimateHitProbability(CraftableItem item, GoalMod mod)
    {
        var slotType = mod.SlotType ?? InferSlotType(item, mod);
        var eligible = _data.GetEligibleMods(item, slotType);
        var target = eligible.FirstOrDefault(m => m.Group == mod.ModGroup);
        if (target is null) return 0;
        var totalWeight = eligible.Sum(m => m.Weight);
        return totalWeight > 0 ? (double)target.Weight / totalWeight : 0;
    }

    private RecipeStep? PlanErasureSpam(CraftableItem item, GoalMod mod,
        ModSlotType secondarySide, ref int order)
    {
        if (IsLichExclusiveMod(item, mod, secondarySide) || IsEssenceExclusiveMod(item, mod, secondarySide))
            return null;

        var erasureEffect = secondarySide == ModSlotType.Suffix
            ? OmenEffect.ChaosSuffixErase
            : OmenEffect.ChaosPrefixErase;
        var erasureOmen = _data.GetOmenByEffect(erasureEffect);
        if (erasureOmen is null) return null;

        var chaosPrice = GetPrice("Chaos Orb");
        var erasurePrice = GetPrice(erasureOmen.Name);
        var costPerAttempt = chaosPrice + erasurePrice;

        var pHit = _engine.ProbabilityOfHitting(item, mod, secondarySide);
        if (pHit <= 0) return null;

        var expectedAttempts = (int)Math.Ceiling(1.0 / pHit);
        var totalCost = costPerAttempt * ExpectedTrials(pHit);

        var sideName = secondarySide == ModSlotType.Prefix ? "prefix" : "suffix";
        return new RecipeStep
        {
            Order = order++,
            Action = "Chaos Orb",
            Goal = $"Hit {mod.DisplayText ?? mod.ModGroup}",
            OmenName = erasureOmen.Name,
            Mechanic = $"Chaos ({chaosPrice:F0}c) + {erasureOmen.Name} ({erasurePrice:F0}c) = {costPerAttempt:F0}c/attempt. " +
                       $"Rerolls {sideName} side only — {pHit:P3} per use, ~{expectedAttempts} attempts.",
            Type = RecipeStepType.ErasureSpam,
            TargetSlotType = secondarySide,
            EstimatedCostChaos = totalCost,
            SuccessProbability = pHit,
            ExpectedAttempts = expectedAttempts,
            CurrencyPricePerUse = chaosPrice,
            OmenPricePerUse = erasurePrice,
        };
    }

    private decimal EstimateReacquisitionCost(CraftableItem item, List<GoalMod> destroyedGoals,
        ModSlotType side, CraftingGoal goal, bool desecrateUsed,
        bool craftedModifierSlotAvailable)
    {
        decimal total = 0;
        var tempAcquired = new HashSet<string>();
        var tempSteps = new List<RecipeStep>();
        var tempDesecrateUsed = desecrateUsed;
        foreach (var destroyed in destroyedGoals)
        {
            int tempOrder = 0;
            bool tempDesecrate = tempDesecrateUsed;
            var steps = PlanModAcquisition(item, destroyed, side,
                tempAcquired, goal, ref tempDesecrate, ref tempOrder,
                oppositeSideFull: true, forceSlotFull: true,
                craftedModifierSlotAvailable: craftedModifierSlotAvailable &&
                    !tempSteps.Any(ConsumesCraftedModifierSlot));
            total += steps.Sum(s => s.EstimatedCostChaos);
            tempSteps.AddRange(steps);
            tempDesecrateUsed = tempDesecrate;
            tempAcquired.Add(destroyed.ModGroup);
        }
        return total;
    }

    private RecipeStep PlanDesecrateDismiss(ModSlotType primarySide, ref int order)
    {
        var omenOfLightPrice = GetPrice("Omen of Light");
        var sideName = primarySide.ToString().ToLower();
        return new RecipeStep
        {
            Order = order++,
            Action = "Omen of Light",
            Goal = $"Dismiss desecrate blocker",
            Mechanic = $"Omen of Light ({omenOfLightPrice:F0}c) — dismiss junk desecrate mod at Well of Souls to free {sideName} slot",
            Type = RecipeStepType.DesecrateDismiss,
            TargetSlotType = primarySide,
            EstimatedCostChaos = omenOfLightPrice,
            SuccessProbability = 1.0,
            ExpectedAttempts = 1,
        };
    }

    private List<RecipeStep> PlanRedesecrate(CraftableItem item, List<GoalMod> goalMods,
        ModSlotType primarySide, HashSet<string> acquiredSoFar,
        ref bool desecrateUsed, ref int order)
    {
        var result = new List<RecipeStep>();

        var targetMod = goalMods
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) == primarySide)
            .Where(m => !acquiredSoFar.Contains(m.ModGroup))
            .OrderBy(m => _engine.ProbabilityOfExalt(item, m))
            .FirstOrDefault();

        if (targetMod is not null)
        {
            var desecrateSteps = PlanDesecrateCycle(item, targetMod, primarySide, ref order,
                exaltCostThreshold: null);
            if (desecrateSteps is not null)
            {
                desecrateUsed = true;
                result.AddRange(desecrateSteps);
                acquiredSoFar.Add(targetMod.ModGroup);
                return result;
            }
        }

        var bones = GetBoneTiers(item)
            .Where(b => item.ItemLevel <= b.MaxIlvl)
            .ToList();
        if (bones.Count == 0) return result;
        var cheapestBone = bones.Min(b => GetPrice(b.Name));
        var cheapestBoneName = bones.OrderBy(b => GetPrice(b.Name)).First().Name;
        var sideName = primarySide.ToString().ToLower();
        desecrateUsed = true;
        result.Add(new RecipeStep
        {
            Order = order++,
            Action = cheapestBoneName,
            Goal = $"Desecrate best available {sideName}",
            Mechanic = $"{cheapestBoneName} ({cheapestBone:F0}c) — choose strongest option from Well of Souls. " +
                       $"Nearly-complete item = small pool, pick from 3.",
            Type = RecipeStepType.DesecrateCycle,
            TargetSlotType = primarySide,
            EstimatedCostChaos = cheapestBone,
            SuccessProbability = 1.0,
            ExpectedAttempts = 1,
        });

        return result;
    }

    private List<RecipeStep> PlanWhittlingCleanup(CraftableItem item, List<RecipeStep> plannedSteps,
        List<GoalMod> goalMods, ModSlotType primarySide, HashSet<string> acquiredSoFar,
        CraftingGoal goal, ref int order)
    {
        var result = new List<RecipeStep>();
        var secondarySide = primarySide == ModSlotType.Prefix ? ModSlotType.Suffix : ModSlotType.Prefix;

        var (projP, projS) = ProjectSlotOccupancy(item, plannedSteps, goalMods);
        var secondarySlots = secondarySide == ModSlotType.Prefix ? projP : projS;

        var acquiredSecondary = goalMods
            .Count(m => (m.SlotType ?? InferSlotType(item, m)) == secondarySide
                        && acquiredSoFar.Contains(m.ModGroup));

        var junkCount = Math.Max(0, secondarySlots - acquiredSecondary);
        if (junkCount <= 0) return result;

        var unacquiredSecondary = goalMods
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) == secondarySide)
            .Where(m => !acquiredSoFar.Contains(m.ModGroup))
            .ToList();
        if (unacquiredSecondary.Count == 0) return result;

        var whittlingThreshold = CalculateWhittlingThreshold(item, goal, acquiredSoFar);
        var whittlingOmen = _data.GetOmenByEffect(OmenEffect.ChaosWhittling);
        var sideName = secondarySide.ToString().ToLower();

        for (int i = 0; i < junkCount && i < unacquiredSecondary.Count; i++)
        {
            bool canWhittle = i == 0 && whittlingOmen is not null && whittlingThreshold > 1;
            if (canWhittle)
            {
                var chaosPrice = GetPrice("Chaos Orb");
                var whittlingPrice = GetPrice(whittlingOmen!.Name);
                var whittlingCost = chaosPrice + whittlingPrice;

                var failureProb = ComputeWhittlingFailureProbability(
                    item, secondarySide, whittlingThreshold, goalMods);
                var isSpamSafe = failureProb == 0.0;
                var successProb = 1.0 - failureProb;

                string mechanic;
                string failureAction;
                if (isSpamSafe)
                {
                    mechanic = $"Chaos ({chaosPrice:F0}c) + {whittlingOmen.Name} ({whittlingPrice:F0}c) = {whittlingCost:F0}c. " +
                               $"Spam-safe: no mods in pool can outrank your desired mods (threshold ilvl {whittlingThreshold}). " +
                               $"Repeat until clean.";
                    failureAction = "Spam-safe — no risk of removing desired mods";
                }
                else
                {
                    mechanic = $"Chaos ({chaosPrice:F0}c) + {whittlingOmen.Name} ({whittlingPrice:F0}c) = {whittlingCost:F0}c. " +
                               $"Removes globally lowest mod-level modifier. " +
                               $"{failureProb:P0} chance a future exalt rolls a mod with ilvl >= {whittlingThreshold} " +
                               $"(your weakest desired mod) — would brick on next whittling pass.";
                    failureAction = $"If Whittling removes a desired mod instead of junk, craft is bricked. " +
                                    $"Failure risk: {failureProb:P0}. Verify mod levels before using.";
                }

                result.Add(new RecipeStep
                {
                    Order = order++,
                    Action = "Chaos Orb",
                    Goal = $"Remove lowest-level junk {sideName}",
                    OmenName = whittlingOmen.Name,
                    Mechanic = mechanic,
                    Type = RecipeStepType.WhittlingCleanup,
                    TargetSlotType = secondarySide,
                    EstimatedCostChaos = whittlingCost,
                    SuccessProbability = successProb,
                    ExpectedAttempts = 1,
                    IsConditional = !isSpamSafe,
                    FailureAction = failureAction,
                });
            }
            else
            {
                result.Add(PlanAnnulStep(item, secondarySide, acquiredSoFar, goal, ref order));
            }
        }

        return result;
    }

    private RecipeStep? ConsiderFracture(CraftableItem item, List<GoalMod> orderedMods,
        List<(decimal cost, GoalMod mod)> fractureCandidates, bool desecrateAvailable,
        bool blockerInPlace, decimal fullRestartCost, ref int order,
        int projectedModCount = 4, bool force = false, bool suggestAlternatives = true)
    {
        if (fractureCandidates.Count == 0 || orderedMods.Count < 2) return null;

        var topCandidate = fractureCandidates[0];
        var hardestCost = topCandidate.cost;

        var fracturePrice = GetPrice("Fracturing Orb");
        int assumedModCount = Math.Max(2, projectedModCount);

        double pLockTarget;
        int fractureExpected;
        decimal costPerAttempt;
        bool useDesecrate = false;

        if (blockerInPlace)
        {
            pLockTarget = 1.0 / (assumedModCount - 1);
            fractureExpected = (int)Math.Ceiling(1.0 / pLockTarget);
            costPerAttempt = fracturePrice;
        }
        else
        {
            double pStandard = 1.0 / assumedModCount;
            int expectedStandard = (int)Math.Ceiling(1.0 / pStandard);
            decimal costStandard = fracturePrice * ExpectedTrials(pStandard);

            double pDesecrate = 1.0 / assumedModCount;
            int expectedDesecrate = (int)Math.Ceiling(1.0 / pDesecrate);
            decimal costDesecrate = decimal.MaxValue;
            decimal cheapestBone = 0;

            if (desecrateAvailable && orderedMods.Count >= 3)
            {
                var fractureBones = GetBoneTiers(item);
                cheapestBone = fractureBones.Min(b => GetPrice(b.Name));
                costDesecrate = (fracturePrice + cheapestBone) * ExpectedTrials(pDesecrate);

                if (costDesecrate < costStandard)
                    useDesecrate = true;
            }

            pLockTarget = useDesecrate ? pDesecrate : pStandard;
            fractureExpected = useDesecrate ? expectedDesecrate : expectedStandard;
            costPerAttempt = useDesecrate ? fracturePrice + cheapestBone : fracturePrice;
        }

        var fractureCostOrbsOnly = costPerAttempt * ExpectedTrials(pLockTarget);

        if (!force && hardestCost <= fractureCostOrbsOnly) return null;

        var continuousExpectedRestarts = (decimal)((1.0 - pLockTarget) / pLockTarget);
        var restartCost = fullRestartCost * continuousExpectedRestarts;
        var expectedFractureCost = fractureCostOrbsOnly + restartCost;

        var targetLabel = topCandidate.mod.DisplayText ?? topCandidate.mod.ModGroup;
        var closeCandidates = new List<string>();
        if (suggestAlternatives)
        {
            var closeThreshold = hardestCost * 0.7m;
            closeCandidates = fractureCandidates
                .Skip(1)
                .Where(c => c.cost >= closeThreshold)
                .Select(c => c.mod.DisplayText ?? c.mod.ModGroup)
                .ToList();
            if (closeCandidates.Count == 0)
            {
                var targetSide = topCandidate.mod.SlotType ?? InferSlotType(item, topCandidate.mod);
                closeCandidates = orderedMods
                    .Where(m => m.ModGroup != topCandidate.mod.ModGroup)
                    .Where(m => (m.SlotType ?? InferSlotType(item, m)) == targetSide)
                    .Select(m => m.DisplayText ?? m.ModGroup)
                    .Take(2)
                    .ToList();
            }
        }
        var goalText = closeCandidates.Count > 0
            ? $"Lock {targetLabel} (or {string.Join(" / ", closeCandidates)})"
            : $"Lock {targetLabel}";

        var mechanic = $"Fracture ({fracturePrice:F0}c/orb × ~{fractureExpected} attempts). " +
                       $"Locks 1 random mod — {pLockTarget:P0} chance of target.";
        if (blockerInPlace)
            mechanic += $" Unrevealed desecrate blocker improves odds to {pLockTarget:P0}.";
        if (!suggestAlternatives)
            mechanic += " Only the named T1 is a success; other fractured mods restart.";
        mechanic += $" Investment before fracture: {fullRestartCost:F0}c." +
                    $" Expected restarts: {fractureExpected - 1} × {fullRestartCost:F0}c = {restartCost:F0}c.";

        return new RecipeStep
        {
            Order = order++,
            Action = "Fracturing Orb",
            Goal = goalText,
            Mechanic = mechanic,
            Type = RecipeStepType.Fracture,
            EstimatedCostChaos = expectedFractureCost,
            SuccessProbability = pLockTarget,
            ExpectedAttempts = fractureExpected,
            CurrencyPricePerUse = fracturePrice,
            IsConditional = true,
            FailureAction = "If fracture locks wrong mod, restart recipe from scratch",
        };
    }

    private void AnalyzeRecoveryPaths(CraftableItem item, List<RecipeStep> steps,
        List<GoalMod> goalMods, CraftingGoal goal)
    {
        var totalRecipeCost = steps.Sum(s => s.EstimatedCostChaos);

        foreach (var step in steps)
        {
            if (!step.IsConditional) continue;

            switch (step.Type)
            {
                case RecipeStepType.Fracture:
                    AnalyzeFractureRecovery(item, step, steps, goalMods, totalRecipeCost);
                    break;

                case RecipeStepType.AnnulUnwanted:
                case RecipeStepType.OmenAnnul:
                    AnalyzeAnnulRecovery(item, step, steps, goalMods, totalRecipeCost);
                    break;

                case RecipeStepType.Essence:
                    AnalyzeEssenceRecovery(item, step, steps, goalMods, totalRecipeCost);
                    break;

                case RecipeStepType.WhittlingCleanup:
                case RecipeStepType.WhittlingRecovery:
                    if (step.SuccessProbability >= 1.0)
                    {
                        step.IsBrick = false;
                        step.RestartCostChaos = null;
                        step.RecoveryCostChaos = null;
                    }
                    else
                    {
                        step.IsBrick = true;
                        step.RestartCostChaos = totalRecipeCost;
                        step.RecoveryCostChaos = null;
                        if (step.Type == RecipeStepType.WhittlingCleanup)
                            step.FailureAction = $"BRICK: {1.0 - step.SuccessProbability:P0} chance Whittling removes a desired mod. " +
                                                 $"Restart cost: {totalRecipeCost:F0}c. Verify mod levels before using.";
                    }
                    break;
            }
        }
    }

    private void AnalyzeFractureRecovery(CraftableItem item, RecipeStep fractureStep,
        List<RecipeStep> allSteps, List<GoalMod> goalMods, decimal totalRecipeCost)
    {
        var restartCost = allSteps
            .Where(s => s.Order <= fractureStep.Order)
            .Sum(s => s.EstimatedCostChaos);
        fractureStep.RestartCostChaos = restartCost;

        var chaosPrice = GetPrice("Chaos Orb");
        var exaltPrice = GetPrice("Exalted Orb");

        var desiredModProbs = goalMods
            .Select(m =>
            {
                var slotType = m.SlotType ?? InferSlotType(item, m);
                return _engine.ProbabilityOfHitting(item, m, slotType);
            })
            .OrderByDescending(p => p)
            .ToList();

        double pRecoveryHit = 0;
        if (desiredModProbs.Count >= 2)
            pRecoveryHit = desiredModProbs[0] * desiredModProbs[1];

        if (pRecoveryHit > 0)
        {
            var chaosExpected = (int)Math.Ceiling(1.0 / pRecoveryHit);
            var chaosCost = chaosPrice * ExpectedTrials(pRecoveryHit);

            var slotsToFill = (item.MaxPrefixes + item.MaxSuffixes) - 2;
            var exaltFillCost = exaltPrice * Math.Max(0, slotsToFill);

            var recoveryCost = chaosCost + exaltFillCost;
            fractureStep.RecoveryCostChaos = recoveryCost;

            var recommendation = recoveryCost < restartCost ? "Recovery cheaper" : "Restart cheaper";
            fractureStep.FailureAction =
                $"If fracture locks wrong mod — {recommendation}. " +
                $"Recovery (chaos spam): ~{recoveryCost:F0}c ({chaosExpected} chaos + {slotsToFill} exalts). " +
                $"Restart: ~{restartCost:F0}c.";
        }
        else
        {
            fractureStep.RecoveryCostChaos = null;
            fractureStep.FailureAction =
                $"If fracture locks wrong mod, restart from scratch (~{restartCost:F0}c). " +
                $"Chaos recovery not viable (probability too low).";
        }
    }

    private void AnalyzeAnnulRecovery(CraftableItem item, RecipeStep annulStep,
        List<RecipeStep> allSteps, List<GoalMod> goalMods, decimal totalRecipeCost)
    {
        annulStep.RestartCostChaos = totalRecipeCost;

        bool targetsPrefix = annulStep.Goal.Contains("prefix", StringComparison.OrdinalIgnoreCase);
        var targetSlot = targetsPrefix ? ModSlotType.Prefix : ModSlotType.Suffix;

        var affectedGoals = goalMods
            .Where(m => (m.SlotType ?? InferSlotType(item, m)) == targetSlot)
            .ToList();

        if (affectedGoals.Count > 0)
        {
            var worstCaseCost = affectedGoals
                .Select(m =>
                {
                    var (_, _, cost) = SelectBestTier(item, m, CurrencyMechanic.Exalted);
                    return cost;
                })
                .Max();

            annulStep.RecoveryCostChaos = worstCaseCost;

            var recommendation = worstCaseCost < totalRecipeCost ? "Re-exalt cheaper" : "Restart cheaper";
            annulStep.FailureAction =
                $"If annul removes a goal mod — {recommendation}. " +
                $"Re-exalt: ~{worstCaseCost:F0}c (worst case). " +
                $"Restart: ~{totalRecipeCost:F0}c.";
        }
        else
        {
            annulStep.RecoveryCostChaos = 0;
            annulStep.FailureAction = "Annul targets non-goal slot — no goal mods at risk.";
        }
    }

    private void AnalyzeEssenceRecovery(CraftableItem item, RecipeStep essenceStep,
        List<RecipeStep> allSteps, List<GoalMod> goalMods, decimal totalRecipeCost)
    {
        var restartCost = allSteps
            .Where(s => s.Order <= essenceStep.Order)
            .Sum(s => s.EstimatedCostChaos);
        essenceStep.RestartCostChaos = restartCost;

        List<GoalMod> affectedGoals;
        if (essenceStep.OmenName is not null)
        {
            bool removesPrefix = essenceStep.OmenName.Contains("Sinistral", StringComparison.OrdinalIgnoreCase);
            var removalSide = removesPrefix ? ModSlotType.Prefix : ModSlotType.Suffix;
            affectedGoals = goalMods
                .Where(m => (m.SlotType ?? InferSlotType(item, m)) == removalSide)
                .ToList();
        }
        else
        {
            affectedGoals = goalMods.ToList();
        }

        if (affectedGoals.Count > 0)
        {
            var worstCaseCost = affectedGoals
                .Select(m =>
                {
                    var (_, _, cost) = SelectBestTier(item, m, CurrencyMechanic.Exalted);
                    return cost;
                })
                .Max();

            essenceStep.RecoveryCostChaos = worstCaseCost;

            var recommendation = worstCaseCost < restartCost ? "Re-exalt cheaper" : "Restart cheaper";
            essenceStep.FailureAction =
                $"If essence removes a goal mod — {recommendation}. " +
                $"Re-exalt: ~{worstCaseCost:F0}c (worst case). " +
                $"Restart: ~{restartCost:F0}c.";
        }
        else
        {
            essenceStep.RecoveryCostChaos = 0;
            essenceStep.FailureAction = "Essence removes non-goal mod — no goal mods at risk.";
        }
    }

    private List<RecipeStep> PlanFillRemaining(CraftableItem item, List<RecipeStep> plannedSteps,
        List<GoalMod> goalMods, ref int order)
    {
        var result = new List<RecipeStep>();

        var (projectedPrefixes, projectedSuffixes) = ProjectSlotOccupancy(item, plannedSteps, goalMods);

        var openPrefixes = Math.Max(0, item.MaxPrefixes - projectedPrefixes);
        var openSuffixes = Math.Max(0, item.MaxSuffixes - projectedSuffixes);
        var totalOpen = openPrefixes + openSuffixes;

        if (totalOpen <= 0) return result;

        var exaltPrice = GetPrice("Exalted Orb");

        result.Add(new RecipeStep
        {
            Order = order++,
            Action = "Exalted Orb",
            Goal = $"Fill {totalOpen} remaining open slot{(totalOpen > 1 ? "s" : "")}",
            Mechanic = $"Exalt slam {openPrefixes} prefix + {openSuffixes} suffix open slots ({exaltPrice:F0}c/exalt × {totalOpen})",
            Type = RecipeStepType.FillRemaining,
            EstimatedCostChaos = exaltPrice * totalOpen,
            SuccessProbability = 1.0,
            ExpectedAttempts = totalOpen,
        });

        return result;
    }

    private static (int prefixes, int suffixes) ProjectSlotOccupancy(
        CraftableItem item, List<RecipeStep> steps, List<GoalMod> goalMods)
    {
        int prefixes = item.Prefixes.Count;
        int suffixes = item.Suffixes.Count;

        foreach (var step in steps)
        {
            switch (step.Type)
            {
                case RecipeStepType.SpamUntilHit:
                    prefixes = item.MaxPrefixes;
                    suffixes = item.MaxSuffixes;
                    break;

                case RecipeStepType.AugmentSlot:
                case RecipeStepType.DesecrateCycle:
                    if (IsTargetingPrefix(step, goalMods))
                        prefixes = Math.Min(item.MaxPrefixes, prefixes + 1);
                    else
                        suffixes = Math.Min(item.MaxSuffixes, suffixes + 1);
                    break;

                case RecipeStepType.DesecratBlocker:
                    if (step.TargetSlotType == ModSlotType.Prefix)
                        prefixes = Math.Min(item.MaxPrefixes, prefixes + 1);
                    else if (step.TargetSlotType == ModSlotType.Suffix)
                        suffixes = Math.Min(item.MaxSuffixes, suffixes + 1);
                    else
                        AddUnspecifiedProjectedMod(item, ref prefixes, ref suffixes);
                    break;

                case RecipeStepType.Essence:
                    if (step.OmenName is not null)
                    {
                        bool removesPrefix = step.OmenName.Contains("Sinistral", StringComparison.OrdinalIgnoreCase);
                        if (removesPrefix)
                            prefixes = Math.Max(0, prefixes - 1);
                        else
                            suffixes = Math.Max(0, suffixes - 1);

                        if (IsTargetingPrefix(step, goalMods))
                            prefixes = Math.Min(item.MaxPrefixes, prefixes + 1);
                        else
                            suffixes = Math.Min(item.MaxSuffixes, suffixes + 1);
                    }
                    break;

                case RecipeStepType.AnnulUnwanted:
                case RecipeStepType.OmenAnnul:
                    if (step.Goal.Contains("prefix", StringComparison.OrdinalIgnoreCase))
                        prefixes = Math.Max(0, prefixes - 1);
                    else
                        suffixes = Math.Max(0, suffixes - 1);
                    break;

                case RecipeStepType.Transmute:
                    if (IsTargetingPrefix(step, goalMods))
                    { prefixes = 1; suffixes = 0; }
                    else
                    { prefixes = 0; suffixes = 1; }
                    break;

                case RecipeStepType.Augment:
                    if (IsTargetingPrefix(step, goalMods))
                        prefixes = Math.Min(item.MaxPrefixes, prefixes + 1);
                    else
                        suffixes = Math.Min(item.MaxSuffixes, suffixes + 1);
                    break;

                case RecipeStepType.Regal:
                    if (IsTargetingPrefix(step, goalMods))
                        prefixes = Math.Min(item.MaxPrefixes, prefixes + 1);
                    else
                        suffixes = Math.Min(item.MaxSuffixes, suffixes + 1);
                    break;

                case RecipeStepType.ErasureSpam:
                    break;

                case RecipeStepType.WhittlingRecovery:
                    break;

                case RecipeStepType.BaseRecovery:
                    break;

                case RecipeStepType.DesecrateDismiss:
                    if (step.Mechanic.Contains("prefix", StringComparison.OrdinalIgnoreCase))
                        prefixes = Math.Max(0, prefixes - 1);
                    else
                        suffixes = Math.Max(0, suffixes - 1);
                    break;

                case RecipeStepType.WhittlingCleanup:
                    if (step.Goal.Contains("prefix", StringComparison.OrdinalIgnoreCase))
                        prefixes = Math.Max(0, prefixes - 1);
                    else
                        suffixes = Math.Max(0, suffixes - 1);
                    break;

                case RecipeStepType.AnnulDown:
                    prefixes = 1;
                    suffixes = 1;
                    break;

                case RecipeStepType.ChaosSlam:
                    prefixes = 1;
                    suffixes = 1;
                    break;

            }
        }

        return (prefixes, suffixes);
    }

    private static void AddUnspecifiedProjectedMod(CraftableItem item, ref int prefixes, ref int suffixes)
    {
        var prefixOpen = prefixes < item.MaxPrefixes;
        var suffixOpen = suffixes < item.MaxSuffixes;

        if (prefixOpen && (!suffixOpen || prefixes <= suffixes))
            prefixes++;
        else if (suffixOpen)
            suffixes++;
    }

    private static bool IsTargetingPrefix(RecipeStep step, List<GoalMod> goalMods)
    {
        if (step.TargetSlotType.HasValue)
            return step.TargetSlotType.Value == ModSlotType.Prefix;
        var matchingGoal = goalMods.FirstOrDefault(g =>
            step.Goal.Contains(g.DisplayText ?? g.ModGroup, StringComparison.OrdinalIgnoreCase));
        if (matchingGoal is not null)
            return (matchingGoal.SlotType ?? ModSlotType.Prefix) == ModSlotType.Prefix;
        if (step.OmenName?.Contains("Sinistral", StringComparison.OrdinalIgnoreCase) == true)
            return true;
        if (step.OmenName?.Contains("Dextral", StringComparison.OrdinalIgnoreCase) == true)
            return false;
        return true;
    }

    internal static void ClassifyStepRisks(List<RecipeStep> steps)
    {
        int segment = 0;
        foreach (var step in steps)
        {
            step.RiskType = step.Type switch
            {
                RecipeStepType.Fracture => StepRiskType.Hard,
                RecipeStepType.AnnulUnwanted => StepRiskType.HardWithRecovery,
                RecipeStepType.OmenAnnul => StepRiskType.HardWithRecovery,
                RecipeStepType.Essence => step.IsConditional ? StepRiskType.HardWithRecovery : StepRiskType.Soft,
                RecipeStepType.WhittlingCleanup => step.SuccessProbability >= 1.0 ? StepRiskType.Soft : StepRiskType.Hard,
                RecipeStepType.WhittlingRecovery => step.SuccessProbability >= 1.0 ? StepRiskType.Soft : StepRiskType.Hard,
                RecipeStepType.AnnulDown => StepRiskType.Soft,
                RecipeStepType.ChaosSlam => StepRiskType.Soft,
                RecipeStepType.BaseRecovery => StepRiskType.Soft,
                _ => StepRiskType.Soft,
            };

            step.CheckpointSegment = segment;

            if (step.Type == RecipeStepType.Fracture)
                segment++;
        }
    }

    internal static void ComputeSurvivalProbabilities(List<RecipeStep> steps)
    {
        foreach (var step in steps)
        {
            if (step.RiskType == StepRiskType.Soft)
            {
                step.SurvivalProbability = 1.0;
                continue;
            }

            switch (step.Type)
            {
                case RecipeStepType.Fracture:
                    step.SurvivalProbability = step.SuccessProbability;
                    break;

                case RecipeStepType.AnnulUnwanted:
                case RecipeStepType.OmenAnnul:
                case RecipeStepType.Essence:
                    var baseSurvival = step.SuccessProbability;

                    if (step.RiskType == StepRiskType.HardWithRecovery
                        && step.RecoveryCostChaos.HasValue
                        && step.RestartCostChaos.HasValue
                        && step.RestartCostChaos.Value > 0)
                    {
                        var recoveryRatio = step.RecoveryCostChaos.Value / step.RestartCostChaos.Value;
                        var recoveryBonus = (1.0 - baseSurvival) * (double)(1 - Math.Min(1m, recoveryRatio));
                        step.SurvivalProbability = Math.Clamp(baseSurvival + recoveryBonus, 0, 1);
                    }
                    else
                    {
                        step.SurvivalProbability = baseSurvival;
                    }
                    break;

                case RecipeStepType.WhittlingCleanup:
                case RecipeStepType.WhittlingRecovery:
                    step.SurvivalProbability = step.SuccessProbability;
                    break;

                default:
                    step.SurvivalProbability = step.SuccessProbability > 0
                        ? step.SuccessProbability
                        : 0.5;
                    break;
            }
        }
    }

    internal static void CalculateRiskAdjustedCosts(List<RecipeStep> steps)
    {
        var segments = steps.GroupBy(s => s.CheckpointSegment).OrderBy(g => g.Key);

        foreach (var segment in segments)
        {
            var segmentSteps = segment.OrderBy(s => s.Order).ToList();

            double survivalProduct = 1.0;
            for (int i = segmentSteps.Count - 1; i >= 0; i--)
            {
                var step = segmentSteps[i];

                step.RiskAdjustedCostChaos = survivalProduct > 0
                    ? step.EstimatedCostChaos / (decimal)survivalProduct
                    : step.EstimatedCostChaos * 999;

                if (step.RiskType != StepRiskType.Soft && step.Type != RecipeStepType.Fracture)
                    survivalProduct *= step.SurvivalProbability;
            }
        }
    }

    internal static CostDistribution SimulateRecipeCost(List<RecipeStep> steps, int runs = 10_000, int? seed = null)
    {
        if (steps.Count == 0)
            return new CostDistribution();

        var rng = seed.HasValue ? new Random(seed.Value) : new Random();
        var costs = new double[runs];

        var stepParams = steps.OrderBy(s => s.Order).Select(s => new StepSimParams
        {
            CostPerAttempt = s.Type == RecipeStepType.WhittlingRecovery
                ? (s.ExpectedAttempts > 0 ? (double)(s.EstimatedCostChaos / s.ExpectedAttempts) : (double)s.EstimatedCostChaos)
                : (s.SuccessProbability > 0 && s.SuccessProbability < 1.0 && s.ExpectedAttempts > 1
                    ? (double)s.EstimatedCostChaos * s.SuccessProbability
                    : (double)s.EstimatedCostChaos),
            SuccessProbability = Math.Clamp(s.SuccessProbability, 0.0001, 1.0),
            IsDeterministic = s.SuccessProbability >= 1.0 || s.ExpectedAttempts <= 1,
            IsConditional = s.Type == RecipeStepType.WhittlingRecovery,
            IsHard = s.RiskType != StepRiskType.Soft && s.Type != RecipeStepType.Fracture,
            SurvivalProbability = s.SurvivalProbability,
            CheckpointSegment = s.CheckpointSegment,
            TotalCost = (double)s.EstimatedCostChaos,
        }).ToArray();

        var segmentGroups = stepParams
            .Select((p, i) => (param: p, index: i))
            .GroupBy(x => x.param.CheckpointSegment)
            .OrderBy(g => g.Key)
            .Select(g => g.Select(x => x.index).ToArray())
            .ToArray();

        for (int run = 0; run < runs; run++)
        {
            double totalCost = 0;

            foreach (var segmentIndices in segmentGroups)
            {
                totalCost += SimulateSegment(stepParams, segmentIndices, rng);
            }

            costs[run] = totalCost;
        }

        Array.Sort(costs);

        return new CostDistribution
        {
            P25 = (decimal)costs[(int)(runs * 0.25)],
            P50 = (decimal)costs[(int)(runs * 0.50)],
            P75 = (decimal)costs[(int)(runs * 0.75)],
            P90 = (decimal)costs[(int)(runs * 0.90)],
            Mean = (decimal)costs.Average(),
        };
    }

    private static double SimulateSegment(StepSimParams[] allParams, int[] indices, Random rng)
    {
        const int maxRestarts = 1000;
        int restarts = 0;
        double cumulativeCost = 0;

        while (restarts < maxRestarts)
        {
            double attemptCost = 0;
            bool restarted = false;
            int lastAttempts = 1;

            foreach (var i in indices)
            {
                var p = allParams[i];

                double stepCost;
                if (p.IsConditional)
                {
                    int misses = Math.Max(0, lastAttempts - 1);
                    stepCost = misses > 0 ? p.CostPerAttempt * misses : 0;
                }
                else if (p.IsDeterministic)
                {
                    stepCost = p.TotalCost;
                    lastAttempts = 1;
                }
                else
                {
                    lastAttempts = SampleGeometric(rng, p.SuccessProbability);
                    stepCost = p.CostPerAttempt * lastAttempts;
                }

                attemptCost += stepCost;

                if (p.IsHard && rng.NextDouble() > p.SurvivalProbability)
                {
                    restarted = true;
                    restarts++;
                    break;
                }
            }

            cumulativeCost += attemptCost;

            if (!restarted)
                return cumulativeCost;
        }

        return cumulativeCost;
    }

    private static int SampleGeometric(Random rng, double p)
    {
        double u = rng.NextDouble();
        if (u <= 0) u = double.Epsilon;
        double logQ = Math.Log(1.0 - p);
        if (logQ >= 0) return 1;
        return Math.Max(1, (int)Math.Ceiling(Math.Log(u) / logQ));
    }

    private record struct StepSimParams
    {
        public double CostPerAttempt;
        public double SuccessProbability;
        public bool IsDeterministic;
        public bool IsConditional;
        public bool IsHard;
        public double SurvivalProbability;
        public int CheckpointSegment;
        public double TotalCost;
    }

    public record CostDistribution
    {
        public decimal P25 { get; init; }
        public decimal P50 { get; init; }
        public decimal P75 { get; init; }
        public decimal P90 { get; init; }
        public decimal Mean { get; init; }
    }

    internal static void RefineWithRiskAdjustedCosts(List<RecipeStep> steps)
    {
        var segments = steps.GroupBy(s => s.CheckpointSegment);
        foreach (var segment in segments)
        {
            var segmentRiskCost = segment.Sum(s => s.RiskAdjustedCostChaos);

            foreach (var step in segment)
            {
                if (step.RiskType == StepRiskType.Soft) continue;
                if (step.Type == RecipeStepType.Fracture) continue;

                step.RestartCostChaos = segmentRiskCost;
            }
        }

        ComputeSurvivalProbabilities(steps);

        CalculateRiskAdjustedCosts(steps);
    }

    private static double CalculateOverallSurvivalRate(List<RecipeStep> steps)
    {
        double rate = 1.0;
        foreach (var step in steps)
        {
            if (step.RiskType != StepRiskType.Soft && step.Type != RecipeStepType.Fracture)
                rate *= step.SurvivalProbability;
        }
        return rate;
    }

    internal static void CalculateStepPercentiles(RecipeStep step)
    {
        if (step.SuccessProbability <= 0 || step.SuccessProbability >= 1.0 || step.ExpectedAttempts <= 1 ||
            step.Type == RecipeStepType.WhittlingRecovery)
        {
            step.P25CostChaos = step.EstimatedCostChaos;
            step.P50CostChaos = step.EstimatedCostChaos;
            step.P75CostChaos = step.EstimatedCostChaos;
            step.P90CostChaos = step.EstimatedCostChaos;
            return;
        }

        var costPerAttempt = step.SuccessProbability > 0 && step.SuccessProbability < 1.0
            ? step.EstimatedCostChaos * (decimal)step.SuccessProbability
            : step.EstimatedCostChaos;
        var p = step.SuccessProbability;
        var logQ = Math.Log(1.0 - p);

        step.P25CostChaos = costPerAttempt * GeometricQuantile(0.25, logQ);
        step.P50CostChaos = costPerAttempt * GeometricQuantile(0.50, logQ);
        step.P75CostChaos = costPerAttempt * GeometricQuantile(0.75, logQ);
        step.P90CostChaos = costPerAttempt * GeometricQuantile(0.90, logQ);
    }

    private static int GeometricQuantile(double q, double logOneMinusP)
    {
        if (logOneMinusP >= 0) return 1;
        return Math.Max(1, (int)Math.Ceiling(Math.Log(1.0 - q) / logOneMinusP));
    }

    private decimal GetPrice(string itemName)
    {
        var price = _data.GetMarketPrice(itemName);
        if (price > 0) return price;
        _missingPrices.Add(itemName);
        return 1m;
    }

    private static decimal ExpectedTrials(double prob) =>
        prob > 0 ? (decimal)(1.0 / prob) : 999m;

    private static bool ItemHasMod(CraftableItem item, GoalMod goal)
    {
        return item.Prefixes.Concat(item.Suffixes)
            .Any(m => CraftedModSatisfiesGoal(m, goal));
    }

    private static bool CraftedModSatisfiesGoal(CraftedMod mod, GoalMod goal)
    {
        if (!mod.Definition.Family.Equals(goal.Family, StringComparison.OrdinalIgnoreCase))
            return false;

        if (goal.SlotType.HasValue && mod.Definition.SlotType != goal.SlotType.Value)
            return false;

        if (goal.MinTier.HasValue && mod.Definition.Tier > goal.MinTier.Value)
            return false;

        if (!goal.MinStatValue.HasValue)
            return true;

        return mod.RolledValues.Any(v => v >= goal.MinStatValue.Value);
    }

    private static string GetBoneSubtype(string itemClass) => itemClass switch
    {
        "Ring" or "Amulet" or "Belt" => "Collarbone",
        "Body Armour" or "Boots" or "Gloves" or "Helmet" or "Shield" => "Rib",
        _ => "Jawbone",
    };

    private (string Name, int? MinModLevel, int MaxIlvl)[] GetBoneTiers(CraftableItem item)
    {
        var subtype = GetBoneSubtype(item.ItemClass);

        string Resolve(string prefix)
        {
            var subtypeName = $"{prefix} {subtype}";
            var price = _data.GetMarketPrice(subtypeName);
            return price > 0 ? subtypeName : $"{prefix} Bone";
        }

        return
        [
            (Resolve("Gnawed"), null, 64),
            (Resolve("Preserved"), null, int.MaxValue),
            (Resolve("Ancient"), (int?)40, int.MaxValue),
        ];
    }

    private OmenDefinition? GetNecromancyOmen(ModSlotType targetSide)
    {
        var effect = targetSide == ModSlotType.Prefix
            ? OmenEffect.SinistralNecromancy
            : OmenEffect.DextralNecromancy;
        return _data.GetOmenByEffect(effect);
    }

    private OmenDefinition? GetLichTargetingOmen(string? lichType) => lichType switch
    {
        "Amanamu" => _data.GetOmenByEffect(OmenEffect.Blackblooded),
        "Kurgal" => _data.GetOmenByEffect(OmenEffect.Liege),
        "Ulaman" => _data.GetOmenByEffect(OmenEffect.Sovereign),
        _ => null,
    };

    private List<RecipeStep> PlanOptionalPoolSlots(CraftableItem item, CraftingGoal goal,
        List<GoalMod> orderedMandatoryMods, HashSet<string> acquiredSoFar,
        List<RecipeStep> existingSteps, ref int order)
    {
        var result = new List<RecipeStep>();

        var (projP, projS) = ProjectSlotOccupancy(item, existingSteps, orderedMandatoryMods);

        foreach (var side in new[] { ModSlotType.Prefix, ModSlotType.Suffix })
        {
            var maxSlots = side == ModSlotType.Prefix ? item.MaxPrefixes : item.MaxSuffixes;
            var occupied = side == ModSlotType.Prefix ? projP : projS;
            var openSlots = maxSlots - occupied;
            if (openSlots <= 0) continue;

            var acquiredFamilies = new HashSet<string>(acquiredSoFar);
            foreach (var m in orderedMandatoryMods)
                acquiredFamilies.Add(m.Family);

            var poolForSide = goal.OptionalPool
                .Where(g => (g.SlotType ?? InferSlotType(item, g)) == side)
                .Where(g => !acquiredFamilies.Contains(g.Family))
                .ToList();
            if (poolForSide.Count == 0) continue;

            var remainingPool = new List<GoalMod>(poolForSide);
            for (int slot = 0; slot < openSlots && remainingPool.Count > 0; slot++)
            {
                var step = PlanOptionalExalt(item, remainingPool, side, ref order);
                result.Add(step);

                if (remainingPool.Count > 1)
                {
                    var eligible = _data.GetEligibleMods(item, side);
                    var bestPoolMod = remainingPool
                        .OrderByDescending(g =>
                            eligible.Where(m => m.Group == g.ModGroup
                                && (!g.MinTier.HasValue || m.Tier <= g.MinTier.Value))
                            .Sum(m => m.Weight))
                        .First();
                    remainingPool.Remove(bestPoolMod);
                }
                else
                {
                    remainingPool.Clear();
                }
            }
        }

        return result;
    }

    private RecipeStep PlanOptionalExalt(CraftableItem item, List<GoalMod> pool,
        ModSlotType slotType, ref int order)
    {
        var tiers = _data.GetCurrencyTiers(CurrencyMechanic.Exalted);
        CurrencyDefinition? bestCurrency = null;
        double bestProb = 0;
        decimal bestCost = decimal.MaxValue;

        foreach (var tier in tiers)
        {
            var eligible = _data.GetEligibleMods(item, slotType, tier.MinModLevel);
            var totalWeight = eligible.Sum(m => m.Weight);
            if (totalWeight == 0) continue;

            double combinedWeight = 0;
            foreach (var poolMod in pool)
            {
                combinedWeight += eligible
                    .Where(m => m.Group == poolMod.ModGroup
                        && (!poolMod.MinTier.HasValue || m.Tier <= poolMod.MinTier.Value))
                    .Sum(m => m.Weight);
            }

            var prob = combinedWeight / totalWeight;
            if (prob <= 0) continue;

            var price = GetPrice(tier.Name);
            var totalCost = price * ExpectedTrials(prob);

            bool isBetter = _optimization == CraftingOptimization.Probability
                ? prob > bestProb
                : totalCost < bestCost;

            if (isBetter)
            {
                bestCurrency = tier;
                bestProb = prob;
                bestCost = totalCost;
            }
        }

        if (bestCurrency is null)
        {
            bestCurrency = tiers.FirstOrDefault(t => t.Tier is null) ?? tiers.First();
            bestProb = 0;
            bestCost = GetPrice(bestCurrency.Name);
        }

        var poolNames = pool.Select(g => g.DisplayText ?? g.ModGroup).ToList();
        var goalText = poolNames.Count <= 3
            ? $"Hit any of: {string.Join(" / ", poolNames)}"
            : $"Hit any of {poolNames.Count} pool mods";

        return new RecipeStep
        {
            Order = order++,
            Action = bestCurrency.Name,
            Goal = goalText,
            Type = RecipeStepType.AugmentSlot,
            TargetSlotType = slotType,
            SuccessProbability = bestProb,
            ExpectedAttempts = bestProb > 0 ? (int)Math.Ceiling(1.0 / bestProb) : 999,
            EstimatedCostChaos = bestCost,
            CurrencyPricePerUse = GetPrice(bestCurrency.Name),
            Mechanic = $"Combined pool probability from {pool.Count} acceptable mods",
        };
    }

    private static string BuildSummary(List<RecipeStep> steps, List<GoalMod> mods)
    {
        var modNames = mods.Select(m => m.DisplayText ?? m.ModGroup);
        var totalCost = steps.Sum(s => s.EstimatedCostChaos);
        return $"{steps.Count}-step recipe targeting {string.Join(", ", modNames)}. " +
               $"Estimated cost: {totalCost:F0}c.";
    }
}
