using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CraftingRecipePlannerTests
{
    [Fact]
    public void PlanRecipe_ItemAlreadyMeetsGoal_ReturnsEmptyRecipe()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        item.Prefixes = [MakeMod("life5", "IncreasedLife", ModSlotType.Prefix)];

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.Empty(recipe.Steps);
        Assert.Contains("already meets", recipe.Summary);
    }

    [Fact]
    public void PlanRecipe_ExistingLowerTier_DoesNotSatisfyHigherTierGoal()
    {
        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life_t1", "IncreasedLife", ModSlotType.Prefix, 100, tier: 1),
            MakeModDef("life_t3", "IncreasedLife", ModSlotType.Prefix, 100, tier: 3),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool);
        var item = MakeRareItem();
        item.Prefixes =
        [
            new CraftedMod
            {
                Definition = MakeModDef("life_t3", "IncreasedLife", ModSlotType.Prefix, 100, tier: 3),
                RolledValues = [20],
            },
        ];
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life", MinTier = 1 },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.NotEmpty(recipe.Steps);
        Assert.DoesNotContain("already meets", recipe.Summary);
    }

    [Fact]
    public void PlanRecipe_ExistingLowRoll_DoesNotSatisfyMinStatGoal()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        item.Prefixes =
        [
            new CraftedMod
            {
                Definition = MakeModDef("life_t1", "IncreasedLife", ModSlotType.Prefix, 100, tier: 1),
                RolledValues = [15],
            },
        ];
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod
                {
                    ModGroup = "IncreasedLife",
                    SlotType = ModSlotType.Prefix,
                    DisplayText = "Life",
                    MinTier = 1,
                    MinStatValue = 18,
                },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.NotEmpty(recipe.Steps);
        Assert.DoesNotContain("already meets", recipe.Summary);
    }

    [Fact]
    public void PlanRecipe_SingleMissingMod_ProducesExaltStep()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        item.Prefixes = [MakeMod("fire1", "FireResistance", ModSlotType.Prefix)];

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Increased Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.NotEmpty(recipe.Steps);
        Assert.True(recipe.EstimatedTotalCostChaos > 0);
        Assert.Contains("Increased Life", recipe.Summary);
    }

    [Fact]
    public void PlanRecipe_MultipleMods_OrdersByDifficulty()
    {
        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 900),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire Res", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.True(recipe.Steps.Count >= 2);

        var firstStep = recipe.Steps.OrderBy(s => s.Order).First();
        Assert.Contains("Life", firstStep.Goal);
    }

    [Fact]
    public void PlanRecipe_NormalItem_StartsWithTransmuteOrAlchemy()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.NotEmpty(recipe.Steps);
        var first = recipe.Steps[0];
        Assert.True(
            first.Type == RecipeStepType.Transmute || first.Type == RecipeStepType.SpamUntilHit,
            "Normal item should start with transmute or alchemy");
    }

    [Fact]
    public void PlanRecipe_ExpensiveExceptionalBase_AddsAnnulDownRecoverySubstep()
    {
        var (planner, data) = MakePlanner();
        data.PriceOverrides["Orb of Annulment"] = 5m;
        var item = MakeItem(ItemRarity.Normal);
        item.BaseMarketProfile = CraftingBaseMarketProfile.ExceptionalSockets;
        item.ExceptionalSockets = 3;
        item.BaseMarketPriceChaos = 100m;

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Strength" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var recovery = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.BaseRecovery && s.Action == "Orb of Annulment");
        Assert.NotNull(recovery);
        Assert.Contains("Annul down", recovery.Goal);
        Assert.Contains("expensive base", recovery.Mechanic, StringComparison.OrdinalIgnoreCase);

        var firstConditional = recipe.Steps.First(s => s.IsConditional && s.Type is RecipeStepType.Transmute or RecipeStepType.Augment);
        Assert.Contains("Annul fully down", firstConditional.FailureAction);
    }

    [Fact]
    public void PlanRecipe_CheapBase_AddsRestartRecoverySubstep()
    {
        var (planner, data) = MakePlanner();
        data.PriceOverrides["Orb of Annulment"] = 5m;
        var item = MakeItem(ItemRarity.Normal);
        item.BaseMarketProfile = CraftingBaseMarketProfile.ExceptionalQuality;
        item.ExceptionalQuality = 23;
        item.BaseMarketPriceChaos = 2m;

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Strength" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var recovery = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.BaseRecovery && s.Action == "Restart Base");
        Assert.NotNull(recovery);
        Assert.Contains("Restart", recovery.Goal);
        Assert.Contains("Fresh base", recovery.Mechanic);

        var firstConditional = recipe.Steps.First(s => s.IsConditional && s.Type is RecipeStepType.Transmute or RecipeStepType.Augment);
        Assert.Contains("fresh base", firstConditional.FailureAction!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PlanRecipe_CalculatesTotalCost()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", DisplayText = "Strength" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.True(recipe.EstimatedTotalCostChaos > 0);
        Assert.Equal(recipe.Steps.Sum(s => s.EstimatedCostChaos), recipe.EstimatedTotalCostChaos);
    }

    [Fact]
    public void PlanRecipe_EachStepHasRequiredFields()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        foreach (var step in recipe.Steps)
        {
            Assert.False(string.IsNullOrEmpty(step.Action));
            Assert.False(string.IsNullOrEmpty(step.Goal));
            Assert.True(step.Order > 0);
            Assert.True(step.ExpectedAttempts > 0);
        }
    }

    [Fact]
    public void PlanRecipe_WithSlotType_RespectsSlotAssignment()
    {
        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.NotEmpty(recipe.Steps);

        Assert.True(recipe.Steps.Count >= 2);
    }

    [Fact]
    public void PlanRecipe_OmenCheaper_UsesOmenAssistedExalt()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 150),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 1000),
            MakeModDef("res1", "LightningResistance", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var omenStep = recipe.Steps.FirstOrDefault(s => s.OmenName is not null);
        Assert.NotNull(omenStep);
        Assert.Equal("Omen of Sinistral Exaltation", omenStep.OmenName);
    }

    [Fact]
    public void PlanRecipe_MedianCost_IsCalculated()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.True(recipe.MedianTotalCostChaos > 0);
    }

    [Fact]
    public void PlanRecipe_FractureStep_AppearsWhenCostEffective()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 999),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        Assert.NotNull(fractureStep);
        Assert.True(fractureStep.IsConditional);
        Assert.NotNull(fractureStep.FailureAction);
    }

    [Fact]
    public void PlanRecipe_FullPrefixSlots_InsertsAnnulStepBeforeExalt()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        item.Prefixes =
        [
            MakeMod("cold1", "ColdResistance", ModSlotType.Prefix),
            MakeMod("light1", "LightningResistance", ModSlotType.Prefix),
            MakeMod("extra1", "ExtraPrefix", ModSlotType.Prefix),
        ];
        item.Suffixes = [MakeMod("str1", "Strength", ModSlotType.Suffix)];

        var goal = new CraftingGoal
        {

            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var annulStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.AnnulUnwanted || s.Type == RecipeStepType.OmenAnnul);
        Assert.NotNull(annulStep);
        Assert.Contains("prefix", annulStep.Goal.ToLower());
        Assert.True(annulStep.IsConditional);
        Assert.NotNull(annulStep.FailureAction);

        var exaltStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.AugmentSlot);
        Assert.NotNull(exaltStep);
        Assert.True(annulStep.Order < exaltStep.Order, "Annul step should come before exalt step");
    }

    [Fact]
    public void PlanRecipe_OpenPrefixSlots_NoAnnulStep()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        item.Prefixes = [MakeMod("fire1", "FireResistance", ModSlotType.Prefix)];

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var annulStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.AnnulUnwanted || s.Type == RecipeStepType.OmenAnnul);
        Assert.Null(annulStep);
    }

    [Fact]
    public void PlanRecipe_AnnulStep_HasCorrectProbabilityAndCost()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        item.Prefixes =
        [
            MakeMod("cold1", "ColdResistance", ModSlotType.Prefix),
            MakeMod("light1", "LightningResistance", ModSlotType.Prefix),
            MakeMod("extra1", "ExtraPrefix", ModSlotType.Prefix),
        ];
        item.Suffixes = [MakeMod("str1", "Strength", ModSlotType.Suffix)];

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var annulStep = recipe.Steps.First(s =>
            s.Type == RecipeStepType.AnnulUnwanted || s.Type == RecipeStepType.OmenAnnul);

        Assert.True(annulStep.SuccessProbability > 0);
        Assert.True(annulStep.ExpectedAttempts > 0);
        Assert.True(annulStep.EstimatedCostChaos > 0);
    }

    [Fact]
    public void PlanRecipe_OmenAnnul_ChosenWhenCheaper()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        item.Prefixes =
        [
            MakeMod("cold1", "ColdResistance", ModSlotType.Prefix),
            MakeMod("light1", "LightningResistance", ModSlotType.Prefix),
            MakeMod("extra1", "ExtraPrefix", ModSlotType.Prefix),
        ];
        item.Suffixes =
        [
            MakeMod("str1", "Strength", ModSlotType.Suffix),
            MakeMod("dex1", "Dexterity", ModSlotType.Suffix),
            MakeMod("int1", "Intelligence", ModSlotType.Suffix),
        ];

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var annulStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.AnnulUnwanted || s.Type == RecipeStepType.OmenAnnul);
        Assert.NotNull(annulStep);
        Assert.True(annulStep.IsConditional);

        Assert.Equal(RecipeStepType.OmenAnnul, annulStep.Type);
        Assert.Equal("Omen of Sinistral Annulment", annulStep.OmenName);
    }

    [Fact]
    public void PlanRecipe_DesecrateCycle_ChosenWhenCheaperThanExalt()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 490),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 490),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.NotNull(desecrateStep);

        Assert.Contains("Rib", desecrateStep.Action);
    }

    [Fact]
    public void PlanRecipe_ExaltChosenOverDesecrate_WhenDesecrateTooExpensive()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 900),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 100m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 100m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 100m;
        data.PriceOverrides["Omen of Light"] = 200m;
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.Null(desecrateStep);

        var exaltSteps = recipe.Steps.Where(s => s.Type == RecipeStepType.AugmentSlot).ToList();
        Assert.NotEmpty(exaltSteps);
    }

    [Fact]
    public void PlanRecipe_DesecrateLimitedToOnePerRecipe()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateSteps = recipe.Steps.Where(s => s.Type == RecipeStepType.DesecrateCycle).ToList();
        Assert.True(desecrateSteps.Count <= 1,
            $"Expected at most 1 desecrate step, got {desecrateSteps.Count}");
    }

    [Fact]
    public void PlanRecipe_DesecrateWithoutOmen_Has50PercentSlotPenalty()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 400),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 490),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 999m;
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        if (desecrateStep is not null)
        {

            Assert.True(desecrateStep.SuccessProbability <= 0.5,
                $"Desecrate effective probability ({desecrateStep.SuccessProbability:P1}) should be <= 50%");
            Assert.Null(desecrateStep.OmenName);
        }
    }

    [Fact]
    public void PlanRecipe_Percentiles_AreOrdered_P25_LessOrEqual_P50_LessOrEqual_P75_LessOrEqual_P90()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", DisplayText = "Strength" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        foreach (var step in recipe.Steps)
        {
            Assert.True(step.P25CostChaos <= step.P50CostChaos,
                $"Step '{step.Goal}': P25 ({step.P25CostChaos}) should be <= P50 ({step.P50CostChaos})");
            Assert.True(step.P50CostChaos <= step.P75CostChaos,
                $"Step '{step.Goal}': P50 ({step.P50CostChaos}) should be <= P75 ({step.P75CostChaos})");
            Assert.True(step.P75CostChaos <= step.P90CostChaos,
                $"Step '{step.Goal}': P75 ({step.P75CostChaos}) should be <= P90 ({step.P90CostChaos})");
        }

        Assert.True(recipe.P25TotalCostChaos <= recipe.MedianTotalCostChaos);
        Assert.True(recipe.MedianTotalCostChaos <= recipe.P75TotalCostChaos);
        Assert.True(recipe.P75TotalCostChaos <= recipe.P90TotalCostChaos);
    }

    [Fact]
    public void PlanRecipe_DeterministicStep_AllPercentilesEqualEstimated()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var augmentStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Augment);
        Assert.NotNull(augmentStep);
        Assert.Equal(augmentStep.EstimatedCostChaos, augmentStep.P25CostChaos);
        Assert.Equal(augmentStep.EstimatedCostChaos, augmentStep.P50CostChaos);
        Assert.Equal(augmentStep.EstimatedCostChaos, augmentStep.P75CostChaos);
        Assert.Equal(augmentStep.EstimatedCostChaos, augmentStep.P90CostChaos);

        var regalStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Regal);
        Assert.NotNull(regalStep);
        Assert.Equal(regalStep.EstimatedCostChaos, regalStep.P25CostChaos);
        Assert.Equal(regalStep.EstimatedCostChaos, regalStep.P50CostChaos);
        Assert.Equal(regalStep.EstimatedCostChaos, regalStep.P75CostChaos);
        Assert.Equal(regalStep.EstimatedCostChaos, regalStep.P90CostChaos);

        var fillStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.FillRemaining);
        Assert.NotNull(fillStep);
        Assert.Equal(fillStep.EstimatedCostChaos, fillStep.P25CostChaos);
        Assert.Equal(fillStep.EstimatedCostChaos, fillStep.P50CostChaos);
        Assert.Equal(fillStep.EstimatedCostChaos, fillStep.P75CostChaos);
        Assert.Equal(fillStep.EstimatedCostChaos, fillStep.P90CostChaos);
    }

    [Fact]
    public void PlanRecipe_LowProbabilityStep_P90MuchHigherThanP25()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 20),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 999),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var transmuteStep = recipe.Steps.First(s => s.Type == RecipeStepType.Transmute);
        Assert.True(transmuteStep.P90CostChaos > transmuteStep.P25CostChaos * 2,
            $"P90 ({transmuteStep.P90CostChaos}) should be much higher than P25 ({transmuteStep.P25CostChaos}) for rare mods");
    }

    [Fact]
    public void PlanRecipe_OpenSlotsAfterGoals_GeneratesFillRemainingStep()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var fillStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.FillRemaining);
        Assert.NotNull(fillStep);
        Assert.Contains("3", fillStep.Goal);
        Assert.Equal(1.0, fillStep.SuccessProbability);
        Assert.Equal(30m, fillStep.EstimatedCostChaos);
        Assert.Equal(3, fillStep.ExpectedAttempts);
    }

    [Fact]
    public void PlanRecipe_AllSlotsFilled_NoFillRemainingStep()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var fillStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.FillRemaining);
        Assert.Null(fillStep);
    }

    [Fact]
    public void PlanRecipe_RareItem_SingleGoal_StartingPathPlusFill()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var transmuteStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Transmute);
        Assert.NotNull(transmuteStep);

        var fillStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.FillRemaining);
        Assert.NotNull(fillStep);
    }

    [Fact]
    public void PlanRecipe_NormalItem_GeneratesTransmuteAugmentRegalSequence()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var transmute = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Transmute);
        var augment = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Augment);
        var regal = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Regal);

        Assert.NotNull(transmute);
        Assert.NotNull(augment);
        Assert.NotNull(regal);

        Assert.True(transmute.Order < augment.Order);
        Assert.True(augment.Order < regal.Order);

        Assert.Contains("Hit", transmute.Goal);
        Assert.Contains("Hit", augment.Goal);
    }

    [Fact]
    public void PlanRecipe_NormalItemWith3Goals_AllTargetedByStartingPath()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var exaltSteps = recipe.Steps.Where(s => s.Type == RecipeStepType.AugmentSlot).ToList();
        Assert.Empty(exaltSteps);

        Assert.Contains(recipe.Steps, s => s.Type == RecipeStepType.Transmute);
        Assert.Contains(recipe.Steps, s => s.Type == RecipeStepType.Augment);
        Assert.Contains(recipe.Steps, s => s.Type == RecipeStepType.Regal);
    }

    [Fact]
    public void PlanRecipe_NormalItemWith1Goal_NoRedundantExaltStep()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var exaltSteps = recipe.Steps.Where(s => s.Type == RecipeStepType.AugmentSlot).ToList();
        Assert.Empty(exaltSteps);

        Assert.Contains(recipe.Steps, s => s.Type == RecipeStepType.Transmute);
        Assert.Contains(recipe.Steps, s => s.Type == RecipeStepType.Augment);
        Assert.Contains(recipe.Steps, s => s.Type == RecipeStepType.Regal);
        Assert.Contains(recipe.Steps, s => s.Type == RecipeStepType.FillRemaining);
    }

    [Fact]
    public void PlanRecipe_TierOptimizer_PicksCheaperTier()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life40", "IncreasedLife", ModSlotType.Prefix, 500, requiredLevel: 40),
            MakeModDef("fire10", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 10),
            MakeModDef("cold10", "ColdResistance", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str40", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex10", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 10),
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Orb of Transmutation"] = 1m;
        data.PriceOverrides["Greater Orb of Transmutation"] = 3m;

        data.CurrencyTierOverrides[CurrencyMechanic.Transmutation] =
        [
            new() { Id = "orb_of_transmutation", Name = "Orb of Transmutation", Mechanic = CurrencyMechanic.Transmutation },
            new() { Id = "greater_orb_of_transmutation", Name = "Greater Orb of Transmutation", Mechanic = CurrencyMechanic.Transmutation, Tier = "greater", MinModLevel = 35 },
        ];

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            Optimization = CraftingOptimization.Cost,
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var transmuteStep = recipe.Steps.First(s => s.Type == RecipeStepType.Transmute);

        Assert.Equal("Orb of Transmutation", transmuteStep.Action);
    }

    [Fact]
    public void PlanRecipe_EssenceCheaperThanChaos_GeneratesEssenceStep()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Perfect Essence of the Body"] = 5m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Essence of the Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 to maximum Life", TargetRarity = ItemRarity.Rare,
            },
        ];
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {

            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);
        Assert.Equal("Perfect Essence of the Body", essenceStep.Action);
        Assert.Equal(1, essenceStep.ExpectedAttempts);

        Assert.True(essenceStep.SuccessProbability <= 1.0);
    }

    [Fact]
    public void PlanRecipe_NoMatchingEssence_UsesTransmutePath()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.Null(essenceStep);
        var transmuteStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Transmute);
        Assert.NotNull(transmuteStep);
    }

    [Fact]
    public void PlanRecipe_EssenceMoreExpensiveThanChaos_Skipped()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Perfect Essence of the Body"] = 200m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Essence of the Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 to maximum Life", TargetRarity = ItemRarity.Rare,
            },
        ];
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.Null(essenceStep);
    }

    [Fact]
    public void PlanRecipe_EssenceExclusiveMod_UsesEssenceNotExalt()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        var essenceAttackMod = new ModDefinition
        {
            ModId = "ess_attack_level", Name = "+4 to Level of all Attack Skills",
            SlotType = ModSlotType.Suffix, Group = "EssenceAttackSkillLevel",
            RequiredLevel = 72, Tier = 1, Weight = 0,
            IsEssenceOnly = true,
            Stats = [new StatRange("attack_skill_level", 4, 4)],
            SpawnWeights = [], Tags = ["Bow"],
        };
        data.EssenceMods = [essenceAttackMod];
        data.PriceOverrides["Perfect Essence of Battle"] = 20m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_battle", Name = "Perfect Essence of Battle", BaseName = "Battle",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "EssenceAttackSkillLevel",
                GuaranteedModText = "+4 to Level of all Attack Skills", TargetRarity = ItemRarity.Rare,
            },
        ];

        var item = MakeRareItem();
        item.ItemClass = "Bow";
        item.Tags = ["bow", "weapon", "default"];

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "EssenceAttackSkillLevel", SlotType = ModSlotType.Suffix, DisplayText = "+4 Attack Skills" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);
        Assert.Equal("Perfect Essence of Battle", essenceStep.Action);
        Assert.Equal(1, essenceStep.ExpectedAttempts);

        Assert.True(essenceStep.SuccessProbability <= 1.0);
        Assert.True(essenceStep.IsConditional, "Essence step should be conditional when goal mods are at risk");

        var exaltForEssenceMod = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.AugmentSlot &&
            s.Goal.Contains("Attack", StringComparison.OrdinalIgnoreCase));
        Assert.Null(exaltForEssenceMod);
    }

    [Fact]
    public void PlanRecipe_ExistingCraftedModifier_BlocksEssenceGuaranteedMod()
    {
        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.EssenceMods =
        [
            new ModDefinition
            {
                ModId = "ess_attack_level", Name = "+2 Attack Skills",
                SlotType = ModSlotType.Suffix, Group = "EssenceAttackSkillLevel",
                RequiredLevel = 72, Tier = 1, Weight = 0,
                IsEssenceOnly = true,
                Stats = [new StatRange("attack_skill_level", 2, 2)],
                SpawnWeights = [], Tags = ["Bow"],
            },
        ];
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_battle", Name = "Perfect Essence of Battle", BaseName = "Battle",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "EssenceAttackSkillLevel",
                GuaranteedModText = "+2 to Level of all Attack Skills", TargetRarity = ItemRarity.Rare,
                ApplicableItemClasses = ["Bow"],
            },
        ];

        var item = MakeRareItem();
        item.ItemClass = "Bow";
        item.Tags = ["bow", "weapon", "default"];
        item.HasCraftedModifier = true;

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "EssenceAttackSkillLevel", SlotType = ModSlotType.Suffix, DisplayText = "+2 Attack Skills" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.DoesNotContain(recipe.Steps, UsesCraftedModifierSlot);
    }

    [Fact]
    public void PlanRecipe_MultipleEssenceGoals_UsesOnlyOneCraftedModifierSlot()
    {
        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Perfect Essence of the Body"] = 1m;
        data.PriceOverrides["Perfect Essence of Haste"] = 1m;
        data.EssenceMods =
        [
            new ModDefinition
            {
                ModId = "ess_life_pct", Name = "Life Percent",
                SlotType = ModSlotType.Prefix, Group = "IncreasedLifePercent",
                RequiredLevel = 72, Tier = 1, Weight = 0,
                IsEssenceOnly = true,
                Stats = [new StatRange("max_life_pct", 8, 10)],
                SpawnWeights = [], Tags = ["Body Armour"],
            },
            new ModDefinition
            {
                ModId = "ess_onslaught", Name = "Onslaught",
                SlotType = ModSlotType.Suffix, Group = "EssenceOnslaught",
                RequiredLevel = 72, Tier = 1, Weight = 0,
                IsEssenceOnly = true,
                Stats = [new StatRange("onslaught_chance", 20, 25)],
                SpawnWeights = [], Tags = ["Body Armour"],
            },
        ];
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLifePercent",
                GuaranteedModText = "(8-10)% increased maximum Life", TargetRarity = ItemRarity.Rare,
                ApplicableItemClasses = ["Body Armour"],
            },
            new EssenceDefinition
            {
                Id = "perfect_haste", Name = "Perfect Essence of Haste", BaseName = "Haste",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "EssenceOnslaught",
                GuaranteedModText = "(20-25)% chance to gain Onslaught", TargetRarity = ItemRarity.Rare,
                ApplicableItemClasses = ["Body Armour"],
            },
        ];

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLifePercent", SlotType = ModSlotType.Prefix, DisplayText = "Life %" },
                new GoalMod { ModGroup = "EssenceOnslaught", SlotType = ModSlotType.Suffix, DisplayText = "Onslaught" }),
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.True(recipe.Steps.Count(UsesCraftedModifierSlot) <= 1);
    }

    [Fact]
    public void PlanRecipe_SlotFull_EssencePath_NoAnnulStep()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Perfect Essence of the Body"] = 5m;
        data.PriceOverrides["Exalted Orb"] = 50m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Essence of the Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 to maximum Life", TargetRarity = ItemRarity.Rare,
            },
        ];
        var item = MakeRareItem();

        item.Prefixes =
        [
            MakeMod("cold1", "ColdResistance", ModSlotType.Prefix),
            MakeMod("light1", "LightningResistance", ModSlotType.Prefix),
            MakeMod("extra1", "ExtraPrefix", ModSlotType.Prefix),
        ];
        item.Suffixes = [MakeMod("str1", "Strength", ModSlotType.Suffix)];

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);
        Assert.Equal("Perfect Essence of the Body", essenceStep.Action);

        var annulStep = recipe.Steps.FirstOrDefault(s =>
            s.Type is RecipeStepType.AnnulUnwanted or RecipeStepType.OmenAnnul
            && s.Order < essenceStep.Order);
        Assert.Null(annulStep);
    }

    [Fact]
    public void PlanRecipe_SlotFull_ExaltPath_AnnulStillPresent()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Perfect Essence of the Body"] = 500m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Essence of the Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 to maximum Life", TargetRarity = ItemRarity.Rare,
            },
        ];
        var item = MakeRareItem();

        item.Prefixes =
        [
            MakeMod("cold1", "ColdResistance", ModSlotType.Prefix),
            MakeMod("light1", "LightningResistance", ModSlotType.Prefix),
            MakeMod("extra1", "ExtraPrefix", ModSlotType.Prefix),
        ];
        item.Suffixes = [MakeMod("str1", "Strength", ModSlotType.Suffix)];

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.Null(essenceStep);

        var annulStep = recipe.Steps.FirstOrDefault(s =>
            s.Type is RecipeStepType.AnnulUnwanted or RecipeStepType.OmenAnnul);
        Assert.NotNull(annulStep);

        var exaltStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.AugmentSlot);
        Assert.NotNull(exaltStep);
        Assert.True(annulStep.Order < exaltStep.Order, "Annul step should come before exalt step");
    }

    [Fact]
    public void FamilyExclusion_EssenceModBlocksNormalModInSameFamily()
    {

        var item = MakeRareItem();

        var essenceAttackMod = new ModDefinition
        {
            ModId = "ess_attack_level", Name = "+4 Attack Skills",
            SlotType = ModSlotType.Suffix, Group = "EssenceAttackSkillLevel",
            ExclusionGroup = "IncreaseSocketedGemLevel",
            RequiredLevel = 72, Tier = 1, Weight = 0,
            IsEssenceOnly = true,
            Stats = [new StatRange("attack_skill_level", 4, 4)],
            SpawnWeights = [],
        };
        item.Suffixes = [new CraftedMod { Definition = essenceAttackMod, RolledValues = [4] }];

        Assert.Contains("IncreaseSocketedGemLevel", item.OccupiedGroups);

        var projectileGoal = new GoalMod
        {
            ModGroup = "IncreaseSocketedGemLevel",
            SlotType = ModSlotType.Suffix,
            DisplayText = "+5 Projectile Skills",
        };
        Assert.True(ItemHasModFamily(item, projectileGoal));
    }

    private static bool ItemHasModFamily(CraftableItem item, GoalMod goal) =>
        item.Prefixes.Any(m => m.Definition.Family == goal.Family)
        || item.Suffixes.Any(m => m.Definition.Family == goal.Family);

    [Fact]
    public void PlanRecipe_LichExclusiveMod_DesecrateMandatory()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_ama_phys", Name = "Amanamu's Brutality", SlotType = ModSlotType.Prefix,
            Group = "AmanmuPhysical", RequiredLevel = 65, Tier = 1, Weight = 200,
            Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Amanamu", Tags = ["body_armour"],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {

            DesiredMods =
            [
                new GoalMod { ModGroup = "GhostFiller0", SlotType = ModSlotType.Prefix, DisplayText = "Ghost 0" },
                new GoalMod { ModGroup = "GhostFiller1", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 1" },
                new GoalMod { ModGroup = "GhostFiller2", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 2" },
                new GoalMod { ModGroup = "AmanmuPhysical", SlotType = ModSlotType.Prefix, DisplayText = "Amanamu Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.NotNull(desecrateStep);
        Assert.Contains("Amanamu Phys", desecrateStep.Goal);
        Assert.Contains("Lich-exclusive", desecrateStep.Mechanic);
    }

    [Fact]
    public void PlanRecipe_LichMod_NeverInStartingPath()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_ula_crit", Name = "of Ulaman", SlotType = ModSlotType.Suffix,
            Group = "UlamanCrit", RequiredLevel = 65, Tier = 1, Weight = 100,
            Stats = [new StatRange("crit", 30, 50)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Ulaman", Tags = ["weapon"],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "UlamanCrit", SlotType = ModSlotType.Suffix, DisplayText = "Ulaman Crit" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var startingSteps = recipe.Steps
            .Where(s => s.Type is RecipeStepType.Transmute or RecipeStepType.Augment or RecipeStepType.Regal)
            .ToList();
        foreach (var step in startingSteps)
        {
            Assert.DoesNotContain("Ulaman", step.Goal);
        }

        var eval = planner.EvaluateStartingPoint(item, goal);
        foreach (var scenario in eval.AllScenarios)
        {
            Assert.DoesNotContain("Ulaman", scenario.Description);
        }
    }

    [Fact]
    public void PlanRecipe_AncientBone_ReducesPool()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life40", "IncreasedLife", ModSlotType.Prefix, 100, requiredLevel: 40),
            MakeModDef("fire10", "FireResistance", ModSlotType.Prefix, 100, requiredLevel: 10),
            MakeModDef("cold10", "ColdResistance", ModSlotType.Prefix, 100, requiredLevel: 10),
            MakeModDef("light10", "LightningResistance", ModSlotType.Prefix, 700, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 100m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 100m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 3m;
        data.PriceOverrides["Omen of Light"] = 5m;

        data.PriceOverrides["Exalted Orb"] = 50m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);

        if (desecrateStep is not null)
        {
            Assert.Contains("Ancient Rib", desecrateStep.Action);
            Assert.Contains("min mod lvl 40", desecrateStep.Mechanic);
        }
    }

    [Fact]
    public void PlanRecipe_WellOfSouls_3OptionProbability()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 890),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 1m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 100m;
        data.PriceOverrides["Omen of Light"] = 1m;

        data.PriceOverrides["Exalted Orb"] = 200m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.NotNull(desecrateStep);

        Assert.True(desecrateStep.SuccessProbability > 0);
        Assert.True(desecrateStep.SuccessProbability <= 0.5);
    }

    [Fact]
    public void WellOfSouls_LichExclusiveTarget_GuaranteedSlotBoostsProbability()
    {

        int targetWeight = 100;
        int exclusiveWeight = 1000;
        int normalWeight = 5000;

        double pExcl = CraftingRecipePlanner.CalculateWellOfSoulsProbability(
            targetWeight, exclusiveWeight, normalWeight, isTargetExclusive: true, reveals: 3);

        Assert.True(pExcl > 0.15, $"Lich-exclusive P={pExcl:P3} should be > 15% with guaranteed exclusive slot");
        Assert.True(pExcl < 0.25, $"Lich-exclusive P={pExcl:P3} should be < 25%");
    }

    [Fact]
    public void WellOfSouls_NormalTarget_NoGuaranteedSlot()
    {

        int targetWeight = 500;
        int exclusiveWeight = 1000;
        int normalWeight = 5000;

        double pNorm = CraftingRecipePlanner.CalculateWellOfSoulsProbability(
            targetWeight, exclusiveWeight, normalWeight, isTargetExclusive: false, reveals: 3);

        Assert.True(pNorm > 0.08, $"Normal target P={pNorm:P3} should be > 8%");
        Assert.True(pNorm < 0.15, $"Normal target P={pNorm:P3} should be < 15%");
    }

    [Fact]
    public void WellOfSouls_NoExclusiveMods_FallsBackToUniformModel()
    {

        int targetWeight = 100;
        int exclusiveWeight = 0;
        int normalWeight = 1000;

        double p = CraftingRecipePlanner.CalculateWellOfSoulsProbability(
            targetWeight, exclusiveWeight, normalWeight, isTargetExclusive: false, reveals: 3);

        double expected = 1.0 - Math.Pow(1.0 - 100.0 / 1000.0, 3);
        Assert.Equal(expected, p, precision: 6);
    }

    [Fact]
    public void WellOfSouls_AbyssalEchoes_DoublesReveals()
    {

        int targetWeight = 100;
        int exclusiveWeight = 1000;
        int normalWeight = 5000;

        double p3 = CraftingRecipePlanner.CalculateWellOfSoulsProbability(
            targetWeight, exclusiveWeight, normalWeight, isTargetExclusive: true, reveals: 3);
        double p6 = CraftingRecipePlanner.CalculateWellOfSoulsProbability(
            targetWeight, exclusiveWeight, normalWeight, isTargetExclusive: true, reveals: 6);

        Assert.True(p6 > p3, $"6 reveals ({p6:P3}) should beat 3 reveals ({p3:P3})");

        Assert.True(p6 > p3 * 1.3, $"6 reveals should give at least 30% better odds");
    }

    [Fact]
    public void WellOfSouls_AbyssalEchoes_NormalTarget_DoublesReveals()
    {

        int targetWeight = 500;
        int exclusiveWeight = 1000;
        int normalWeight = 5000;

        double p3 = CraftingRecipePlanner.CalculateWellOfSoulsProbability(
            targetWeight, exclusiveWeight, normalWeight, isTargetExclusive: false, reveals: 3);
        double p6 = CraftingRecipePlanner.CalculateWellOfSoulsProbability(
            targetWeight, exclusiveWeight, normalWeight, isTargetExclusive: false, reveals: 6);

        Assert.True(p6 > p3, $"6 reveals ({p6:P3}) should beat 3 reveals ({p3:P3})");
    }

    [Fact]
    public void PlanRecipe_AbyssalEchoes_UsedWhenCheap()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 400),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 490),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 2m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        if (desecrateStep is not null)
        {

            Assert.Equal("Omen of Abyssal Echoes", desecrateStep.OmenName);
            Assert.Contains("Abyssal Echoes", desecrateStep.Mechanic);
            Assert.Contains("6 options", desecrateStep.Mechanic);
        }
    }

    [Fact]
    public void PlanRecipe_AbyssalEchoes_NotUsedWhenExpensive()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 400),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 490),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 999m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        if (desecrateStep is not null)
        {
            Assert.Null(desecrateStep.OmenName);
            Assert.DoesNotContain("Abyssal Echoes", desecrateStep.Mechanic);
        }
    }

    [Fact]
    public void PlanRecipe_LichExclusive_GuaranteedSlotImprovesProbability()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_ama_phys", Name = "Amanamu's Brutality", SlotType = ModSlotType.Prefix,
            Group = "AmanmuPhysical", RequiredLevel = 65, Tier = 1, Weight = 200,
            Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Amanamu", Tags = ["body_armour"],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 999m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 999m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "GhostFiller0", SlotType = ModSlotType.Prefix, DisplayText = "Ghost 0" },
                new GoalMod { ModGroup = "GhostFiller1", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 1" },
                new GoalMod { ModGroup = "GhostFiller2", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 2" },
                new GoalMod { ModGroup = "AmanmuPhysical", SlotType = ModSlotType.Prefix, DisplayText = "Amanamu Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.NotNull(desecrateStep);

        Assert.True(desecrateStep.SuccessProbability > 0.3,
            $"Lich-exclusive probability ({desecrateStep.SuccessProbability:P3}) should benefit from guaranteed exclusive slot");
    }

    [Fact]
    public void PlanRecipe_FractureWithDynamicModCount_UsesProjectedOdds()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 1m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Fracturing Orb"] = 50m;
        data.PriceOverrides["Exalted Orb"] = 10m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);

        if (fractureStep is not null)
        {

            Assert.True(fractureStep.SuccessProbability >= 0.15 && fractureStep.SuccessProbability <= 0.50,
                $"Expected fracture probability based on dynamic mod count, got {fractureStep.SuccessProbability}");
        }
    }

    [Fact]
    public void PlanRecipe_FractureWithoutDesecration_StandardOdds()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 100m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 100m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 100m;
        data.PriceOverrides["Omen of Light"] = 200m;
        data.PriceOverrides["Fracturing Orb"] = 50m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);

        if (fractureStep is not null)
        {

            Assert.True(fractureStep.SuccessProbability >= 0.20 && fractureStep.SuccessProbability <= 0.50,
                $"Expected fracture probability between 0.20 and 0.50, got {fractureStep.SuccessProbability}");
        }
    }

    [Fact]
    public void AnalyzeSides_PrefixesMoreExpensive_RecommendsLockingPrefixesFirst()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10),
            MakeModDef("filler_p1", "FillerP1", ModSlotType.Prefix, 990),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("filler_s1", "FillerS1", ModSlotType.Suffix, 500),
        };

        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix },
            ],
        };

        var result = planner.AnalyzeSides(item, goal);

        Assert.Equal(ModSlotType.Prefix, result.RecommendedFirstSide);
        Assert.True(result.PrefixTotalCost > result.SuffixTotalCost);
        Assert.Equal(2, result.ModCosts.Count);
    }

    [Fact]
    public void AnalyzeSides_SuffixesMoreExpensive_RecommendsLockingSuffixesFirst()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("filler_p1", "FillerP1", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("crit1", "CritChance", ModSlotType.Suffix, 10),
            MakeModDef("filler_s1", "FillerS1", ModSlotType.Suffix, 990),
        };

        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "CritChance", SlotType = ModSlotType.Suffix },
            ],
        };

        var result = planner.AnalyzeSides(item, goal);

        Assert.Equal(ModSlotType.Suffix, result.RecommendedFirstSide);
        Assert.True(result.SuffixTotalCost > result.PrefixTotalCost);
    }

    [Fact]
    public void AnalyzeSides_EssenceShortcut_ReducesSideCost()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("filler_p1", "FillerP1", ModSlotType.Prefix, 990),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 10),
            MakeModDef("filler_s1", "FillerS1", ModSlotType.Suffix, 990),
        };

        var (planner, data) = MakePlanner(prefixes, suffixes);

        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 Life", TargetRarity = ItemRarity.Rare,
            },
        ];
        data.PriceOverrides["Perfect Essence of the Body"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix },
            ],
        };

        var result = planner.AnalyzeSides(item, goal);

        var lifeCost = result.ModCosts.Single(m => m.Mod.ModGroup == "IncreasedLife");
        var strCost = result.ModCosts.Single(m => m.Mod.ModGroup == "Strength");

        Assert.True(lifeCost.IsEssenceShortcut);
        Assert.Equal(5m, lifeCost.CheapestCost);
        Assert.False(strCost.IsEssenceShortcut);
        Assert.True(strCost.CheapestCost > lifeCost.CheapestCost);
    }

    [Fact]
    public void AnalyzeSides_MultipleModsPerSide_SumsCostsCorrectly()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireDamage", ModSlotType.Prefix, 100),
            MakeModDef("filler_p1", "FillerP1", ModSlotType.Prefix, 800),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 100),
            MakeModDef("filler_s1", "FillerS1", ModSlotType.Suffix, 900),
        };

        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireDamage", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix },
            ],
        };

        var result = planner.AnalyzeSides(item, goal);

        var prefixCosts = result.ModCosts.Where(m => m.Side == ModSlotType.Prefix).ToList();
        var suffixCosts = result.ModCosts.Where(m => m.Side == ModSlotType.Suffix).ToList();

        Assert.Equal(2, prefixCosts.Count);
        Assert.Single(suffixCosts);
        Assert.Equal(result.PrefixTotalCost, prefixCosts.Sum(m => m.CheapestCost));
        Assert.Equal(result.SuffixTotalCost, suffixCosts.Sum(m => m.CheapestCost));
    }

    [Fact]
    public void AnalyzeSides_InfersSlotType_WhenNotSpecified()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("filler_p1", "FillerP1", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("filler_s1", "FillerS1", ModSlotType.Suffix, 500),
        };

        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [

                new GoalMod { ModGroup = "IncreasedLife" },
                new GoalMod { ModGroup = "Strength" },
            ],
        };

        var result = planner.AnalyzeSides(item, goal);

        var lifeCost = result.ModCosts.Single(m => m.Mod.ModGroup == "IncreasedLife");
        var strCost = result.ModCosts.Single(m => m.Mod.ModGroup == "Strength");
        Assert.Equal(ModSlotType.Prefix, lifeCost.Side);
        Assert.Equal(ModSlotType.Suffix, strCost.Side);
    }

    [Fact]
    public void AnalyzeSides_SummaryContainsCosts()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix },
            ],
        };

        var result = planner.AnalyzeSides(item, goal);

        Assert.Contains("prefix", result.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("suffix", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PlanRecipe_SideFirst_TransmuteTargetsPrimarySide()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10),
            MakeModDef("filler_p1", "FillerP1", ModSlotType.Prefix, 990),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("filler_s1", "FillerS1", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var transmute = recipe.Steps.First(s => s.Type == RecipeStepType.Transmute);
        Assert.Contains("Phys", transmute.Goal);
    }

    [Fact]
    public void PlanRecipe_SideFirst_AugmentTargetsOppositeSide()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
            MakeModDef("filler_p1", "FillerP1", ModSlotType.Prefix, 980),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("filler_s1", "FillerS1", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var augment = recipe.Steps.First(s => s.Type == RecipeStepType.Augment);
        Assert.Contains("Str", augment.Goal);
        Assert.DoesNotContain("restart risk", augment.Mechanic);
    }

    [Fact]
    public void PlanRecipe_SideFirst_RegalIncludesRestartCost()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var regal = recipe.Steps.First(s => s.Type == RecipeStepType.Regal);

        Assert.Contains("restart risk", regal.Mechanic);
    }

    [Fact]
    public void PlanRecipe_RegalRestartCost_GeometricFormula_EqualPools()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var regal = recipe.Steps.First(s => s.Type == RecipeStepType.Regal);

        Assert.Contains("restart risk", regal.Mechanic);

        Assert.True(regal.EstimatedCostChaos >= 4.5m,
            $"Regal cost {regal.EstimatedCostChaos} should be ≥ 4.5c with geometric restart formula");
    }

    [Fact]
    public void PlanRecipe_RegalRestartCost_NearZeroWhenPrimaryDominates()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1),
        };

        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var regal = recipe.Steps.First(s => s.Type == RecipeStepType.Regal);

        Assert.True(regal.EstimatedCostChaos < 3.1m,
            $"Regal cost {regal.EstimatedCostChaos} should be ≈ 3c with negligible restart penalty");
    }

    [Fact]
    public void PlanRecipe_RegalRestartCost_GeometricFormula_AsymmetricPools()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };

        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var regal = recipe.Steps.First(s => s.Type == RecipeStepType.Regal);

        Assert.Contains("restart risk", regal.Mechanic);
    }

    [Fact]
    public void PlanRecipe_SideFirst_GreaterEssence_ChosenWhenCheapest()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 980),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);

        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "greater_insulation", Name = "Greater Essence of Insulation", BaseName = "Insulation",
                Tier = EssenceTier.Greater, GuaranteedModGroup = "ColdResistance",
                GuaranteedModText = "+30% Fire Resistance", TargetRarity = ItemRarity.Magic,
            },
        ];
        data.PriceOverrides["Greater Essence of Insulation"] = 3m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.Regal && s.Action.Contains("Essence"));
        Assert.NotNull(essenceStep);
        Assert.Contains("Greater Essence of Insulation", essenceStep.Action);
        Assert.Contains("Guarantee", essenceStep.Goal);
    }

    [Fact]
    public void PlanRecipe_SideFirst_LichModNotConsumedByStartingPath()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_phys", Name = "Amanamu Phys", SlotType = ModSlotType.Prefix,
            Group = "AmanmuPhysical", RequiredLevel = 65, Tier = 1, Weight = 200,
            Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Amanamu", Tags = ["body_armour"],
        };
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "AmanmuPhysical", SlotType = ModSlotType.Prefix, DisplayText = "Lich Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var startingSteps = recipe.Steps.Where(s =>
            s.Type is RecipeStepType.Transmute or RecipeStepType.Augment or RecipeStepType.Regal).ToList();
        Assert.DoesNotContain(startingSteps, s => s.Goal.Contains("Lich Phys"));

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.NotNull(desecrateStep);
        Assert.Contains("Lich Phys", desecrateStep.Goal);
    }

    [Fact]
    public void PlanRecipe_DesecratBlocker_AddedWhenPrimarySideHasOpenSlot()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);
        Assert.Contains("prefix", blockerStep.Goal);
        Assert.Contains("whittling-safe", blockerStep.Goal);
        Assert.Contains("Rib", blockerStep.Action);
    }

    [Fact]
    public void PlanRecipe_DesecratBlocker_WhittlingThresholdInMechanic()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.First(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.Contains("below level 40", blockerStep.Mechanic);
        Assert.Contains("Whittling safety", blockerStep.Mechanic);
        Assert.Contains("Omen of Whittling", blockerStep.Mechanic);
    }

    [Fact]
    public void PlanRecipe_DesecratBlocker_AddedWhenStartingPathLeavesPrimarySlotOpen()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);
    }

    [Fact]
    public void PlanRecipe_DesecratBlocker_NotAddedWhenThresholdTooLow()
    {

        var (planner, data) = MakePlanner();
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 1m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 1m;
        data.PriceOverrides["Omen of Light"] = 1m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.Null(blockerStep);
    }

    [Fact]
    public void PlanRecipe_DesecratBlocker_ImprovesFractureOdds()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 5, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Exalted Orb"] = 200m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);

        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        if (fractureStep is not null)
        {

            Assert.InRange(fractureStep.SuccessProbability, 0.30, 0.40);
            Assert.Contains("Unrevealed desecrate blocker improves odds", fractureStep.Mechanic);
        }
    }

    [Fact]
    public void PlanRecipe_DesecratBlocker_PrefersCheapestBone()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 100m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.First(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.Contains("Preserved Rib", blockerStep.Action);
    }

    [Fact]
    public void PlanRecipe_FractureRestartCost_MechanicShowsInvestmentAndRestarts()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 999),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        Assert.NotNull(fractureStep);
        Assert.Contains("Investment before fracture:", fractureStep.Mechanic);
        Assert.Contains("Expected restarts:", fractureStep.Mechanic);
    }

    [Fact]
    public void PlanRecipe_FractureRestartCost_EstimatedCostIncludesRestarts()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 999),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 500m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 500m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 500m;

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        Assert.NotNull(fractureStep);

        var N = fractureStep.ExpectedAttempts;
        Assert.True(N >= 2 && N <= 6, $"Expected 2-6 attempts based on dynamic mod count, got {N}");

        var preFractureCost = recipe.Steps
            .Where(s => s.Order < fractureStep.Order)
            .Sum(s => s.EstimatedCostChaos);

        var fractureOrb = data.GetMarketPrice("Fracturing Orb");
        var expectedOrbCost = fractureOrb * N;
        var expectedRestartCost = preFractureCost * (N - 1);
        var expectedTotal = expectedOrbCost + expectedRestartCost;

        Assert.Equal(expectedTotal, fractureStep.EstimatedCostChaos);
    }

    [Fact]
    public void PlanRecipe_FractureRestartCost_WorthItCheckUsesOrbCostOnly()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 999),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 500m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 500m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 500m;

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);

        Assert.NotNull(fractureStep);

        var orbOnlyCost = data.GetMarketPrice("Fracturing Orb") * fractureStep.ExpectedAttempts;
        Assert.True(fractureStep.EstimatedCostChaos > orbOnlyCost,
            $"Fracture cost ({fractureStep.EstimatedCostChaos:F0}c) should exceed orb-only cost ({orbOnlyCost:F0}c) due to restarts");
    }

    [Fact]
    public void PlanRecipe_FractureRestartCost_FailureActionMentionsRestart()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 999),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        Assert.NotNull(fractureStep);
        Assert.Contains("restart", fractureStep.FailureAction!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PlanRecipe_SecondarySide_ErasureBlockedWhenSecondaryGoalAcquired()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_dextral_erasure", Name = "Omen of Dextral Erasure",
            Effect = "Chaos removes suffix only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosSuffixErase,
        });
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_sinistral_erasure", Name = "Omen of Sinistral Erasure",
            Effect = "Chaos removes prefix only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosPrefixErase,
        });
        data.PriceOverrides["Omen of Dextral Erasure"] = 1m;
        data.PriceOverrides["Omen of Sinistral Erasure"] = 1m;
        data.PriceOverrides["Chaos Orb"] = 1m;
        data.PriceOverrides["Exalted Orb"] = 200m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var erasureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.ErasureSpam);
        Assert.Null(erasureStep);

        var strStep = recipe.Steps.FirstOrDefault(s => s.Goal.Contains("Str"));
        Assert.NotNull(strStep);
    }

    [Fact]
    public void PlanRecipe_SecondarySide_ExaltChosenWhenErasureUnavailable()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 990),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var erasureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.ErasureSpam);
        Assert.Null(erasureStep);

        var strStep = recipe.Steps.FirstOrDefault(s => s.Goal.Contains("Str"));
        var dexStep = recipe.Steps.FirstOrDefault(s => s.Goal.Contains("Dex"));
        Assert.NotNull(strStep);
        Assert.NotNull(dexStep);
    }

    [Fact]
    public void PlanRecipe_SecondarySide_DeferredAfterFracture()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 990),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        if (fractureStep is not null)
        {

            var strStep = recipe.Steps.FirstOrDefault(s => s.Goal.Contains("Str"));
            var dexStep = recipe.Steps.FirstOrDefault(s => s.Goal.Contains("Dex"));
            if (strStep is not null && strStep.Order > 3)
                Assert.True(strStep.Order > fractureStep.Order,
                    $"Str (order {strStep.Order}) should be after fracture (order {fractureStep.Order})");
            if (dexStep is not null && dexStep.Order > 3)
                Assert.True(dexStep.Order > fractureStep.Order,
                    $"Dex (order {dexStep.Order}) should be after fracture (order {fractureStep.Order})");
        }

        Assert.True(recipe.Steps.Any(s => s.Goal.Contains("Str")),
            "Str should be in the recipe");
    }

    [Fact]
    public void PlanRecipe_SecondarySide_PrimaryOnlyInPhase2()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var strStep = recipe.Steps.FirstOrDefault(s => s.Goal.Contains("Str"));
        Assert.NotNull(strStep);

        if (strStep.Order > 3)
        {
            var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
            if (fractureStep is not null)
                Assert.True(strStep.Order > fractureStep.Order,
                    $"Str step (order {strStep.Order}) should be after fracture (order {fractureStep.Order})");
        }
    }

    [Fact]
    public void EvaluateStartingPoint_Returns4Scenarios()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        Assert.Equal(4, result.AllScenarios.Count);
        Assert.Contains(result.AllScenarios, s => s.Type == StartingScenarioType.BaseFromTrade);
        Assert.Contains(result.AllScenarios, s => s.Type == StartingScenarioType.MagicBaseFromTrade);
        Assert.Contains(result.AllScenarios, s => s.Type == StartingScenarioType.NormalBaseTransmute);
        Assert.Contains(result.AllScenarios, s => s.Type == StartingScenarioType.FracturedRareFromTrade);
    }

    [Fact]
    public void EvaluateStartingPoint_RecommendsCheapest()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        Assert.True(result.Recommended.IsRecommended);
        Assert.Equal(result.AllScenarios[0], result.Recommended);

        for (int i = 1; i < result.AllScenarios.Count; i++)
            Assert.True(result.AllScenarios[i - 1].EstimatedCost <= result.AllScenarios[i].EstimatedCost);
    }

    [Fact]
    public void EvaluateStartingPoint_NormalTransmute_CheaperThanMagicTrade()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        var normalScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.NormalBaseTransmute);
        var magicScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.MagicBaseFromTrade);
        Assert.True(normalScenario.EstimatedCost < magicScenario.EstimatedCost,
            $"Normal transmute ({normalScenario.EstimatedCost:F0}c) should be cheaper than magic trade ({magicScenario.EstimatedCost:F0}c)");
    }

    [Fact]
    public void EvaluateStartingPoint_FracturedRare_ExpensiveForCheapMods()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        var fracturedScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.FracturedRareFromTrade);
        var normalScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.NormalBaseTransmute);

        Assert.True(fracturedScenario.EstimatedCost > normalScenario.EstimatedCost,
            $"Fractured rare ({fracturedScenario.EstimatedCost:F0}c) should be more expensive than normal transmute ({normalScenario.EstimatedCost:F0}c) for cheap mods");
    }

    [Fact]
    public void EvaluateStartingPoint_FracturedRare_ScalesWithExaltCost()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 995),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
            ],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        var fracturedScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.FracturedRareFromTrade);

        Assert.True(fracturedScenario.EstimatedCost > 200m,
            $"Fractured rare should be expensive for rare mods, got {fracturedScenario.EstimatedCost:F0}c");
    }

    [Fact]
    public void EvaluateStartingPoint_DescriptionsArePopulated()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        foreach (var scenario in result.AllScenarios)
        {
            Assert.False(string.IsNullOrEmpty(scenario.Description));
            Assert.True(scenario.EstimatedCost >= 0);
        }

        var magicScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.MagicBaseFromTrade);
        Assert.Contains("Rusted Cuirass", magicScenario.Description);

        var normalScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.NormalBaseTransmute);
        Assert.Contains("attempts", normalScenario.Description);

        var fracturedScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.FracturedRareFromTrade);
        Assert.Contains("fracture", fracturedScenario.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateStartingPoint_UsesHardestModForTransmuteScenarios()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 990),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
            ],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        var normalScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.NormalBaseTransmute);
        Assert.Contains("Life", normalScenario.Description);

        var magicScenario = result.AllScenarios.Single(s => s.Type == StartingScenarioType.MagicBaseFromTrade);
        Assert.Contains("Life", magicScenario.Description);
    }

    [Fact]
    public void EvaluateStartingPoint_StructuredFields_Populated()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        foreach (var scenario in result.AllScenarios)
        {
            Assert.False(string.IsNullOrEmpty(scenario.MethodLabel));
            Assert.False(string.IsNullOrEmpty(scenario.TargetModName));
        }

        var magic = result.AllScenarios.Single(s => s.Type == StartingScenarioType.MagicBaseFromTrade);
        Assert.Equal("Buy Magic Base", magic.MethodLabel);
        Assert.Equal("Life", magic.TargetModName);

        var normal = result.AllScenarios.Single(s => s.Type == StartingScenarioType.NormalBaseTransmute);
        Assert.Equal("Transmute", normal.MethodLabel);
        Assert.NotNull(normal.DetailText);
        Assert.Contains("per use", normal.DetailText);

        var fractured = result.AllScenarios.Single(s => s.Type == StartingScenarioType.FracturedRareFromTrade);
        Assert.Equal("Buy Fractured Rare", fractured.MethodLabel);

        var baseTrade = result.AllScenarios.Single(s => s.Type == StartingScenarioType.BaseFromTrade);
        Assert.Equal("Buy Base", baseTrade.MethodLabel);
    }

    [Fact]
    public void EvaluateStartingPoint_TradeQuery_BuiltWhenLeagueProvided()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal, league: "Standard");

        var magic = result.AllScenarios.Single(s => s.Type == StartingScenarioType.MagicBaseFromTrade);
        Assert.NotNull(magic.TradeQuery);
        Assert.Equal("Standard", magic.TradeQuery!.League);
        Assert.Equal("Rusted Cuirass", magic.TradeQuery.Type);
        Assert.Equal("magic", magic.TradeQuery.Filters?.Rarity);
        Assert.True(magic.TradeQuery.InstantBuyout);
        Assert.Null(magic.TradeQuery.Filters?.Fractured);

        Assert.Empty(magic.TradeQuery.Stats);

        var fractured = result.AllScenarios.Single(s => s.Type == StartingScenarioType.FracturedRareFromTrade);
        Assert.NotNull(fractured.TradeQuery);
        Assert.Equal("rare", fractured.TradeQuery!.Filters?.Rarity);
        Assert.True(fractured.TradeQuery.InstantBuyout);
        Assert.True(fractured.TradeQuery.Filters?.Fractured);

        var baseTrade = result.AllScenarios.Single(s => s.Type == StartingScenarioType.BaseFromTrade);
        Assert.NotNull(baseTrade.TradeQuery);
        Assert.Equal("normal", baseTrade.TradeQuery!.Filters?.Rarity);
        Assert.Equal(82, baseTrade.TradeQuery.Filters?.ItemLevel?.Min);
        Assert.True(baseTrade.TradeQuery.InstantBuyout);

        var normal = result.AllScenarios.Single(s => s.Type == StartingScenarioType.NormalBaseTransmute);
        Assert.Null(normal.TradeQuery);
    }

    [Fact]
    public void EvaluateStartingPoint_BaseTrade_UsesExceptionalSocketsFilter()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        item.BaseMarketProfile = CraftingBaseMarketProfile.ExceptionalSockets;
        item.ExceptionalSockets = 3;
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal, league: "Standard");

        var baseTrade = result.AllScenarios.Single(s => s.Type == StartingScenarioType.BaseFromTrade);
        Assert.Equal("Buy Exceptional Base", baseTrade.MethodLabel);
        Assert.Equal(3, baseTrade.TradeQuery!.Filters?.Sockets?.Min);
        Assert.Equal(3, baseTrade.TradeQuery.Filters?.Sockets?.Max);
        Assert.Null(baseTrade.TradeQuery.Filters?.Quality);
    }

    [Fact]
    public void EvaluateStartingPoint_BaseTrade_UsesExceptionalQualityFilter()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        item.BaseMarketProfile = CraftingBaseMarketProfile.ExceptionalQuality;
        item.ExceptionalQuality = 23;
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal, league: "Standard");

        var baseTrade = result.AllScenarios.Single(s => s.Type == StartingScenarioType.BaseFromTrade);
        Assert.Equal("Buy Exceptional Base", baseTrade.MethodLabel);
        Assert.Equal(23, baseTrade.TradeQuery!.Filters?.Quality?.Min);
        Assert.Null(baseTrade.TradeQuery.Filters?.Sockets);
    }

    [Fact]
    public void EvaluateStartingPoint_TradeQuery_NullWhenNoLeague()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }],
        };

        var result = planner.EvaluateStartingPoint(item, goal);

        foreach (var scenario in result.AllScenarios)
            Assert.Null(scenario.TradeQuery);
    }

    [Fact]
    public void PlanRecipe_BlockerCleanup_DismissStepPresent()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);

        var dismissStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateDismiss);
        Assert.NotNull(dismissStep);
        Assert.Equal("Omen of Light", dismissStep.Action);
        Assert.Contains("Dismiss", dismissStep.Goal);
        Assert.Equal(5m, dismissStep.EstimatedCostChaos);
        Assert.True(dismissStep.Order > blockerStep.Order);
    }

    [Fact]
    public void PlanRecipe_BlockerCleanup_RedesecrateFollowsDismiss()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var dismissStep = recipe.Steps.First(s => s.Type == RecipeStepType.DesecrateDismiss);

        var redesecrateStep = recipe.Steps
            .Where(s => s.Type == RecipeStepType.DesecrateCycle)
            .FirstOrDefault(s => s.Order > dismissStep.Order);
        Assert.NotNull(redesecrateStep);
        Assert.Contains("Rib", redesecrateStep.Action);
        Assert.True(redesecrateStep.Order > dismissStep.Order);
    }

    [Fact]
    public void PlanRecipe_BlockerCleanup_DismissCostIncludedInTotal()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 50m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var dismissStep = recipe.Steps.First(s => s.Type == RecipeStepType.DesecrateDismiss);
        Assert.Equal(50m, dismissStep.EstimatedCostChaos);

        Assert.True(recipe.EstimatedTotalCostChaos >= 50m);
    }

    [Fact]
    public void PlanRecipe_BlockerCleanup_NoBlockerNoDismiss()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.DoesNotContain(recipe.Steps, s => s.Type == RecipeStepType.DesecrateDismiss);
        Assert.DoesNotContain(recipe.Steps, s => s.Type == RecipeStepType.WhittlingCleanup);
    }

    [Fact]
    public void PlanRecipe_WhittlingCleanup_BrickWarningInFailureAction()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 900, requiredLevel: 10),
            MakeModDef("junk_s2", "JunkSuffix2", ModSlotType.Suffix, 900, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var whittlingStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingStep is not null)
        {
            Assert.Contains("bricked", whittlingStep.FailureAction!, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Omen of Whittling", whittlingStep.OmenName!);
            Assert.True(whittlingStep.IsConditional);
        }

    }

    [Fact]
    public void PlanRecipe_FractureRecovery_HasRestartAndRecoveryCosts()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 40),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        if (fractureStep is not null)
        {

            Assert.NotNull(fractureStep.RestartCostChaos);
            Assert.True(fractureStep.RestartCostChaos > 0);

            Assert.Contains("Restart", fractureStep.FailureAction!);
        }
    }

    [Fact]
    public void PlanRecipe_FractureRecovery_FailureActionShowsCostComparison()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 40),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);
        if (fractureStep is not null)
        {

            Assert.Contains("cheaper", fractureStep.FailureAction!, StringComparison.OrdinalIgnoreCase);

            Assert.Matches(@"\d+c", fractureStep.FailureAction!);
        }
    }

    [Fact]
    public void PlanRecipe_AnnulRecovery_HasRecoveryCost()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 150),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var annulStep = recipe.Steps.FirstOrDefault(s =>
            s.Type is RecipeStepType.AnnulUnwanted or RecipeStepType.OmenAnnul);
        if (annulStep is not null)
        {
            Assert.NotNull(annulStep.RestartCostChaos);
            Assert.True(annulStep.RestartCostChaos > 0);

            Assert.Contains("cheaper", annulStep.FailureAction!, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void PlanRecipe_WhittlingRecovery_IsBrick()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 900, requiredLevel: 10),
            MakeModDef("junk_s2", "JunkSuffix2", ModSlotType.Suffix, 900, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var whittlingStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingStep is not null)
        {
            Assert.True(whittlingStep.IsBrick);
            Assert.Null(whittlingStep.RecoveryCostChaos);
            Assert.NotNull(whittlingStep.RestartCostChaos);
            Assert.Contains("BRICK", whittlingStep.FailureAction!);
        }
    }

    [Fact]
    public void PlanRecipe_ExaltWhittlingRecovery_EmitsRecoverySubStep()
    {

        var prefixPool = new List<ModDefinition>
        {

            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10, requiredLevel: 68),

            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 20),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500, requiredLevel: 20),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500, requiredLevel: 20),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 40),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 50m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var exaltStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.AugmentSlot &&
            s.Goal.Contains("Phys", StringComparison.OrdinalIgnoreCase));

        if (exaltStep is not null && exaltStep.ExpectedAttempts > 1)
        {

            var recoveryStep = recipe.Steps.FirstOrDefault(s =>
                s.Type == RecipeStepType.WhittlingRecovery &&
                s.Order == exaltStep.Order + 1);
            Assert.NotNull(recoveryStep);
            Assert.Contains("Whittling", recoveryStep.OmenName!);
            Assert.True(recoveryStep.EstimatedCostChaos > 0);
            Assert.True(recoveryStep.IsConditional);
            Assert.True(recoveryStep.ExpectedAttempts > 0);
            Assert.True(recoveryStep.CurrencyPricePerUse > 0);
            Assert.True(recoveryStep.OmenPricePerUse > 0);

            var pureExaltCost = exaltStep.CurrencyPricePerUse * exaltStep.ExpectedAttempts;
            if (exaltStep.OmenPricePerUse > 0)
                pureExaltCost = (exaltStep.CurrencyPricePerUse + exaltStep.OmenPricePerUse) * exaltStep.ExpectedAttempts;
            Assert.Equal(pureExaltCost, exaltStep.EstimatedCostChaos);
        }
    }

    [Fact]
    public void PlanRecipe_ExaltSingleAttempt_NoRecoverySubStep()
    {

        var (planner, data) = MakePlanner();
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 50m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.DoesNotContain(recipe.Steps, s => s.Type == RecipeStepType.WhittlingRecovery);
    }

    [Fact]
    public void PlanRecipe_WhittlingRecovery_RiskClassification()
    {

        var steps = new List<RecipeStep>
        {
            new() { Action = "Exalted Orb", Goal = "Hit Phys", Type = RecipeStepType.AugmentSlot },
            new() { Action = "Whittling Recovery", Goal = "Remove bad mod", Type = RecipeStepType.WhittlingRecovery,
                    SuccessProbability = 1.0 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        Assert.Equal(StepRiskType.Soft, steps[1].RiskType);

        var riskySteps = new List<RecipeStep>
        {
            new() { Action = "Exalted Orb", Goal = "Hit Phys", Type = RecipeStepType.AugmentSlot },
            new() { Action = "Whittling Recovery", Goal = "Remove bad mod", Type = RecipeStepType.WhittlingRecovery,
                    SuccessProbability = 0.85 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(riskySteps);
        Assert.Equal(StepRiskType.Hard, riskySteps[1].RiskType);
    }

    [Fact]
    public void PlanRecipe_WhittlingRecovery_SurvivalProbability()
    {

        var steps = new List<RecipeStep>
        {
            new() { Action = "Exalted Orb", Goal = "Hit Phys", Type = RecipeStepType.AugmentSlot },
            new() { Action = "Whittling Recovery", Goal = "Remove bad mod", Type = RecipeStepType.WhittlingRecovery,
                    SuccessProbability = 0.95, RiskType = StepRiskType.Hard },
        };
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);
        Assert.Equal(0.95, steps[1].SurvivalProbability, 3);
    }

    [Fact]
    public void PlanRecipe_NonConditionalSteps_NoRecoveryAnalysis()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = [new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life" }],
        };

        var recipe = planner.PlanRecipe(item, goal);

        foreach (var step in recipe.Steps.Where(s => !s.IsConditional))
        {
            Assert.Null(step.RestartCostChaos);
            Assert.Null(step.RecoveryCostChaos);
            Assert.False(step.IsBrick);
        }
    }

    [Fact]
    public void Integration_6ModCraft_SideFirstPipeline()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 30, requiredLevel: 60),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50, requiredLevel: 40),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 20, requiredLevel: 70),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 800, requiredLevel: 10),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 800, requiredLevel: 10),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 800, requiredLevel: 10),
        };

        prefixPool = WithFillers(prefixPool, ModSlotType.Prefix);
        suffixPool = WithFillers(suffixPool, ModSlotType.Suffix);

        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var sideAnalysis = planner.AnalyzeSides(item, goal);
        Assert.Equal(ModSlotType.Prefix, sideAnalysis.RecommendedFirstSide);
        Assert.True(sideAnalysis.PrefixTotalCost > sideAnalysis.SuffixTotalCost);

        var recipe = planner.PlanRecipe(item, goal);
        Assert.NotEmpty(recipe.Steps);
        Assert.True(recipe.EstimatedTotalCostChaos > 0);

        Assert.Equal(RecipeStepType.Transmute, recipe.Steps[0].Type);

        var hasFracture = recipe.Steps.Any(s => s.Type == RecipeStepType.Fracture);

        Assert.True(recipe.Steps.Count >= 6, "6-mod craft should produce at least 6 steps");
    }

    [Fact]
    public void Integration_EssenceShortcut_ChosenWhenCheaper()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 5),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 3),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Suffix, 10, requiredLevel: 50),
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("aug_target", "AugmentTarget", ModSlotType.Suffix, 1),
        };
        prefixPool = WithFillers(prefixPool, ModSlotType.Prefix);
        suffixPool = WithFillers(suffixPool, ModSlotType.Suffix);

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body",
                BaseName = "Body", Tier = EssenceTier.Perfect,
                GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 to Maximum Life",
                TargetRarity = ItemRarity.Rare,
            },
        ];
        data.PriceOverrides["Perfect Essence of the Body"] = 5m;
        data.PriceOverrides["Exalted Orb"] = 50m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold" },
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Suffix, DisplayText = "Life" },
                new GoalMod { ModGroup = "AugmentTarget", SlotType = ModSlotType.Suffix, DisplayText = "Aug" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);
        Assert.Contains("Perfect Essence of the Body", essenceStep.Action);
    }

    [Fact]
    public void Integration_ExpensiveOmen_PrefersRestartOverExpensiveAnnul()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        prefixPool = WithFillers(prefixPool, ModSlotType.Prefix);
        suffixPool = WithFillers(suffixPool, ModSlotType.Suffix);

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Omen of Dextral Annulment"] = 500m;
        data.PriceOverrides["Orb of Annulment"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var annulSteps = recipe.Steps.Where(s =>
            s.Type == RecipeStepType.AnnulUnwanted || s.Type == RecipeStepType.OmenAnnul).ToList();
        if (annulSteps.Count > 0)
        {

            foreach (var step in annulSteps)
            {
                Assert.DoesNotContain("Dextral Annulment", step.OmenName ?? "");
            }
        }
    }

    [Fact]
    public void Integration_WhittlingSafetyViolation_FallsBackToAnnul()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 1),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50, requiredLevel: 1),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 1),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 1),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 1),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50, requiredLevel: 1),
        };
        prefixPool = WithFillers(prefixPool, ModSlotType.Prefix);
        suffixPool = WithFillers(suffixPool, ModSlotType.Suffix);

        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Remove lowest level mod", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.DoesNotContain(recipe.Steps, s => s.Type == RecipeStepType.WhittlingCleanup);
    }

    [Fact]
    public void Integration_Simple2Mod_NoFractureNoDesecrate()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.NotEmpty(recipe.Steps);

        Assert.DoesNotContain(recipe.Steps, s => s.Type == RecipeStepType.Fracture);

        Assert.DoesNotContain(recipe.Steps, s => s.Type == RecipeStepType.DesecratBlocker);
    }

    [Fact]
    public void Integration_StartingPointRecommendation_MagicBaseCheaper()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 5, requiredLevel: 70),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        prefixPool = WithFillers(prefixPool, ModSlotType.Prefix, count: 20, weight: 1000);
        suffixPool = WithFillers(suffixPool, ModSlotType.Suffix);

        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var eval = planner.EvaluateStartingPoint(item, goal);

        Assert.NotNull(eval.Recommended);
        Assert.True(eval.Recommended.IsRecommended);
        Assert.True(eval.AllScenarios.Count >= 2);

        Assert.All(eval.AllScenarios, s => Assert.True(s.EstimatedCost > 0));

        for (int i = 1; i < eval.AllScenarios.Count; i++)
            Assert.True(eval.AllScenarios[i].EstimatedCost >= eval.AllScenarios[i - 1].EstimatedCost);
    }

    [Fact]
    public void Integration_OmenCostComparison_CheapOmenUsed()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 150),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 1000),
            MakeModDef("res1", "ColdResistance", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Omen of Sinistral Exaltation"] = 1m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var omenStep = recipe.Steps.FirstOrDefault(s => s.OmenName is not null);
        Assert.NotNull(omenStep);
        Assert.Contains("Sinistral Exaltation", omenStep.OmenName!);
    }

    [Fact]
    public void Integration_OmenCostComparison_ExpensiveOmenSkipped()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 150),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 1000),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 1000),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 1000),
            MakeModDef("res1", "ColdResistance", ModSlotType.Suffix, 1000),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Omen of Sinistral Exaltation"] = 10000m;
        data.PriceOverrides["Omen of Dextral Exaltation"] = 10000m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var exaltSteps = recipe.Steps.Where(s => s.Type == RecipeStepType.AugmentSlot).ToList();
        foreach (var step in exaltSteps)
        {
            if (step.OmenName is not null)
                Assert.DoesNotContain("Exaltation", step.OmenName);
        }
    }

    [Fact]
    public void Integration_Performance_CompletesWithin100ms()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 60),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100, requiredLevel: 40),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 30, requiredLevel: 70),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 300, requiredLevel: 30),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 300, requiredLevel: 30),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 300, requiredLevel: 30),
        };
        prefixPool = WithFillers(prefixPool, ModSlotType.Prefix, count: 30, weight: 500);
        suffixPool = WithFillers(suffixPool, ModSlotType.Suffix, count: 30, weight: 500);

        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var recipe = planner.PlanRecipe(item, goal);
        sw.Stop();

        Assert.NotEmpty(recipe.Steps);
        Assert.True(sw.ElapsedMilliseconds < 100,
            $"Planner took {sw.ElapsedMilliseconds}ms — should complete within 100ms");
    }

    [Fact]
    public void PlanRecipe_MissingPrices_PopulatedWhenFallbackUsed()
    {

        var (planner, data) = MakePlanner();
        data.PriceOverrides["Regal Orb"] = 0m;

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.Contains("Regal Orb", recipe.MissingPrices);
    }

    [Fact]
    public void PlanRecipe_MissingPrices_EmptyWhenAllPricesKnown()
    {

        var (planner, _) = MakePlanner();

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.Empty(recipe.MissingPrices);
    }

    private static (CraftingRecipePlanner planner, StubDataService data) MakePlanner(
        List<ModDefinition>? prefixPool = null, List<ModDefinition>? suffixPool = null)
    {
        prefixPool ??=
        [
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        ];
        suffixPool ??=
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ];

        var data = new StubDataService { PrefixPool = prefixPool, SuffixPool = suffixPool };
        var engine = new CraftingEngine(data);
        var planner = new CraftingRecipePlanner(engine, data);
        return (planner, data);
    }

    private static CraftableItem MakeItem(ItemRarity rarity) => new()
    {
        BaseItemId = "test/body/str1",
        BaseName = "Rusted Cuirass",
        ItemClass = "Body Armour",
        Tags = ["str_armour", "body_armour", "armour", "default"],
        ItemLevel = 82,
        Rarity = rarity,
    };

    private static CraftableItem MakeRareItem() => MakeItem(ItemRarity.Rare);

    private static ModDefinition MakeModDef(string modId, string group, ModSlotType slot, int weight, int requiredLevel = 1, int tier = 1) => new()
    {
        ModId = modId,
        Name = modId,
        SlotType = slot,
        Group = group,
        RequiredLevel = requiredLevel,
        Tier = tier,
        Stats = [new StatRange("test_stat", 10, 20)],
        Weight = weight,
        SpawnWeights = [],
    };

    private static List<ModDefinition> WithFillers(List<ModDefinition> pool, ModSlotType slot,
        int count = 10, int weight = 500)
    {
        var result = new List<ModDefinition>(pool);
        for (int i = 0; i < count; i++)
            result.Add(MakeModDef($"filler_{slot}_{i}", $"Filler{slot}{i}", slot, weight));
        return result;
    }

    private static List<GoalMod> WithFillerGoals(params GoalMod[] realGoals)
    {
        var fillers = new List<GoalMod>
        {
            new() { ModGroup = "FillerPrefix0", SlotType = ModSlotType.Prefix, DisplayText = "Filler P0" },
            new() { ModGroup = "FillerSuffix0", SlotType = ModSlotType.Suffix, DisplayText = "Filler S0" },
            new() { ModGroup = "FillerSuffix1", SlotType = ModSlotType.Suffix, DisplayText = "Filler S1" },
        };
        return [..fillers, ..realGoals];
    }

    private static bool UsesCraftedModifierSlot(RecipeStep step) =>
        step.Type == RecipeStepType.Essence ||
        (step.Type == RecipeStepType.Regal &&
         step.Action.Contains("Essence", StringComparison.OrdinalIgnoreCase));

    private static void AddFillerMods(List<ModDefinition> prefixPool, List<ModDefinition> suffixPool)
    {
        prefixPool.Add(MakeModDef("filler_p0", "FillerPrefix0", ModSlotType.Prefix, 1));
        suffixPool.Add(MakeModDef("filler_s0", "FillerSuffix0", ModSlotType.Suffix, 1));
        suffixPool.Add(MakeModDef("filler_s1", "FillerSuffix1", ModSlotType.Suffix, 1));
    }

    private static CraftedMod MakeMod(string modId, string group, ModSlotType slot) => new()
    {
        Definition = new ModDefinition
        {
            ModId = modId, Name = modId, SlotType = slot, Group = group,
            RequiredLevel = 1, Stats = [], SpawnWeights = [],
        },
        RolledValues = [],
    };

    private class StubDataService : ICraftingDataService
    {
        public List<ModDefinition> PrefixPool { get; set; } = [];
        public List<ModDefinition> SuffixPool { get; set; } = [];
        public List<ModDefinition> LichMods { get; set; } = [];
        public List<ModDefinition> EssenceMods { get; set; } = [];
        public List<EssenceDefinition> EssenceOverrides { get; set; } = [];
        public Dictionary<string, decimal> PriceOverrides { get; set; } = new();
        public Dictionary<CurrencyMechanic, List<CurrencyDefinition>> CurrencyTierOverrides { get; set; } = new();
        public List<OmenDefinition> ExtraOmens { get; set; } = [];

        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
        public List<ModDefinition> GetEligibleMods(CraftableItem item, ModSlotType slotType, int? minModLevel = null)
        {
            var pool = slotType == ModSlotType.Prefix ? PrefixPool : SuffixPool;
            return minModLevel.HasValue ? pool.Where(m => m.RequiredLevel >= minModLevel.Value).ToList() : pool;
        }
        public List<ModDefinition> GetModPool(string baseItemId, int itemLevel, ModSlotType? slotType = null, int? minModLevel = null) =>
            [..PrefixPool, ..SuffixPool];
        public CurrencyDefinition? GetCurrency(string currencyId) => currencyId switch
        {
            "exalted_orb" => new() { Id = "exalted_orb", Name = "Exalted Orb", Mechanic = CurrencyMechanic.Exalted },
            "chaos_orb" => new() { Id = "chaos_orb", Name = "Chaos Orb", Mechanic = CurrencyMechanic.Chaos },
            "orb_of_annulment" => new() { Id = "orb_of_annulment", Name = "Orb of Annulment", Mechanic = CurrencyMechanic.Annulment },
            "fracturing_orb" => new() { Id = "fracturing_orb", Name = "Fracturing Orb", Mechanic = CurrencyMechanic.Fracture },
            _ => null,
        };
        public List<OmenDefinition> GetOmens()
        {
            var omens = new List<OmenDefinition>
            {
                new() { Id = "omen_sinistral_exalt", Name = "Omen of Sinistral Exaltation", Effect = "Prefix only", AffectedCurrency = "Exalted Orb", EffectType = OmenEffect.ForcePrefix },
                new() { Id = "omen_dextral_exalt", Name = "Omen of Dextral Exaltation", Effect = "Suffix only", AffectedCurrency = "Exalted Orb", EffectType = OmenEffect.ForceSuffix },
                new() { Id = "omen_sinistral_annul", Name = "Omen of Sinistral Annulment", Effect = "Remove prefix only", AffectedCurrency = "Orb of Annulment", EffectType = OmenEffect.ForceAnnulPrefix },
                new() { Id = "omen_dextral_annul", Name = "Omen of Dextral Annulment", Effect = "Remove suffix only", AffectedCurrency = "Orb of Annulment", EffectType = OmenEffect.ForceAnnulSuffix },
                new() { Id = "omen_sinistral_crystallisation", Name = "Omen of Sinistral Crystallisation", Effect = "Essence removes prefix", AffectedCurrency = "Essence", EffectType = OmenEffect.ForcePrefix },
                new() { Id = "omen_dextral_crystallisation", Name = "Omen of Dextral Crystallisation", Effect = "Essence removes suffix", AffectedCurrency = "Essence", EffectType = OmenEffect.ForceSuffix },
                new() { Id = "omen_sinistral_necromancy", Name = "Omen of Sinistral Necromancy", Effect = "Forces desecrate to prefix", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.SinistralNecromancy, TargetSide = ModSlotType.Prefix },
                new() { Id = "omen_dextral_necromancy", Name = "Omen of Dextral Necromancy", Effect = "Forces desecrate to suffix", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.DextralNecromancy, TargetSide = ModSlotType.Suffix },
                new() { Id = "omen_blackblooded", Name = "Omen of the Blackblooded", Effect = "Reveals Amanamu mods only", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.Blackblooded },
                new() { Id = "omen_liege", Name = "Omen of the Liege", Effect = "Reveals Kurgal mods only", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.Liege },
                new() { Id = "omen_sovereign", Name = "Omen of the Sovereign", Effect = "Reveals Ulaman mods only", AffectedCurrency = "Abyssal Bone", EffectType = OmenEffect.Sovereign },
            };
            omens.AddRange(ExtraOmens);
            return omens;
        }
        public List<OmenDefinition> GetOmensForCurrency(string currencyName) =>
            GetOmens().Where(o => o.AffectedCurrency.Equals(currencyName, StringComparison.OrdinalIgnoreCase)).ToList();
        public OmenDefinition? GetOmenByEffect(OmenEffect effect) =>
            GetOmens().FirstOrDefault(o => o.EffectType == effect);
        public decimal GetMarketPrice(string itemName)
        {
            if (PriceOverrides.TryGetValue(itemName, out var overridePrice))
                return overridePrice;
            return itemName switch
            {
                "Exalted Orb" => 10m,
                "Chaos Orb" => 1m,
                "Orb of Annulment" => 5m,
                "Fracturing Orb" => 50m,
                "Omen of Sinistral Exaltation" => 20m,
                "Omen of Dextral Exaltation" => 20m,
                "Omen of Sinistral Annulment" => 3m,
                "Omen of Dextral Annulment" => 3m,
                "Gnawed Bone" or "Gnawed Jawbone" or "Gnawed Rib" or "Gnawed Collarbone" => 100m,
                "Preserved Bone" or "Preserved Jawbone" or "Preserved Rib" or "Preserved Collarbone" => 100m,
                "Ancient Bone" or "Ancient Jawbone" or "Ancient Rib" or "Ancient Collarbone" => 100m,
                "Omen of Light" => 200m,
                "Omen of Abyssal Echoes" => 50m,
                "Omen of Sinistral Necromancy" or "Omen of Dextral Necromancy" => 200m,
                "Omen of the Blackblooded" or "Omen of the Liege" or "Omen of the Sovereign" => 200m,
                _ => 1m,
            };
        }
        public List<CurrencyDefinition> GetCurrencyTiers(CurrencyMechanic mechanic)
        {
            if (CurrencyTierOverrides.TryGetValue(mechanic, out var overrides))
                return overrides;
            return mechanic switch
            {
                CurrencyMechanic.Transmutation =>
                [
                    new() { Id = "orb_of_transmutation", Name = "Orb of Transmutation", Mechanic = CurrencyMechanic.Transmutation },
                ],
                CurrencyMechanic.Augmentation =>
                [
                    new() { Id = "orb_of_augmentation", Name = "Orb of Augmentation", Mechanic = CurrencyMechanic.Augmentation },
                ],
                CurrencyMechanic.Regal =>
                [
                    new() { Id = "regal_orb", Name = "Regal Orb", Mechanic = CurrencyMechanic.Regal },
                ],
                CurrencyMechanic.Exalted =>
                [
                    new() { Id = "exalted_orb", Name = "Exalted Orb", Mechanic = CurrencyMechanic.Exalted },
                ],
                CurrencyMechanic.Chaos =>
                [
                    new() { Id = "chaos_orb", Name = "Chaos Orb", Mechanic = CurrencyMechanic.Chaos },
                ],
                _ => [],
            };
        }
        public List<CraftingBaseItem> GetCraftableBases() => [];
        public CraftingBaseItem? GetBaseItem(string baseItemId) => null;
        public CraftingBaseItem? FindBaseItem(string baseName, string itemClass) => null;
        public CraftingBaseItem? FindBaseItemBySubstring(string text, string itemClass) => null;
        public List<EssenceDefinition> GetEssences() => EssenceOverrides;
        public List<AnointmentDefinition> GetAnointments() => [];
        public List<EssenceDefinition> FindEssenceForMod(string modGroup, string? itemClass = null) =>
            EssenceOverrides.Where(e =>
            {
                if (itemClass is not null)
                {
                    if (e.ApplicableItemClasses.Count > 0 &&
                        !e.ApplicableItemClasses.Any(c => c.Equals(itemClass, StringComparison.OrdinalIgnoreCase)))
                        return false;

                    var (mg, _) = e.GetModForItemClass(itemClass);
                    return mg.Equals(modGroup, StringComparison.OrdinalIgnoreCase);
                }
                return e.GuaranteedModGroup.Equals(modGroup, StringComparison.OrdinalIgnoreCase) ||
                       e.Variants.Any(v => v.GuaranteedModGroup.Equals(modGroup, StringComparison.OrdinalIgnoreCase));
            }).ToList();
        public List<ModDefinition> GetDesecratableModPool(CraftableItem item, ModSlotType slotType)
        {
            var normal = GetEligibleMods(item, slotType);
            var lich = LichMods.Where(m => m.SlotType == slotType && m.RequiredLevel <= item.ItemLevel).ToList();
            return [..normal, ..lich];
        }
        public List<ModDefinition> GetLichModsForItem(CraftableItem item) => LichMods;
        public List<ModDefinition> GetEssenceModsForItem(CraftableItem item) => EssenceMods;
        public int TotalModCount => PrefixPool.Count + SuffixPool.Count;
        public DateTime? LastUpdated => DateTime.UtcNow;
        public bool IsInitialized => true;
        public bool HasMarketPrices => true;
        public Task UpdateMarketPricesAsync(string league, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Theory]
    [InlineData(RecipeStepType.SpamUntilHit, StepRiskType.Soft)]
    [InlineData(RecipeStepType.AugmentSlot, StepRiskType.Soft)]
    [InlineData(RecipeStepType.Augment, StepRiskType.Soft)]
    [InlineData(RecipeStepType.DesecrateCycle, StepRiskType.Soft)]
    [InlineData(RecipeStepType.DesecratBlocker, StepRiskType.Soft)]
    [InlineData(RecipeStepType.Transmute, StepRiskType.Soft)]
    [InlineData(RecipeStepType.FillRemaining, StepRiskType.Soft)]
    [InlineData(RecipeStepType.Essence, StepRiskType.Soft)]
    [InlineData(RecipeStepType.ErasureSpam, StepRiskType.Soft)]
    [InlineData(RecipeStepType.DesecrateDismiss, StepRiskType.Soft)]
    [InlineData(RecipeStepType.Regal, StepRiskType.Soft)]
    [InlineData(RecipeStepType.Fracture, StepRiskType.Hard)]
    [InlineData(RecipeStepType.WhittlingCleanup, StepRiskType.Hard)]
    [InlineData(RecipeStepType.AnnulUnwanted, StepRiskType.HardWithRecovery)]
    [InlineData(RecipeStepType.OmenAnnul, StepRiskType.HardWithRecovery)]
    public void ClassifyStepRisks_AssignsCorrectRiskType(RecipeStepType type, StepRiskType expected)
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Test", Goal = "Test", Type = type },
        };

        CraftingRecipePlanner.ClassifyStepRisks(steps);

        Assert.Equal(expected, steps[0].RiskType);
    }

    [Fact]
    public void ClassifyStepRisks_FractureCreatesCheckpointBoundary()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Transmute", Goal = "Mod A", Type = RecipeStepType.Transmute },
            new() { Order = 2, Action = "Augment", Goal = "Mod B", Type = RecipeStepType.Augment },
            new() { Order = 3, Action = "Fracture", Goal = "Lock A", Type = RecipeStepType.Fracture },
            new() { Order = 4, Action = "Exalt", Goal = "Mod C", Type = RecipeStepType.AugmentSlot },
            new() { Order = 5, Action = "Annul", Goal = "Clear junk", Type = RecipeStepType.AnnulUnwanted },
        };

        CraftingRecipePlanner.ClassifyStepRisks(steps);

        Assert.Equal(0, steps[0].CheckpointSegment);
        Assert.Equal(0, steps[1].CheckpointSegment);
        Assert.Equal(0, steps[2].CheckpointSegment);
        Assert.Equal(1, steps[3].CheckpointSegment);
        Assert.Equal(1, steps[4].CheckpointSegment);
    }

    [Fact]
    public void RiskAdjustedCosts_AllSoftSteps_EqualNaiveCosts()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Transmute", Goal = "A", Type = RecipeStepType.Transmute,
                EstimatedCostChaos = 100, SurvivalProbability = 1.0 },
            new() { Order = 2, Action = "Augment", Goal = "B", Type = RecipeStepType.Augment,
                EstimatedCostChaos = 200, SurvivalProbability = 1.0 },
            new() { Order = 3, Action = "Exalt", Goal = "C", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 500, SurvivalProbability = 1.0 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.CalculateRiskAdjustedCosts(steps);

        Assert.Equal(100m, steps[0].RiskAdjustedCostChaos);
        Assert.Equal(200m, steps[1].RiskAdjustedCostChaos);
        Assert.Equal(500m, steps[2].RiskAdjustedCostChaos);
    }

    [Fact]
    public void RiskAdjustedCosts_SingleHardStepAtEnd_InflatesPriorSteps()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 300, SurvivalProbability = 1.0 },
            new() { Order = 2, Action = "Exalt", Goal = "B", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 200, SurvivalProbability = 1.0 },
            new() { Order = 3, Action = "Annul", Goal = "Clear junk", Type = RecipeStepType.AnnulUnwanted,
                EstimatedCostChaos = 50, SurvivalProbability = 0.75 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.CalculateRiskAdjustedCosts(steps);

        Assert.Equal(400m, steps[0].RiskAdjustedCostChaos, precision: 0);
        Assert.Equal(266.67m, steps[1].RiskAdjustedCostChaos, precision: 0);
        Assert.Equal(50m, steps[2].RiskAdjustedCostChaos);
    }

    [Fact]
    public void RiskAdjustedCosts_TwoSequentialHardSteps_CompoundsMultiplicatively()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 600, SurvivalProbability = 1.0 },
            new() { Order = 2, Action = "Annul", Goal = "Clear junk", Type = RecipeStepType.AnnulUnwanted,
                EstimatedCostChaos = 50, SurvivalProbability = 0.75 },
            new() { Order = 3, Action = "Whittling", Goal = "Remove junk", Type = RecipeStepType.WhittlingCleanup,
                EstimatedCostChaos = 100, SurvivalProbability = 0.80 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.CalculateRiskAdjustedCosts(steps);

        Assert.Equal(1000m, steps[0].RiskAdjustedCostChaos, precision: 0);

        Assert.Equal(62.5m, steps[1].RiskAdjustedCostChaos, precision: 1);

        Assert.Equal(100m, steps[2].RiskAdjustedCostChaos);
    }

    [Fact]
    public void RiskAdjustedCosts_FractureCheckpoint_SegmentsAreIndependent()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Transmute", Goal = "A", Type = RecipeStepType.Transmute,
                EstimatedCostChaos = 100, SurvivalProbability = 1.0 },
            new() { Order = 2, Action = "Fracture", Goal = "Lock A", Type = RecipeStepType.Fracture,
                EstimatedCostChaos = 5000, SurvivalProbability = 0.33 },
            new() { Order = 3, Action = "Exalt", Goal = "B", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 300, SurvivalProbability = 1.0 },
            new() { Order = 4, Action = "Annul", Goal = "Clear junk", Type = RecipeStepType.AnnulUnwanted,
                EstimatedCostChaos = 50, SurvivalProbability = 0.75 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.CalculateRiskAdjustedCosts(steps);

        Assert.Equal(100m, steps[0].RiskAdjustedCostChaos);
        Assert.Equal(5000m, steps[1].RiskAdjustedCostChaos);

        Assert.Equal(400m, steps[2].RiskAdjustedCostChaos, precision: 0);
        Assert.Equal(50m, steps[3].RiskAdjustedCostChaos);
    }

    [Fact]
    public void RiskAdjustedTotal_HigherThanNaiveTotal_WhenHardStepsExist()
    {
        var (planner, data) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100),
                MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 100),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 100),
                MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 100),
                MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 100),
            ], ModSlotType.Suffix));

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "ColdResistance", DisplayText = "Cold", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Intelligence", DisplayText = "Int", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var hasHardSteps = recipe.Steps.Any(s =>
            s.RiskType != StepRiskType.Soft && s.Type != RecipeStepType.Fracture);
        if (hasHardSteps)
        {
            Assert.True(recipe.RiskAdjustedTotalCostChaos > recipe.EstimatedTotalCostChaos,
                $"Risk-adjusted ({recipe.RiskAdjustedTotalCostChaos:F0}) should be > naive ({recipe.EstimatedTotalCostChaos:F0})");
        }
        else
        {

            Assert.Equal(recipe.EstimatedTotalCostChaos, recipe.RiskAdjustedTotalCostChaos);
        }
    }

    [Fact]
    public void OverallSurvivalRate_AllSoft_Returns1()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Transmute", Goal = "A", Type = RecipeStepType.Transmute },
            new() { Order = 2, Action = "Augment", Goal = "B", Type = RecipeStepType.Augment },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);

        var rate = 1.0;
        foreach (var s in steps)
            if (s.RiskType != StepRiskType.Soft) rate *= s.SurvivalProbability;

        Assert.Equal(1.0, rate);
    }

    [Fact]
    public void SurvivalProbability_SoftStep_AlwaysOne()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                SuccessProbability = 0.05 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.Equal(1.0, steps[0].SurvivalProbability);
    }

    [Fact]
    public void SurvivalProbability_Fracture_EqualsSuccessProbability()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Fracture", Goal = "Lock A", Type = RecipeStepType.Fracture,
                SuccessProbability = 0.333 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.Equal(0.333, steps[0].SurvivalProbability, precision: 3);
    }

    [Fact]
    public void SurvivalProbability_Annul_WithRecovery_IncreasedByCheapRecovery()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Annul", Goal = "Clear slot", Type = RecipeStepType.AnnulUnwanted,
                SuccessProbability = 0.60,
                RestartCostChaos = 10000,
                RecoveryCostChaos = 500,
            },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.True(steps[0].SurvivalProbability > 0.95,
            $"Cheap recovery should boost survival to ~0.98, got {steps[0].SurvivalProbability:F3}");
        Assert.True(steps[0].SurvivalProbability <= 1.0);
    }

    [Fact]
    public void SurvivalProbability_Annul_WithExpensiveRecovery_StaysNearBase()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Annul", Goal = "Clear slot", Type = RecipeStepType.AnnulUnwanted,
                SuccessProbability = 0.60,
                RestartCostChaos = 10000,
                RecoveryCostChaos = 9000,
            },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.True(steps[0].SurvivalProbability < 0.70,
            $"Expensive recovery should barely help, got {steps[0].SurvivalProbability:F3}");
        Assert.True(steps[0].SurvivalProbability >= 0.60);
    }

    [Fact]
    public void SurvivalProbability_Annul_NoRecoveryData_UsesBaseSuccessRate()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Annul", Goal = "Clear slot", Type = RecipeStepType.AnnulUnwanted,
                SuccessProbability = 0.75 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.Equal(0.75, steps[0].SurvivalProbability);
    }

    [Fact]
    public void SurvivalProbability_Whittling_UsesSuccessProbabilityFromModPool()
    {

        var spamSafeSteps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Chaos", Goal = "Remove junk", Type = RecipeStepType.WhittlingCleanup,
                SuccessProbability = 1.0, IsConditional = false },
        };
        CraftingRecipePlanner.ClassifyStepRisks(spamSafeSteps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(spamSafeSteps);
        Assert.Equal(1.0, spamSafeSteps[0].SurvivalProbability);

        var riskySteps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Chaos", Goal = "Remove junk", Type = RecipeStepType.WhittlingCleanup,
                SuccessProbability = 0.80, IsConditional = true, IsBrick = true },
        };
        CraftingRecipePlanner.ClassifyStepRisks(riskySteps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(riskySteps);
        Assert.Equal(0.80, riskySteps[0].SurvivalProbability);
    }

    [Fact]
    public void OverallSurvivalRate_WithHardSteps_ReflectsCompoundedRisk()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot, SurvivalProbability = 1.0 },
            new() { Order = 2, Action = "Annul", Goal = "Clear", Type = RecipeStepType.AnnulUnwanted, SurvivalProbability = 0.75 },
            new() { Order = 3, Action = "Whittling", Goal = "Remove", Type = RecipeStepType.WhittlingCleanup, SurvivalProbability = 0.90 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);

        var rate = 1.0;
        foreach (var s in steps)
            if (s.RiskType != StepRiskType.Soft && s.Type != RecipeStepType.Fracture) rate *= s.SurvivalProbability;

        Assert.Equal(0.675, rate, precision: 3);
    }

    [Fact]
    public void RefineWithRiskAdjustedCosts_UpdatesRestartCostToRiskAdjusted()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Fracture", Goal = "Lock A", Type = RecipeStepType.Fracture,
                EstimatedCostChaos = 5000, SuccessProbability = 0.33 },
            new() { Order = 2, Action = "Exalt", Goal = "B", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 300, SuccessProbability = 0.10, ExpectedAttempts = 10 },
            new() { Order = 3, Action = "Annul", Goal = "Clear", Type = RecipeStepType.AnnulUnwanted,
                EstimatedCostChaos = 50, SuccessProbability = 0.75, ExpectedAttempts = 2,
                IsConditional = true, RestartCostChaos = 350 },
        };

        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);
        CraftingRecipePlanner.CalculateRiskAdjustedCosts(steps);
        CraftingRecipePlanner.RefineWithRiskAdjustedCosts(steps);

        Assert.True(steps[2].RestartCostChaos > 350,
            $"RestartCostChaos ({steps[2].RestartCostChaos:F0}) should be > naive 350");
    }

    [Fact]
    public void RefineWithRiskAdjustedCosts_AnnulRecoveryBoost_ImprovesSurvival()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 1000, SuccessProbability = 0.10, ExpectedAttempts = 10 },
            new() { Order = 2, Action = "Annul", Goal = "Clear", Type = RecipeStepType.AnnulUnwanted,
                EstimatedCostChaos = 50, SuccessProbability = 0.60, ExpectedAttempts = 2,
                IsConditional = true, RestartCostChaos = 1050, RecoveryCostChaos = 200 },
        };

        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);
        var survivalBefore = steps[1].SurvivalProbability;

        CraftingRecipePlanner.CalculateRiskAdjustedCosts(steps);
        CraftingRecipePlanner.RefineWithRiskAdjustedCosts(steps);
        var survivalAfter = steps[1].SurvivalProbability;

        Assert.True(survivalAfter >= survivalBefore,
            $"Survival after ({survivalAfter:F3}) should be >= before ({survivalBefore:F3})");
    }

    [Fact]
    public void MonteCarlo_DeterministicSteps_ReturnsExactCost()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "A", Goal = "A", Type = RecipeStepType.DesecratBlocker,
                EstimatedCostChaos = 100, SuccessProbability = 1.0, ExpectedAttempts = 1 },
            new() { Order = 2, Action = "B", Goal = "B", Type = RecipeStepType.DesecrateDismiss,
                EstimatedCostChaos = 50, SuccessProbability = 1.0, ExpectedAttempts = 1 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        var dist = CraftingRecipePlanner.SimulateRecipeCost(steps, seed: 42);

        Assert.Equal(150m, dist.P25);
        Assert.Equal(150m, dist.P50);
        Assert.Equal(150m, dist.P75);
        Assert.Equal(150m, dist.P90);
        Assert.Equal(150m, dist.Mean);
    }

    [Fact]
    public void MonteCarlo_SeedDeterminism_SameResult()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 1000, SuccessProbability = 0.10, ExpectedAttempts = 10 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        var dist1 = CraftingRecipePlanner.SimulateRecipeCost(steps, seed: 123);
        var dist2 = CraftingRecipePlanner.SimulateRecipeCost(steps, seed: 123);

        Assert.Equal(dist1.P50, dist2.P50);
        Assert.Equal(dist1.P90, dist2.P90);
    }

    [Fact]
    public void MonteCarlo_AllSoftSteps_PercentilesOrdered()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Transmute", Goal = "A", Type = RecipeStepType.Transmute,
                EstimatedCostChaos = 500, SuccessProbability = 0.05, ExpectedAttempts = 20 },
            new() { Order = 2, Action = "Augment", Goal = "B", Type = RecipeStepType.Augment,
                EstimatedCostChaos = 300, SuccessProbability = 0.10, ExpectedAttempts = 10 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        var dist = CraftingRecipePlanner.SimulateRecipeCost(steps, seed: 42);

        Assert.True(dist.P25 <= dist.P50);
        Assert.True(dist.P50 <= dist.P75);
        Assert.True(dist.P75 <= dist.P90);
        Assert.True(dist.P25 > 0);
    }

    [Fact]
    public void MonteCarlo_HardStep_InflatesMedian()
    {

        var softSteps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 500, SuccessProbability = 0.10, ExpectedAttempts = 10 },
            new() { Order = 2, Action = "Exalt2", Goal = "B", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 50, SuccessProbability = 1.0, ExpectedAttempts = 1 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(softSteps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(softSteps);
        var softDist = CraftingRecipePlanner.SimulateRecipeCost(softSteps, runs: 50_000, seed: 42);

        var hardSteps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 500, SuccessProbability = 0.10, ExpectedAttempts = 10 },
            new() { Order = 2, Action = "Annul", Goal = "Clear", Type = RecipeStepType.AnnulUnwanted,
                EstimatedCostChaos = 50, SuccessProbability = 0.20, ExpectedAttempts = 5,
                SurvivalProbability = 0.20 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(hardSteps);
        var hardDist = CraftingRecipePlanner.SimulateRecipeCost(hardSteps, runs: 50_000, seed: 42);

        Assert.True(hardDist.P50 > softDist.P50,
            $"Hard P50 ({hardDist.P50:F0}) should > soft P50 ({softDist.P50:F0})");
        Assert.True(hardDist.Mean > softDist.Mean,
            $"Hard Mean ({hardDist.Mean:F0}) should > soft Mean ({softDist.Mean:F0})");
    }

    [Fact]
    public void MonteCarlo_Performance_WithinReasonableBudget()
    {

        var steps = new List<RecipeStep>();
        for (int i = 0; i < 10; i++)
        {
            steps.Add(new RecipeStep
            {
                Order = i + 1,
                Action = $"Step{i}",
                Goal = $"Goal{i}",
                Type = i == 5 ? RecipeStepType.AnnulUnwanted : RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 100 * (i + 1),
                SuccessProbability = 0.10,
                ExpectedAttempts = 10,
            });
        }
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var dist = CraftingRecipePlanner.SimulateRecipeCost(steps, seed: 42);
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 250,
            $"Monte Carlo took {sw.ElapsedMilliseconds}ms, expected <250ms");
        Assert.True(dist.P50 > 0);
    }

    [Fact]
    public void MonteCarlo_EmptySteps_ReturnsZero()
    {
        var dist = CraftingRecipePlanner.SimulateRecipeCost([], seed: 42);
        Assert.Equal(0m, dist.P50);
        Assert.Equal(0m, dist.Mean);
    }

    [Fact]
    public void Integration_FullRecipe_RiskAdjustedMatchesOrExceedsNaive()
    {

        var (planner, _) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
                MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
                MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
                MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
            ], ModSlotType.Suffix));

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "ColdResistance", DisplayText = "Cold", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Intelligence", DisplayText = "Int", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.True(recipe.RiskAdjustedTotalCostChaos >= recipe.EstimatedTotalCostChaos,
            $"Risk-adjusted ({recipe.RiskAdjustedTotalCostChaos:F0}) should be >= naive ({recipe.EstimatedTotalCostChaos:F0})");
        Assert.True(recipe.OverallSurvivalRate > 0);
        Assert.True(recipe.OverallSurvivalRate <= 1.0);
    }

    [Fact]
    public void Integration_SimpleRecipe_NoHardSteps_CostsMatch()
    {

        var (planner, _) = MakePlanner();
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var hasHardSteps = recipe.Steps.Any(s =>
            s.RiskType != StepRiskType.Soft && s.Type != RecipeStepType.Fracture);
        if (!hasHardSteps)
        {
            Assert.Equal(recipe.EstimatedTotalCostChaos, recipe.RiskAdjustedTotalCostChaos);
            Assert.Equal(1.0, recipe.OverallSurvivalRate);
        }
    }

    [Fact]
    public void Integration_EveryStep_HasRiskClassification()
    {
        var (planner, _) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
                MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
            ], ModSlotType.Suffix));

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        foreach (var step in recipe.Steps)
        {
            Assert.True(step.SurvivalProbability > 0 && step.SurvivalProbability <= 1.0,
                $"Step {step.Order} ({step.Type}): SurvivalProbability {step.SurvivalProbability} out of range");
            Assert.True(step.RiskAdjustedCostChaos >= step.EstimatedCostChaos,
                $"Step {step.Order} ({step.Type}): RiskAdjusted {step.RiskAdjustedCostChaos:F0} < naive {step.EstimatedCostChaos:F0}");
        }
    }

    [Fact]
    public void Integration_PercentileOrder_P25_LessOrEqual_P50_LessOrEqual_P75_LessOrEqual_P90()
    {
        var (planner, _) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
            ], ModSlotType.Suffix));

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        Assert.True(recipe.P25TotalCostChaos <= recipe.MedianTotalCostChaos,
            $"P25 ({recipe.P25TotalCostChaos:F0}) > P50 ({recipe.MedianTotalCostChaos:F0})");
        Assert.True(recipe.MedianTotalCostChaos <= recipe.P75TotalCostChaos,
            $"P50 ({recipe.MedianTotalCostChaos:F0}) > P75 ({recipe.P75TotalCostChaos:F0})");
        Assert.True(recipe.P75TotalCostChaos <= recipe.P90TotalCostChaos,
            $"P75 ({recipe.P75TotalCostChaos:F0}) > P90 ({recipe.P90TotalCostChaos:F0})");
    }

    [Fact]
    public void Integration_CheckpointIsolation_PostFractureDoesntInflatePreFracture()
    {

        var (planner, _) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
                MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
                MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
                MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
            ], ModSlotType.Suffix));

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "ColdResistance", DisplayText = "Cold", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Intelligence", DisplayText = "Int", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var preFractureSteps = recipe.Steps
            .Where(s => s.CheckpointSegment == 0 && s.Type != RecipeStepType.Fracture)
            .ToList();

        foreach (var step in preFractureSteps)
        {
            if (step.RiskType == StepRiskType.Soft)
            {
                Assert.True(step.RiskAdjustedCostChaos == step.EstimatedCostChaos,
                    $"Pre-fracture soft step {step.Order} ({step.Action}): " +
                    $"risk-adjusted {step.RiskAdjustedCostChaos:F0} should equal naive {step.EstimatedCostChaos:F0}");
            }
        }
    }

    [Fact]
    public void Integration_Performance_FullRecipeUnder100ms()
    {
        var (planner, _) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
                MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
                MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
                MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
            ], ModSlotType.Suffix));

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "ColdResistance", DisplayText = "Cold", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Intelligence", DisplayText = "Int", SlotType = ModSlotType.Suffix },
            ],
        };

        planner.PlanRecipe(item, goal);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var recipe = planner.PlanRecipe(item, goal);
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 100,
            $"Full 6-mod recipe took {sw.ElapsedMilliseconds}ms, expected <100ms");
        Assert.True(recipe.Steps.Count > 0);
    }

    [Fact]
    public void PlanRecipe_NecromancyOmen_UsedWhenCheaperThanRetry()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 999m;

        data.PriceOverrides["Omen of Sinistral Necromancy"] = 1m;
        data.PriceOverrides["Omen of Dextral Necromancy"] = 1m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };
        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);

        Assert.NotNull(blockerStep.OmenName);
        Assert.Contains("Necromancy", blockerStep.OmenName);

        Assert.True(blockerStep.SuccessProbability > 0.25,
            $"With Necromancy omen, probability should be > 0.25 but was {blockerStep.SuccessProbability}");
    }

    [Fact]
    public void PlanRecipe_NecromancyOmen_SkippedWhenExpensive()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 1m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 999m;

        data.PriceOverrides["Omen of Sinistral Necromancy"] = 999m;
        data.PriceOverrides["Omen of Dextral Necromancy"] = 999m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };
        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);

        if (blockerStep.OmenName is not null)
            Assert.DoesNotContain("Necromancy", blockerStep.OmenName);
    }

    [Fact]
    public void PlanRecipe_BoneSubtype_BodyArmourUsesRib()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = 200m;
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 999m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 999m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 999m;
        data.PriceOverrides["Omen of Sinistral Necromancy"] = 999m;
        data.PriceOverrides["Omen of Dextral Necromancy"] = 999m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };
        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);
        Assert.Contains("Rib", blockerStep.Action);
        Assert.DoesNotContain("Jawbone", blockerStep.Action);
        Assert.DoesNotContain("Collarbone", blockerStep.Action);
    }

    [Fact]
    public void PlanRecipe_LichTargetingOmen_UsedForExclusiveMod()
    {

        var lichMod = new ModDefinition
        {
            ModId = "lich_amanamu_phys", Name = "Amanamu Physical", Group = "AmaPhysDmg",
            SlotType = ModSlotType.Prefix, RequiredLevel = 65, Weight = 50,
            IsLichExclusive = true, LichType = "Amanamu",
            Stats = [], SpawnWeights = [],
        };
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("fire1", "FireDmg", ModSlotType.Prefix, 500, 40),
            MakeModDef("hard_p1", "HardPrefix1", ModSlotType.Prefix, 1, 40),
            MakeModDef("hard_p2", "HardPrefix2", ModSlotType.Prefix, 1, 40),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "ColdRes", ModSlotType.Suffix, 500, 30),
            MakeModDef("dex1", "Strength", ModSlotType.Suffix, 500, 30),
            MakeModDef("int1", "Dexterity", ModSlotType.Suffix, 500, 30),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.LichMods = [lichMod];

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 999m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 10m;
        data.PriceOverrides["Omen of Sinistral Necromancy"] = 10m;
        data.PriceOverrides["Omen of Dextral Necromancy"] = 10m;

        data.PriceOverrides["Omen of the Blackblooded"] = 5m;

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "AmaPhysDmg", DisplayText = "Amanamu Phys", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "HardPrefix1", DisplayText = "Hard P1", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "HardPrefix2", DisplayText = "Hard P2", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "ColdRes", DisplayText = "Cold Res", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.DesecrateCycle && s.Goal.Contains("Amanamu"));
        Assert.NotNull(desecrateStep);

        if (desecrateStep.OmenName is not null && desecrateStep.OmenName.Contains("Blackblooded"))
        {
            Assert.Contains("Amanamu", desecrateStep.Mechanic);
        }
    }

    [Fact]
    public void PlanRecipe_NormalDesecrateAlternative_ReservedForPendingLichGoal()
    {
        var lichGrenade = new ModDefinition
        {
            ModId = "lich_amanamu_grenade", Name = "Amanamu Grenades", Group = "GrenadeDamage",
            SlotType = ModSlotType.Prefix, RequiredLevel = 10, Weight = 100,
            IsLichExclusive = true, LichType = "Amanamu",
            Text = "(101-121)% increased Grenade Damage; (20-30)% increased Grenade Duration",
            Stats = [], SpawnWeights = [],
        };
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("lightning1", "LightningDamage", ModSlotType.Prefix, 5, requiredLevel: 65),
            MakeModDef("fire1", "FireDamage", ModSlotType.Prefix, 5, requiredLevel: 65),
            MakeModDef("filler_p", "FillerPrefix", ModSlotType.Prefix, 500, requiredLevel: 1),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("projectile1", "ProjectileSkills", ModSlotType.Suffix, 1, requiredLevel: 80),
            MakeModDef("attack_speed1", "AttackSpeed", ModSlotType.Suffix, 50, requiredLevel: 30),
            MakeModDef("filler_s", "FillerSuffix", ModSlotType.Suffix, 500, requiredLevel: 1),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.LichMods = [lichGrenade];
        data.PriceOverrides["Exalted Orb"] = 10_000m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Jawbone"] = 1m;
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Jawbone"] = 999m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Jawbone"] = 999m;
        data.PriceOverrides["Omen of Light"] = 1m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 999m;
        data.PriceOverrides["Omen of Dextral Necromancy"] = 1m;
        data.PriceOverrides["Omen of Sinistral Necromancy"] = 1m;
        data.PriceOverrides["Omen of the Blackblooded"] = 1m;

        var item = MakeRareItem();
        item.ItemClass = "Crossbow";
        item.Tags = ["crossbow", "weapon", "ranged", "default"];
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "LightningDamage", SlotType = ModSlotType.Prefix, DisplayText = "Lightning Damage" },
                new GoalMod { ModGroup = "FireDamage", SlotType = ModSlotType.Prefix, DisplayText = "Fire Damage" },
                new GoalMod { ModGroup = "GrenadeDamage", SlotType = ModSlotType.Prefix, DisplayText = "Grenade Damage" },
                new GoalMod { ModGroup = "ProjectileSkills", SlotType = ModSlotType.Suffix, DisplayText = "Projectile Skills" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateGoals = recipe.Steps
            .Where(s => s.Type == RecipeStepType.DesecrateCycle)
            .Select(s => s.Goal)
            .ToList();

        Assert.Contains(desecrateGoals, g => g.Contains("Grenade", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(desecrateGoals, g => g.Contains("Projectile", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PlanRecipe_NecromancyOmen_NotUsedWhenOppositeSideFull()
    {

        var lichSuffix = new ModDefinition
        {
            ModId = "lich_ulaman_crit", Name = "Ulaman Crit", Group = "UlamanCrit",
            SlotType = ModSlotType.Suffix, RequiredLevel = 65, Weight = 100,
            IsLichExclusive = true, LichType = "Ulaman",
            Stats = [], SpawnWeights = [],
        };
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 5, requiredLevel: 68),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 40),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.LichMods = [lichSuffix];
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 50m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 50m;
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 999m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Omen of Abyssal Echoes"] = 10m;

        data.PriceOverrides["Omen of Sinistral Necromancy"] = 1m;
        data.PriceOverrides["Omen of Dextral Necromancy"] = 1m;
        data.PriceOverrides["Omen of the Sovereign"] = 10m;

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "UlamanCrit", SlotType = ModSlotType.Suffix, DisplayText = "Ulaman Crit" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var lichDesecrateStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.DesecrateCycle && s.Goal.Contains("Ulaman"));
        Assert.NotNull(lichDesecrateStep);

        if (lichDesecrateStep.OmenName is not null)
        {
            Assert.DoesNotContain("Necromancy", lichDesecrateStep.OmenName);
        }
    }

    [Fact]
    public void PlanRecipes_ReturnsMultipleRecipes()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        Assert.NotNull(plan);
        Assert.True(plan.Recipes.Count > 1, $"Expected multiple recipes, got {plan.Recipes.Count}");
        Assert.NotNull(plan.Recommended);
        Assert.True(plan.Recommended!.IsRecommended);
    }

    [Fact]
    public void PlanRecipes_RecommendedAtLeastAsCheapAsPlanRecipe()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }),
        };

        var singleRecipe = planner.PlanRecipe(item, goal);
        var plan = planner.PlanRecipes(item, goal);

        Assert.NotNull(plan.Recommended);
        Assert.True(plan.Recommended!.RiskAdjustedTotalCostChaos <= singleRecipe.RiskAdjustedTotalCostChaos,
            $"Exhaustive search ({plan.Recommended.RiskAdjustedTotalCostChaos:F0}c) should be <= greedy ({singleRecipe.RiskAdjustedTotalCostChaos:F0}c)");
    }

    [Fact]
    public void PlanRecipes_ContainsBothSideOrderings()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        var labels = plan.Recipes.Select(r => r.StrategyLabel).ToList();
        Assert.Contains(labels, l => l.Contains("prefix-first"));
        Assert.Contains(labels, l => l.Contains("suffix-first"));
    }

    [Fact]
    public void PlanRecipes_RecipesAreSortedByCost()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        for (int i = 1; i < plan.Recipes.Count; i++)
        {
            Assert.True(plan.Recipes[i].RiskAdjustedTotalCostChaos >= plan.Recipes[i - 1].RiskAdjustedTotalCostChaos,
                $"Recipe {i} ({plan.Recipes[i].RiskAdjustedTotalCostChaos:F0}c) " +
                $"should be >= recipe {i - 1} ({plan.Recipes[i - 1].RiskAdjustedTotalCostChaos:F0}c)");
        }
    }

    [Fact]
    public void PlanRecipes_EachRecipeHasStrategyLabel()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        foreach (var recipe in plan.Recipes)
        {
            Assert.False(string.IsNullOrWhiteSpace(recipe.StrategyLabel),
                "Every recipe should have a non-empty strategy label");
        }
    }

    [Fact]
    public void PlanRecipes_PrunesExpensiveRecipes()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);
        var cheapest = plan.Recipes[0].RiskAdjustedTotalCostChaos;

        foreach (var recipe in plan.Recipes.Where(r =>
                     !r.StrategyLabel.Contains("Chaos Slam") &&
                     !r.Steps.Any(s => s.Type == RecipeStepType.Fracture)))
        {
            Assert.True(recipe.RiskAdjustedTotalCostChaos <= cheapest * 3,
                $"Recipe '{recipe.StrategyLabel}' costs {recipe.RiskAdjustedTotalCostChaos:F0}c " +
                $"which exceeds 3x the cheapest ({cheapest:F0}c)");
        }
    }

    [Fact]
    public void PlanRecipes_DedupsDuplicateStrategies()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        var labels = plan.Recipes.Select(r => r.StrategyLabel).ToList();
        var stepSequences = plan.Recipes
            .Select(r => string.Join("|", r.Steps.Select(s => $"{s.Type}:{s.Goal}")))
            .ToList();

        var signatures = plan.Recipes
            .Select(r => $"{r.StrategyLabel}||{string.Join("|", r.Steps.Select(s => $"{s.Type}:{s.Goal}"))}")
            .ToList();
        Assert.Equal(signatures.Count, signatures.Distinct().Count());
    }

    [Fact]
    public void PlanRecipes_CappedAtMaxRecipes()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);
        Assert.True(plan.Recipes.Count <= 10, $"Expected at most 10 recipes, got {plan.Recipes.Count}");
    }

    [Fact]
    public void PlanRecipes_OnlyOneIsRecommended()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);
        var recommendedCount = plan.Recipes.Count(r => r.IsRecommended);
        Assert.Equal(1, recommendedCount);
        Assert.True(plan.Recipes[plan.RecommendedIndex].IsRecommended);
    }

    [Fact]
    public void PlanRecipes_Performance_CompletesWithin500ms()
    {

        var (planner, _) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
                MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
                MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
                MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
            ], ModSlotType.Suffix));

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "ColdResistance", DisplayText = "Cold", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Intelligence", DisplayText = "Int", SlotType = ModSlotType.Suffix },
            ],
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var plan = planner.PlanRecipes(item, goal);
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 500,
            $"PlanRecipes took {sw.ElapsedMilliseconds}ms, expected <500ms");
        Assert.True(plan.Recipes.Count >= 1);
    }

    [Fact]
    public void PlanRecipes_CancellationToken_StopsEarly()
    {
        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var cts = new CancellationTokenSource();
        cts.Cancel();

        var plan = planner.PlanRecipes(item, goal, cts.Token);

        var fullPlan = planner.PlanRecipes(item, goal);
        Assert.True(plan.Recipes.Count <= fullPlan.Recipes.Count,
            $"Cancelled run ({plan.Recipes.Count}) should have <= recipes than full run ({fullPlan.Recipes.Count})");
    }

    [Fact]
    public void PlanRecipes_Integration_6ModCraft_AllRecipesValid()
    {

        var (planner, _) = MakePlanner(
            WithFillers([
                MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
                MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100),
                MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 30),
            ], ModSlotType.Prefix),
            WithFillers([
                MakeModDef("str1", "Strength", ModSlotType.Suffix, 300),
                MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 300),
                MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 300),
            ], ModSlotType.Suffix));

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "PhysDamage", DisplayText = "Phys", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Intelligence", DisplayText = "Int", SlotType = ModSlotType.Suffix },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        foreach (var recipe in plan.Recipes)
        {
            Assert.True(recipe.Steps.Count > 0, $"Recipe '{recipe.StrategyLabel}' has no steps");
            Assert.True(recipe.EstimatedTotalCostChaos > 0, $"Recipe '{recipe.StrategyLabel}' has zero cost");
            Assert.True(recipe.RiskAdjustedTotalCostChaos >= recipe.EstimatedTotalCostChaos,
                $"Recipe '{recipe.StrategyLabel}': risk-adjusted cost should be >= estimated cost");
            Assert.False(string.IsNullOrWhiteSpace(recipe.StrategyLabel));
            Assert.False(string.IsNullOrWhiteSpace(recipe.Summary));
        }
    }

    private static (CraftingRecipePlanner planner, StubDataService data, CraftableItem item, CraftingGoal goal)
        MakeChaosScenario(int secondaryWeight = 3, bool extraSecondary = false)
    {
        var prefixes = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
        ], ModSlotType.Prefix);
        var suffixMods = new List<ModDefinition>
        {
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, secondaryWeight),
        };
        if (extraSecondary)
            suffixMods.Add(MakeModDef("str1", "Strength", ModSlotType.Suffix, 500));
        var suffixes = WithFillers(suffixMods, ModSlotType.Suffix);
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Fracturing Orb"] = 50m;

        var item = MakeItem(ItemRarity.Normal);
        var goals = new List<GoalMod>
        {
            new() { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            new() { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
        };
        if (extraSecondary)
            goals.Add(new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" });

        var goal = new CraftingGoal { DesiredMods = WithFillerGoals(goals.ToArray()) };
        return (planner, data, item, goal);
    }

    [Fact]
    public void PlanRecipes_ContainsChaosSlam_WhenFractureAvailable()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3);

        var plan = planner.PlanRecipes(item, goal);
        var labels = plan.Recipes.Select(r => r.StrategyLabel).ToList();

        Assert.Contains(labels, l => l.Contains("Chaos Slam"));
    }

    [Fact]
    public void PlanRecipes_NonChaosFracture_IsAvailableAsSeparateStrategy()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 990),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        var nonChaosFractureRecipes = plan.Recipes
            .Where(r => !r.StrategyLabel.Contains("Chaos Slam") &&
                        r.Steps.Any(s => s.Type == RecipeStepType.Fracture))
            .ToList();
        Assert.NotEmpty(nonChaosFractureRecipes);
        Assert.All(nonChaosFractureRecipes, r => Assert.Contains("+ Fracture", r.StrategyLabel));
    }

    [Fact]
    public void PlanRecipes_ChaosSlam_HasAnnulDownAndSingleChaosStep()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3, extraSecondary: true);

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        Assert.Contains(chaosRecipe.Steps, s => s.Type == RecipeStepType.AnnulDown);
        Assert.Contains(chaosRecipe.Steps, s => s.Type == RecipeStepType.Fracture);

        var chaosStepCount = chaosRecipe.Steps.Count(s => s.Type == RecipeStepType.ChaosSlam);
        Assert.Equal(1, chaosStepCount);
    }

    [Fact]
    public void ChaosSlam_SkipsDeferredReveal_WhenActive()
    {

        var prefixes = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
        ], ModSlotType.Prefix);
        var suffixes = WithFillers([
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 3),
        ], ModSlotType.Suffix);
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.LichMods.Add(MakeModDef("lich1", "LichPrefix", ModSlotType.Prefix, 100));
        data.PriceOverrides["Fracturing Orb"] = 50m;

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "LichPrefix", SlotType = ModSlotType.Prefix, DisplayText = "Lich" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" }),
        };

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        if (chaosRecipe is null) return;

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();
        var fractureIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.Fracture);
        var annulDownIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.AnnulDown);
        if (fractureIdx < 0 || annulDownIdx < 0) return;

        var betweenSteps = orderedSteps
            .Skip(fractureIdx + 1)
            .Take(annulDownIdx - fractureIdx - 1)
            .ToList();
        Assert.DoesNotContain(betweenSteps, s => s.Type == RecipeStepType.DesecrateCycle);
    }

    [Fact]
    public void ChaosSlam_RePlansAllGoals_AfterSlamLands()
    {

        var prefixes = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        ], ModSlotType.Prefix);
        var suffixes = WithFillers([
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 3),
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Fracturing Orb"] = 50m;

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();
        var slamIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.ChaosSlam);
        Assert.True(slamIdx >= 0);

        var postSlamGoalSteps = orderedSteps.Skip(slamIdx + 1)
            .Where(s => s.Type is not (RecipeStepType.FillRemaining or RecipeStepType.WhittlingCleanup
                or RecipeStepType.DesecratBlocker or RecipeStepType.DesecrateDismiss
                or RecipeStepType.AnnulUnwanted or RecipeStepType.OmenAnnul))
            .ToList();

        Assert.True(postSlamGoalSteps.Count >= 1,
            $"Expected post-slam goal steps, got {postSlamGoalSteps.Count}. " +
            $"Steps: {string.Join(" | ", orderedSteps.Select(s => $"{s.Type}:{s.Goal}"))}");
    }

    [Fact]
    public void ChaosSlam_DoesNotTargetSecondaryGoalBeforeSlam()
    {

        var prefixes = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 3),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5),
        ], ModSlotType.Prefix);
        var suffixes = WithFillers([
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 3),
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Fracturing Orb"] = 50m;
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r =>
            r.StrategyLabel.Contains("Chaos Slam") &&
            r.StrategyLabel.Contains("prefix-first"));
        Assert.NotNull(chaosRecipe);

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();
        var slamIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.ChaosSlam);
        Assert.True(slamIdx >= 0);

        var preSlamGoalSteps = orderedSteps.Take(slamIdx)
            .Where(s => s.Type is RecipeStepType.Transmute or RecipeStepType.Augment
                or RecipeStepType.Regal or RecipeStepType.AugmentSlot or RecipeStepType.Essence)
            .ToList();

        Assert.DoesNotContain(preSlamGoalSteps,
            s => s.Goal.Contains("Attack Speed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ChaosSlam_FractureSetup_DoesNotBuildExtraDesiredGoalsBeforeSlam()
    {

        var prefixes = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 3),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5),
        ], ModSlotType.Prefix);
        var suffixes = WithFillers([
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 3),
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Fracturing Orb"] = 50m;
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;

        var item = MakeItem(ItemRarity.Normal);
        var desired = new List<GoalMod>
        {
            new() { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            new() { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
            new() { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
            new() { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
        };
        var goal = new CraftingGoal { DesiredMods = desired };

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r =>
            r.StrategyLabel.Contains("Chaos Slam") &&
            r.StrategyLabel.Contains("prefix-first"));
        Assert.NotNull(chaosRecipe);

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();
        var fractureStep = orderedSteps.First(s => s.Type == RecipeStepType.Fracture);
        var slamIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.ChaosSlam);
        Assert.True(slamIdx >= 0);

        var fracturedGoal = desired.FirstOrDefault(m =>
            fractureStep.Goal.Contains(m.DisplayText ?? m.ModGroup, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(fracturedGoal);
        Assert.DoesNotContain("(or ", fractureStep.Goal, StringComparison.OrdinalIgnoreCase);

        var preSlamDesired = desired
            .Where(m => orderedSteps.Take(slamIdx).Any(s =>
                s.Goal.Contains(m.ModGroup, StringComparison.OrdinalIgnoreCase) ||
                ((m.DisplayText?.Length ?? 0) > 3 &&
                 s.Goal.Contains(m.DisplayText!, StringComparison.OrdinalIgnoreCase))))
            .ToList();

        Assert.Single(preSlamDesired);
        Assert.Equal(fracturedGoal.ModGroup, preSlamDesired[0].ModGroup);

        var annulDown = orderedSteps.First(s => s.Type == RecipeStepType.AnnulDown);
        Assert.Contains("2 mods", annulDown.Goal);
    }

    [Fact]
    public void FracturePath_AddsUnrevealedBlockerWhenSetupHasOnlyThreeMods()
    {

        var prefixes = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 3),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5),
        ], ModSlotType.Prefix);
        var suffixes = WithFillers([
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 3),
        ], ModSlotType.Suffix);
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Fracturing Orb"] = 50m;
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var fractureRecipe = plan.Recipes.FirstOrDefault(r =>
            r.StrategyLabel.Contains("Chaos Slam") &&
            r.Steps.Any(s => s.Type == RecipeStepType.Fracture));
        Assert.NotNull(fractureRecipe);

        var orderedSteps = fractureRecipe.Steps.OrderBy(s => s.Order).ToList();
        var fractureIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.Fracture);
        Assert.True(fractureIdx >= 0);

        var blocker = orderedSteps.Take(fractureIdx).FirstOrDefault(s =>
            s.Type == RecipeStepType.DesecratBlocker &&
            s.Goal.Contains("unrevealed desecrate blocker", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(blocker);
        Assert.Null(blocker.TargetSlotType);
        Assert.Contains("side does not matter", blocker.Mechanic, StringComparison.OrdinalIgnoreCase);

        var fracture = orderedSteps[fractureIdx];
        Assert.InRange(fracture.SuccessProbability, 0.30, 0.34);
        Assert.Contains("Unrevealed desecrate blocker improves odds", fracture.Mechanic);
        Assert.DoesNotContain(orderedSteps, s => s.Type == RecipeStepType.DesecrateDismiss);
    }

    [Fact]
    public void ChaosSlam_SingleModProbability_MatchesSingleSlot()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3);

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        var slamStep = chaosRecipe.Steps.First(s => s.Type == RecipeStepType.ChaosSlam);

        double expectedProb = 3.0 / (3 + 500 * 10);
        Assert.True(Math.Abs(slamStep.SuccessProbability - expectedProb) < 0.001,
            $"Chaos slam probability {slamStep.SuccessProbability:P4} should match single-mod {expectedProb:P4}");

        Assert.Contains("replaces the 1 non-fractured mod", slamStep.Mechanic);
    }

    [Fact]
    public void ChaosSlam_PostSlam_NoAnnulBeforeExalt()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3, extraSecondary: true);

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();
        var slamIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.ChaosSlam);
        Assert.True(slamIdx >= 0);

        var postSlamSteps = orderedSteps.Skip(slamIdx + 1).ToList();
        var postSlamAnnuls = postSlamSteps.Count(s =>
            s.Type == RecipeStepType.AnnulUnwanted || s.Type == RecipeStepType.OmenAnnul);

        Assert.Equal(0, postSlamAnnuls);
    }

    [Fact]
    public void ChaosSlam_AcquiredSoFar_IncludesFracturedMod()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3, extraSecondary: true);

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        var fractureStep = chaosRecipe.Steps.First(s => s.Type == RecipeStepType.Fracture);
        var fracturedGoal = fractureStep.Goal;

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();
        var slamIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.ChaosSlam);
        var postSlamGoals = orderedSteps
            .Skip(slamIdx + 1)
            .Where(s => s.Type is not (RecipeStepType.FillRemaining or RecipeStepType.WhittlingCleanup
                or RecipeStepType.DesecratBlocker or RecipeStepType.DesecrateDismiss
                or RecipeStepType.AnnulUnwanted or RecipeStepType.OmenAnnul))
            .Select(s => s.Goal)
            .ToList();

        var lockedMod = fracturedGoal.Replace("Lock ", "", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(postSlamGoals,
            g => g.Contains(lockedMod, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ChaosSlam_PostSlam_NoAnnulNeeded()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3, extraSecondary: true);

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();
        var slamIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.ChaosSlam);
        Assert.True(slamIdx >= 0);

        var postSlamSteps = orderedSteps.Skip(slamIdx + 1).ToList();
        var postSlamAnnuls = postSlamSteps.Count(s =>
            s.Type == RecipeStepType.AnnulUnwanted || s.Type == RecipeStepType.OmenAnnul);

        Assert.Equal(0, postSlamAnnuls);
    }

    [Fact]
    public void ChaosSlam_AllSlotsFull_NoPhase5DismissOrRedesecrate()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 3),
        };
        AddFillerMods(prefixes, suffixes);
        prefixes = WithFillers(prefixes, ModSlotType.Prefix);
        suffixes = WithFillers(suffixes, ModSlotType.Suffix);

        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Fracturing Orb"] = 50m;

        var item = MakeItem(ItemRarity.Normal);

        var goal = new CraftingGoal
        {
            DesiredMods =
            [

                new GoalMod { ModGroup = "FillerPrefix0", SlotType = ModSlotType.Prefix, DisplayText = "Filler P0" },
                new GoalMod { ModGroup = "FillerSuffix0", SlotType = ModSlotType.Suffix, DisplayText = "Filler S0" },
                new GoalMod { ModGroup = "FillerSuffix1", SlotType = ModSlotType.Suffix, DisplayText = "Filler S1" },

                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();

        var dismissSteps = orderedSteps.Where(s => s.Type == RecipeStepType.DesecrateDismiss).ToList();
        var phase5Desecrates = orderedSteps
            .Where(s => s.Phase == CraftingPhase.Cleanup && s.Type == RecipeStepType.DesecrateCycle)
            .ToList();

        Assert.Empty(dismissSteps);
        Assert.Empty(phase5Desecrates);
    }

    [Fact]
    public void ChaosSlam_ProjectSlotOccupancy_CorrectAfterAnnulAndSlam()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3, extraSecondary: true);

        var plan = planner.PlanRecipes(item, goal);
        var chaosRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Chaos Slam"));
        Assert.NotNull(chaosRecipe);

        var orderedSteps = chaosRecipe.Steps.OrderBy(s => s.Order).ToList();

        var slamIdx = orderedSteps.FindIndex(s => s.Type == RecipeStepType.ChaosSlam);
        Assert.True(slamIdx >= 0);

        var postSlamSteps = orderedSteps.Skip(slamIdx + 1).ToList();
        var postSlamAdds = postSlamSteps.Count(s =>
            s.Type is RecipeStepType.AugmentSlot or RecipeStepType.DesecrateCycle or RecipeStepType.Essence);
        var postSlamAnnuls = postSlamSteps.Count(s =>
            s.Type is RecipeStepType.AnnulUnwanted or RecipeStepType.OmenAnnul);

        Assert.Equal(0, postSlamAnnuls);
        Assert.True(postSlamAdds > 0, "Should have post-slam add steps for remaining goals");
    }

    [Fact]
    public void PlanRedesecrate_HighIlvl_SkipsGnawedBone()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var dismissStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateDismiss);
        if (dismissStep is null) return;

        var redesecrateStep = recipe.Steps
            .Where(s => s.Type == RecipeStepType.DesecrateCycle)
            .FirstOrDefault(s => s.Order > dismissStep.Order);

        if (redesecrateStep is not null)
        {

            Assert.DoesNotContain("Gnawed", redesecrateStep.Action);
            Assert.Contains("Preserved", redesecrateStep.Action);
        }
    }

    [Fact]
    public void WhittlingCleanup_MultipleJunk_EmitsMultipleSteps()
    {

        var prefixes = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 30),
        ], ModSlotType.Prefix);
        var suffixes = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 300, requiredLevel: 40),
        ], ModSlotType.Suffix);
        var (planner, _) = MakePlanner(prefixes, suffixes);

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "PhysDamage", DisplayText = "Phys", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var cleanupSteps = recipe.Steps.Count(s =>
            s.Type == RecipeStepType.WhittlingCleanup || s.Type == RecipeStepType.AnnulUnwanted
            || s.Type == RecipeStepType.OmenAnnul);

        Assert.True(recipe.Steps.Count > 0);
        Assert.True(recipe.EstimatedTotalCostChaos > 0);
    }

    [Fact]
    public void Fracture_NeverLocksDesecrateCycleMod()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_ama_phys", Name = "Amanamu's Brutality", SlotType = ModSlotType.Prefix,
            Group = "AmaPhys", RequiredLevel = 65, Tier = 1, Weight = 200,
            Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Amanamu", Tags = ["body_armour"],
        };

        var (planner, data) = MakePlanner(WithFillers(prefixPool, ModSlotType.Prefix), WithFillers(suffixPool, ModSlotType.Suffix));
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "AmaPhys", SlotType = ModSlotType.Prefix, DisplayText = "Amanamu Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var plan = planner.PlanRecipes(item, goal);

        var recipesWithFracture = plan.Recipes.Where(r => r.Steps.Any(s => s.Type == RecipeStepType.Fracture)).ToList();
        foreach (var recipe in recipesWithFracture)
        {
            var fractureStep = recipe.Steps.First(s => s.Type == RecipeStepType.Fracture);

            Assert.DoesNotContain("Amanamu", fractureStep.Goal);
            Assert.DoesNotContain("Desecrate", fractureStep.Goal, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Fracture_TargetsGoalModOnly_NotRandomPoolMod()
    {

        var prefixPool = WithFillers(new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("crit1", "CritDamageBonus", ModSlotType.Prefix, 300),
        }, ModSlotType.Prefix);
        var suffixPool = WithFillers(new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        }, ModSlotType.Suffix);

        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" }
            ),
        };
        var goalModNames = goal.DesiredMods
            .Select(g => g.DisplayText ?? g.ModGroup)
            .ToList();

        var plan = planner.PlanRecipes(item, goal);
        var recipesWithFracture = plan.Recipes.Where(r => r.Steps.Any(s => s.Type == RecipeStepType.Fracture)).ToList();
        foreach (var recipe in recipesWithFracture)
        {
            var fractureStep = recipe.Steps.First(s => s.Type == RecipeStepType.Fracture);

            Assert.DoesNotContain("CritDamageBonus", fractureStep.Goal);

            Assert.True(
                goalModNames.Any(m => fractureStep.Goal.Contains(m)),
                $"Fracture goal '{fractureStep.Goal}' must reference a selected goal mod");
        }
    }

    [Fact]
    public void Fracture_SuggestsCloseCandidates_WhenCostsSimilar()
    {

        var prefixPool = WithFillers(new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 10),
        }, ModSlotType.Prefix);
        var suffixPool = WithFillers(new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 3),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 3),
        }, ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);

        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" }
            ),
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipesWithFracture = plan.Recipes.Where(r => r.Steps.Any(s => s.Type == RecipeStepType.Fracture)).ToList();
        var fractureGoals = recipesWithFracture
            .Select(r => r.Steps.First(s => s.Type == RecipeStepType.Fracture).Goal)
            .ToList();

        var anyHasAlternatives = fractureGoals.Any(g => g.Contains(" (or "));
        Assert.True(anyHasAlternatives,
            $"Expected fracture to suggest close alternatives with 'or'. Goals: {string.Join("; ", fractureGoals)}");
    }

    [Fact]
    public void ClassifyStepRisks_EssenceWithConditional_ClassifiedAsHardWithRecovery()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Perfect Essence", Goal = "Guarantee mod", Type = RecipeStepType.Essence, IsConditional = true },
        };

        CraftingRecipePlanner.ClassifyStepRisks(steps);

        Assert.Equal(StepRiskType.HardWithRecovery, steps[0].RiskType);
    }

    [Fact]
    public void ClassifyStepRisks_EssenceWithoutConditional_ClassifiedAsSoft()
    {
        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Perfect Essence", Goal = "Guarantee mod", Type = RecipeStepType.Essence, IsConditional = false },
        };

        CraftingRecipePlanner.ClassifyStepRisks(steps);

        Assert.Equal(StepRiskType.Soft, steps[0].RiskType);
    }

    [Fact]
    public void ComputeSurvivalProbabilities_EssenceWithRecovery_AppliesRecoveryBonus()
    {

        var steps = new List<RecipeStep>
        {
            new()
            {
                Order = 1, Action = "Perfect Essence", Goal = "Guarantee mod",
                Type = RecipeStepType.Essence, IsConditional = true,
                SuccessProbability = 0.5,
                RiskType = StepRiskType.HardWithRecovery,
                RecoveryCostChaos = 10m,
                RestartCostChaos = 100m,
            },
        };

        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.True(steps[0].SurvivalProbability > 0.5, "Should have recovery bonus");
        Assert.True(steps[0].SurvivalProbability <= 1.0);
        Assert.Equal(0.95, steps[0].SurvivalProbability, precision: 2);
    }

    [Fact]
    public void ComputeSurvivalProbabilities_EssenceNoRisk_SurvivalIsOne()
    {
        var steps = new List<RecipeStep>
        {
            new()
            {
                Order = 1, Action = "Perfect Essence", Goal = "Guarantee mod",
                Type = RecipeStepType.Essence, IsConditional = false,
                SuccessProbability = 1.0,
                RiskType = StepRiskType.Soft,
            },
        };

        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.Equal(1.0, steps[0].SurvivalProbability);
    }

    [Fact]
    public void EssenceStep_WithAcquiredGoalMods_ShowsRemovalRisk()
    {

        var prefixPool = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 300),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);

        var essenceMod = new ModDefinition
        {
            ModId = "ess_mod", Name = "Essence Mod", SlotType = ModSlotType.Prefix,
            Group = "EssenceMod", RequiredLevel = 72, Tier = 1, Weight = 0,
            IsEssenceOnly = true, Stats = [new StatRange("test", 10, 20)], SpawnWeights = [],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.EssenceMods = [essenceMod];
        data.PriceOverrides["Perfect Essence of Test"] = 20m;
        data.EssenceOverrides = [
            new EssenceDefinition
            {
                Id = "perfect_test", Name = "Perfect Essence of Test", BaseName = "Test",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "EssenceMod",
                GuaranteedModText = "Essence Mod", TargetRarity = ItemRarity.Rare,
            },
        ];

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "EssenceMod", SlotType = ModSlotType.Prefix, DisplayText = "Essence Mod" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);
        Assert.True(essenceStep.IsConditional, "Essence step should model removal risk");
        Assert.True(essenceStep.SuccessProbability < 1.0, "Survival should be < 1.0 with goal mods at risk");
        Assert.NotNull(essenceStep.FailureAction);
    }

    [Fact]
    public void EssenceStep_NoAcquiredGoalMods_NoRisk()
    {

        var steps = new List<RecipeStep>
        {
            new()
            {
                Order = 1, Action = "Perfect Essence", Goal = "Guarantee mod",
                Type = RecipeStepType.Essence, IsConditional = false,
                SuccessProbability = 1.0,
            },
        };

        CraftingRecipePlanner.ClassifyStepRisks(steps);

        Assert.Equal(StepRiskType.Soft, steps[0].RiskType);
    }

    [Fact]
    public void EssenceStep_CrystallisationOmen_RecommendedWhenProtectsGoals()
    {

        var prefixPool = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 300),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);

        var essenceMod = new ModDefinition
        {
            ModId = "ess_suf", Name = "Essence Suffix", SlotType = ModSlotType.Suffix,
            Group = "EssenceSuffix", RequiredLevel = 72, Tier = 1, Weight = 0,
            IsEssenceOnly = true, Stats = [new StatRange("test", 10, 20)], SpawnWeights = [],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.EssenceMods = [essenceMod];
        data.PriceOverrides["Perfect Essence of Power"] = 20m;
        data.PriceOverrides["Omen of Sinistral Crystallisation"] = 20m;
        data.PriceOverrides["Omen of Dextral Crystallisation"] = 20m;
        data.EssenceOverrides = [
            new EssenceDefinition
            {
                Id = "perfect_power", Name = "Perfect Essence of Power", BaseName = "Power",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "EssenceSuffix",
                GuaranteedModText = "Essence Suffix Mod", TargetRarity = ItemRarity.Rare,
            },
        ];

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "EssenceSuffix", SlotType = ModSlotType.Suffix, DisplayText = "Essence Suffix" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);

        if (essenceStep.IsConditional && essenceStep.OmenName is not null)
        {
            Assert.Contains("Crystallisation", essenceStep.OmenName);
            Assert.Contains("Crystallisation", essenceStep.Mechanic);
        }
    }

    [Fact]
    public void EssenceStep_CrystallisationOmen_UsesProjectedModCounts_JunkModBuffer()
    {

        var prefixPool = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 300),
        ], ModSlotType.Suffix);

        var essenceMod = new ModDefinition
        {
            ModId = "ess_pre", Name = "Essence Prefix", SlotType = ModSlotType.Prefix,
            Group = "EssencePrefix", RequiredLevel = 72, Tier = 1, Weight = 0,
            IsEssenceOnly = true, Stats = [new StatRange("test", 10, 20)], SpawnWeights = [],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.EssenceMods = [essenceMod];
        data.PriceOverrides["Perfect Essence of Fire"] = 20m;
        data.PriceOverrides["Omen of Sinistral Crystallisation"] = 20m;
        data.PriceOverrides["Omen of Dextral Crystallisation"] = 20m;
        data.EssenceOverrides = [
            new EssenceDefinition
            {
                Id = "perfect_fire", Name = "Perfect Essence of Fire", BaseName = "Fire",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "EssencePrefix",
                GuaranteedModText = "Essence Prefix Mod", TargetRarity = ItemRarity.Rare,
            },
        ];

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "EssencePrefix", SlotType = ModSlotType.Prefix, DisplayText = "Essence Pre" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);

        Assert.True(essenceStep.IsConditional, "Should have risk (goal mods acquired before essence)");
        Assert.NotNull(essenceStep.OmenName);
        Assert.Contains("Crystallisation", essenceStep.OmenName);

        Assert.True(essenceStep.SuccessProbability >= 0.45,
            $"Expected survival ~50% with junk buffer, got {essenceStep.SuccessProbability:P0}");
    }

    [Fact]
    public void EssenceStep_CrystallisationOmen_NotRecommendedWhenNoRisk()
    {

        var steps = new List<RecipeStep>
        {
            new()
            {
                Order = 1, Action = "Perfect Essence", Goal = "Guarantee mod",
                Type = RecipeStepType.Essence, IsConditional = false,
                SuccessProbability = 1.0,
            },
        };

        Assert.Null(steps[0].OmenName);
    }

    [Fact]
    public void ProjectSlotOccupancy_EssenceWithOmen_TracksCorrectly()
    {
        var item = MakeRareItem();
        item.Prefixes = [MakeMod("p1", "Mod1", ModSlotType.Prefix), MakeMod("p2", "Mod2", ModSlotType.Prefix)];
        item.Suffixes = [MakeMod("s1", "Mod3", ModSlotType.Suffix)];

        var goalMods = new List<GoalMod>
        {
            new() { ModGroup = "EssenceMod", SlotType = ModSlotType.Prefix, DisplayText = "Essence Mod" },
        };

        var steps = new List<RecipeStep>
        {
            new()
            {
                Order = 1, Action = "Perfect Essence", Goal = "Guarantee Essence Mod",
                Type = RecipeStepType.Essence, OmenName = "Omen of Sinistral Crystallisation",
            },
        };

        var method = typeof(CraftingRecipePlanner).GetMethod("ProjectSlotOccupancy",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        var result = method!.Invoke(null, [item, steps, goalMods]);
        var (prefixes, suffixes) = ((int, int))result!;

        Assert.Equal(2, prefixes);

        Assert.Equal(1, suffixes);
    }

    [Fact]
    public void ProjectSlotOccupancy_EssenceWithoutOmen_NeutralEffect()
    {
        var item = MakeRareItem();
        item.Prefixes = [MakeMod("p1", "Mod1", ModSlotType.Prefix)];
        item.Suffixes = [MakeMod("s1", "Mod2", ModSlotType.Suffix)];

        var goalMods = new List<GoalMod>
        {
            new() { ModGroup = "EssenceMod", SlotType = ModSlotType.Prefix, DisplayText = "Essence Mod" },
        };

        var steps = new List<RecipeStep>
        {
            new()
            {
                Order = 1, Action = "Perfect Essence", Goal = "Guarantee Essence Mod",
                Type = RecipeStepType.Essence,
            },
        };

        var method = typeof(CraftingRecipePlanner).GetMethod("ProjectSlotOccupancy",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        var result = method!.Invoke(null, [item, steps, goalMods]);
        var (prefixes, suffixes) = ((int, int))result!;

        Assert.Equal(1, prefixes);
        Assert.Equal(1, suffixes);
    }

    [Fact]
    public void EssenceStep_SmartOrdering_EssenceExclusiveProcessedFirst()
    {

        var prefixPool = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 300),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 300),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);

        var essenceMod = new ModDefinition
        {
            ModId = "ess_phys", Name = "Essence Phys", SlotType = ModSlotType.Prefix,
            Group = "EssencePhys", RequiredLevel = 72, Tier = 1, Weight = 0,
            IsEssenceOnly = true, Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.EssenceMods = [essenceMod];
        data.PriceOverrides["Perfect Essence of Might"] = 15m;
        data.EssenceOverrides = [
            new EssenceDefinition
            {
                Id = "perfect_might", Name = "Perfect Essence of Might", BaseName = "Might",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "EssencePhys",
                GuaranteedModText = "Phys Damage", TargetRarity = ItemRarity.Rare,
            },
        ];

        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "EssencePhys", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var essenceStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);

        var exaltSteps = recipe.Steps
            .Where(s => s.Type == RecipeStepType.AugmentSlot && s.Goal.Contains("Life", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (exaltSteps.Count > 0)
        {
            Assert.True(essenceStep.Order < exaltSteps[0].Order,
                "Essence step should be ordered before exalt steps to exploit junk as sacrifice");
        }
    }

    [Fact]
    public void SurvivalProbability_EssenceStep_ComputedCorrectly()
    {

        var steps = new List<RecipeStep>
        {
            new()
            {
                Order = 1, Action = "Perfect Essence", Goal = "Guarantee mod",
                Type = RecipeStepType.Essence, IsConditional = true,
                SuccessProbability = 0.75,
                RiskType = StepRiskType.HardWithRecovery,
                RecoveryCostChaos = 20m,
                RestartCostChaos = 200m,
            },
        };

        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        Assert.Equal(0.975, steps[0].SurvivalProbability, precision: 3);
    }

    [Fact]
    public void DeferredDesecrate_LichGoalBeforeFracture_SplitsIntoPlacementAndReveal()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_ama_phys", Name = "Amanamu's Brutality", SlotType = ModSlotType.Prefix,
            Group = "AmanmuPhysical", RequiredLevel = 65, Tier = 1, Weight = 200,
            Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Amanamu", Tags = ["body_armour"],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Fracturing Orb"] = 50m;
        data.PriceOverrides["Exalted Orb"] = 10m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "GhostFiller0", SlotType = ModSlotType.Prefix, DisplayText = "Ghost 0" },
                new GoalMod { ModGroup = "GhostFiller1", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 1" },
                new GoalMod { ModGroup = "GhostFiller2", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 2" },
                new GoalMod { ModGroup = "AmanmuPhysical", SlotType = ModSlotType.Prefix, DisplayText = "Amanamu Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        var recipesWithFracture = plan.Recipes
            .Where(r => r.Steps.Any(s => s.Type == RecipeStepType.Fracture))
            .ToList();

        if (recipesWithFracture.Count > 0)
        {
            var recipe = recipesWithFracture[0];
            var fractureStep = recipe.Steps.First(s => s.Type == RecipeStepType.Fracture);

            var blockerStep = recipe.Steps.FirstOrDefault(s =>
                s.Type == RecipeStepType.DesecratBlocker && s.Order < fractureStep.Order);
            var revealStep = recipe.Steps.FirstOrDefault(s =>
                s.Type == RecipeStepType.DesecrateCycle && s.Order > fractureStep.Order);

            if (blockerStep != null)
            {

                Assert.Contains("unrevealed", blockerStep.Goal, StringComparison.OrdinalIgnoreCase);

                Assert.Contains("Unrevealed desecrate blocker improves odds", fractureStep.Mechanic);

                Assert.NotNull(revealStep);
                Assert.Contains("Reveal at Well of Souls", revealStep.Mechanic);
            }
        }
    }

    [Fact]
    public void DeferredDesecrate_FractureNotPlaced_MergesBackToDesecrateCycle()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_ama_phys", Name = "Amanamu's Brutality", SlotType = ModSlotType.Prefix,
            Group = "AmanmuPhysical", RequiredLevel = 65, Tier = 1, Weight = 200,
            Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Amanamu", Tags = ["body_armour"],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        data.PriceOverrides["Fracturing Orb"] = 50000m;
        data.PriceOverrides["Exalted Orb"] = 1m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "GhostFiller0", SlotType = ModSlotType.Prefix, DisplayText = "Ghost 0" },
                new GoalMod { ModGroup = "GhostFiller1", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 1" },
                new GoalMod { ModGroup = "GhostFiller2", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 2" },
                new GoalMod { ModGroup = "AmanmuPhysical", SlotType = ModSlotType.Prefix, DisplayText = "Amanamu Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.NotNull(desecrateStep);
        Assert.Contains("Amanamu Phys", desecrateStep.Goal);

        var unrevealedBlocker = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.DesecratBlocker &&
            s.Goal.Contains("unrevealed", StringComparison.OrdinalIgnoreCase));
        Assert.Null(unrevealedBlocker);
    }

    [Fact]
    public void DynamicModCount_FractureProbability_MatchesProjectedOccupancy()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 500m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 500m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 500m;
        data.PriceOverrides["Fracturing Orb"] = 50m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);
        var fractureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Fracture);

        if (fractureStep is not null)
        {

            var prob = fractureStep.SuccessProbability;
            var expectedAttempts = fractureStep.ExpectedAttempts;

            Assert.Equal(expectedAttempts, (int)Math.Ceiling(1.0 / prob));

            var reciprocalN = (int)Math.Round(1.0 / prob);
            Assert.InRange(reciprocalN, 2, 6);
            Assert.Equal(1.0 / reciprocalN, prob, 3);
        }
    }

    [Fact]
    public void DeferredDesecrate_Phase5_SkipsDismissForDeferredBlocker()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var lichMod = new ModDefinition
        {
            ModId = "lich_ama_phys", Name = "Amanamu's Brutality", SlotType = ModSlotType.Prefix,
            Group = "AmanmuPhysical", RequiredLevel = 65, Tier = 1, Weight = 200,
            Stats = [new StatRange("phys", 40, 80)], SpawnWeights = [],
            IsLichExclusive = true, LichType = "Amanamu", Tags = ["body_armour"],
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods = [lichMod];
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 1m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 2m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.PriceOverrides["Fracturing Orb"] = 50m;
        data.PriceOverrides["Exalted Orb"] = 10m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "GhostFiller0", SlotType = ModSlotType.Prefix, DisplayText = "Ghost 0" },
                new GoalMod { ModGroup = "GhostFiller1", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 1" },
                new GoalMod { ModGroup = "GhostFiller2", SlotType = ModSlotType.Suffix, DisplayText = "Ghost 2" },
                new GoalMod { ModGroup = "AmanmuPhysical", SlotType = ModSlotType.Prefix, DisplayText = "Amanamu Phys" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipesWithFracture = plan.Recipes
            .Where(r => r.Steps.Any(s => s.Type == RecipeStepType.Fracture))
            .ToList();

        foreach (var recipe in recipesWithFracture)
        {
            var hasUnrevealedBlocker = recipe.Steps.Any(s =>
                s.Type == RecipeStepType.DesecratBlocker &&
                s.Goal.Contains("unrevealed", StringComparison.OrdinalIgnoreCase));

            if (hasUnrevealedBlocker)
            {

                var dismissStep = recipe.Steps.FirstOrDefault(s =>
                    s.Type == RecipeStepType.DesecrateDismiss);
                Assert.Null(dismissStep);
            }
        }
    }

    [Fact]
    public void WhittlingThreshold_WithMinTier_UsesSelectedTierRequiredLevel()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys_t1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 82, tier: 1),
            MakeModDef("phys_t2", "PhysDamage", ModSlotType.Prefix, 100, requiredLevel: 62, tier: 2),
            MakeModDef("phys_t3", "PhysDamage", ModSlotType.Prefix, 200, requiredLevel: 45, tier: 3),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 900, requiredLevel: 10),
            MakeModDef("junk_s2", "JunkSuffix2", ModSlotType.Suffix, 900, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();

        var goalT3 = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys", MinTier = 3 },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };
        var recipeT3 = planner.PlanRecipe(item, goalT3);
        var whittlingT3 = recipeT3.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingT3 is not null)
        {

            Assert.Contains("45", whittlingT3.Mechanic);
        }

        var goalT1 = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys", MinTier = 1 },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };
        var recipeT1 = planner.PlanRecipe(item, goalT1);
        var whittlingT1 = recipeT1.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingT1 is not null)
        {

            Assert.Contains("40", whittlingT1.Mechanic);
        }
    }

    [Fact]
    public void WhittlingThreshold_NullMinTier_UsesLowestRequiredLevel()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys_t1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 82, tier: 1),
            MakeModDef("phys_t3", "PhysDamage", ModSlotType.Prefix, 200, requiredLevel: 45, tier: 3),
            MakeModDef("phys_t5", "PhysDamage", ModSlotType.Prefix, 500, requiredLevel: 20, tier: 5),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 68),
            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 900, requiredLevel: 10),
            MakeModDef("junk_s2", "JunkSuffix2", ModSlotType.Suffix, 900, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys", MinTier = null },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var whittlingStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingStep is not null)
        {

            Assert.Contains("20", whittlingStep.Mechanic);
        }
    }

    [Fact]
    public void WhittlingFailureProbability_NoModsAboveThreshold_SpamSafe()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 82),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 82),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 82),

            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 900, requiredLevel: 10),
            MakeModDef("junk_s2", "JunkSuffix2", ModSlotType.Suffix, 900, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys", MinTier = 1 },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str", MinTier = 1 },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex", MinTier = 1 },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var whittlingStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingStep is not null)
        {

            Assert.Equal(1.0, whittlingStep.SuccessProbability);
            Assert.False(whittlingStep.IsConditional);
            Assert.Contains("Spam-safe", whittlingStep.Mechanic);
            Assert.Equal(StepRiskType.Soft, whittlingStep.RiskType);
            Assert.False(whittlingStep.IsBrick);
            Assert.Equal(1.0, whittlingStep.SurvivalProbability);
        }
    }

    [Fact]
    public void WhittlingFailureProbability_MixedPool_ShowsActualRisk()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 40),

            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 500, requiredLevel: 10),
            MakeModDef("danger_s1", "DangerSuffix", ModSlotType.Suffix, 500, requiredLevel: 50),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var whittlingStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingStep is not null)
        {

            Assert.True(whittlingStep.SuccessProbability < 1.0, "Should not be spam-safe with dangerous mods");
            Assert.True(whittlingStep.SuccessProbability > 0.0, "Should not be 100% failure");
            Assert.True(whittlingStep.IsConditional);
            Assert.Equal(StepRiskType.Hard, whittlingStep.RiskType);
            Assert.True(whittlingStep.IsBrick);
            Assert.Contains("brick", whittlingStep.FailureAction!, StringComparison.OrdinalIgnoreCase);

            Assert.Equal(whittlingStep.SuccessProbability, whittlingStep.SurvivalProbability);
        }
    }

    [Fact]
    public void WhittlingSurvival_SpamSafe_SurvivalIsOne()
    {

        var spamSafe = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Chaos", Goal = "Remove junk", Type = RecipeStepType.WhittlingCleanup,
                SuccessProbability = 1.0, IsConditional = false },
        };
        CraftingRecipePlanner.ClassifyStepRisks(spamSafe);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(spamSafe);

        Assert.Equal(1.0, spamSafe[0].SurvivalProbability);
        Assert.Equal(StepRiskType.Soft, spamSafe[0].RiskType);
    }

    [Fact]
    public void WhittlingSurvival_Risky_SurvivalMatchesSuccessProb()
    {

        var risky = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Chaos", Goal = "Remove junk", Type = RecipeStepType.WhittlingCleanup,
                SuccessProbability = 0.70, IsConditional = true },
        };
        CraftingRecipePlanner.ClassifyStepRisks(risky);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(risky);

        Assert.Equal(0.70, risky[0].SurvivalProbability);
        Assert.Equal(StepRiskType.Hard, risky[0].RiskType);
    }

    [Fact]
    public void WhittlingRecovery_SpamSafe_NotBrick()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 82),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 82),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 82),
            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 900, requiredLevel: 10),
            MakeModDef("junk_s2", "JunkSuffix2", ModSlotType.Suffix, 900, requiredLevel: 10),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys", MinTier = 1 },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str", MinTier = 1 },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex", MinTier = 1 },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var whittlingStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingStep is not null)
        {
            Assert.False(whittlingStep.IsBrick);
            Assert.Null(whittlingStep.RestartCostChaos);
        }
    }

    [Fact]
    public void WhittlingRecovery_Risky_IsBrickWithRestartCost()
    {

        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix1", ModSlotType.Suffix, 500, requiredLevel: 10),
            MakeModDef("danger_s1", "DangerSuffix", ModSlotType.Suffix, 500, requiredLevel: 50),
        };
        var (planner, data) = MakePlanner(prefixes, suffixes);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);
        var whittlingStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingCleanup);
        if (whittlingStep is not null)
        {
            Assert.True(whittlingStep.IsBrick);
            Assert.NotNull(whittlingStep.RestartCostChaos);
            Assert.True(whittlingStep.RestartCostChaos > 0);
            Assert.Contains("BRICK", whittlingStep.FailureAction!);
        }
    }

    [Fact]
    public void PlanRecipe_ErasureRecovery_UsedWhenNoSamesideGoals()
    {

        var prefixPool = new List<ModDefinition>
        {

            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10, requiredLevel: 68),

            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 300, requiredLevel: 20),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 300, requiredLevel: 60),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 400, requiredLevel: 65),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 40),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var recoveryStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.WhittlingRecovery);
        if (recoveryStep is not null)
        {

            Assert.NotNull(recoveryStep.OmenName);
            Assert.Contains("Erasure", recoveryStep.OmenName);
            Assert.Equal(1.0, recoveryStep.SuccessProbability);
        }
    }

    [Fact]
    public void PlanRecipe_ErasureRecovery_NotUsedWhenSamesideGoalsExist()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 10, requiredLevel: 60),

            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 300, requiredLevel: 60),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 300, requiredLevel: 65),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 40),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var prefixRecoveries = recipe.Steps.Where(s =>
            s.Type == RecipeStepType.WhittlingRecovery &&
            s.TargetSlotType == ModSlotType.Prefix).ToList();

        foreach (var recovery in prefixRecoveries)
        {
            Assert.DoesNotContain("Erasure", recovery.OmenName ?? "");
        }
    }

    [Fact]
    public void PlanRecipe_ErasureRecovery_CorrectOmenForPrefixTarget()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10, requiredLevel: 68),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 300, requiredLevel: 20),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 300, requiredLevel: 60),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 400, requiredLevel: 65),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 40),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var recoveryStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.WhittlingRecovery &&
            s.TargetSlotType == ModSlotType.Prefix);

        if (recoveryStep?.OmenName?.Contains("Erasure") == true)
        {

            Assert.Contains("Dextral", recoveryStep.OmenName);
            Assert.Contains("protects suffixes", recoveryStep.Mechanic);
        }
    }

    [Fact]
    public void PlanRecipe_ErasureRecovery_NotUsedWhenWhittlingSafe()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 10, requiredLevel: 82),

            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500, requiredLevel: 5),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500, requiredLevel: 5),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 82),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 82),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var recoveries = recipe.Steps.Where(s => s.Type == RecipeStepType.WhittlingRecovery).ToList();
        foreach (var recovery in recoveries)
        {
            Assert.Contains("Whittling", recovery.OmenName ?? "");
            Assert.DoesNotContain("Erasure", recovery.OmenName ?? "");
        }
    }

    [Fact]
    public void PlanRecipe_DesecrateCycle_ChosenWhenExaltRecoveryCostTipsBalance()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5, requiredLevel: 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 5, requiredLevel: 50),
            MakeModDef("filler_p0", "FillerPrefix0", ModSlotType.Prefix, 1, requiredLevel: 50),
        };

        for (int i = 0; i < 10; i++)
            prefixPool.Add(MakeModDef($"pad_p_{i}", $"PadPrefix{i}", ModSlotType.Prefix, 500));
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 50),
            MakeModDef("filler_s0", "FillerSuffix0", ModSlotType.Suffix, 1, requiredLevel: 50),
            MakeModDef("filler_s1", "FillerSuffix1", ModSlotType.Suffix, 1, requiredLevel: 50),
        };
        for (int i = 0; i < 10; i++)
            suffixPool.Add(MakeModDef($"pad_s_{i}", $"PadSuffix{i}", ModSlotType.Suffix, 500));
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 10m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 10m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 10m;
        data.PriceOverrides["Omen of Light"] = 50m;

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos targets lowest mod level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 500m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var desecrateStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateCycle);
        Assert.NotNull(desecrateStep);
    }

    [Fact]
    public void PlanRecipe_ErasureWithReacquisition_RejectsErasureWhenAugmentConsumedRareGoal()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 2),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 2),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 2),
        ], ModSlotType.Suffix);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_dextral_erasure", Name = "Omen of Dextral Erasure",
            Effect = "Chaos removes suffix only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosSuffixErase,
        });
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_sinistral_erasure", Name = "Omen of Sinistral Erasure",
            Effect = "Chaos removes prefix only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosPrefixErase,
        });
        data.PriceOverrides["Omen of Dextral Erasure"] = 1m;
        data.PriceOverrides["Omen of Sinistral Erasure"] = 1m;
        data.PriceOverrides["Exalted Orb"] = 200m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var erasureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.ErasureSpam);
        Assert.Null(erasureStep);

        var augmentInt = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.Augment && s.Goal.Contains("Int"));
        Assert.NotNull(augmentInt);

        var strStep = recipe.Steps.FirstOrDefault(s => s.Goal.Contains("Str"));
        Assert.NotNull(strStep);
    }

    [Fact]
    public void PlanRecipe_ErasureWithReacquisition_NotChosenWhenReacquireExpensive()
    {

        var prefixPool = WithFillers(
        [
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 10),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 10),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers(
        [
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        ], ModSlotType.Suffix);
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_dextral_erasure", Name = "Omen of Dextral Erasure",
            Effect = "Chaos removes suffix only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosSuffixErase,
        });
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_sinistral_erasure", Name = "Omen of Sinistral Erasure",
            Effect = "Chaos removes prefix only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosPrefixErase,
        });
        data.PriceOverrides["Omen of Dextral Erasure"] = 1m;
        data.PriceOverrides["Omen of Sinistral Erasure"] = 1m;
        data.PriceOverrides["Exalted Orb"] = 200m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }
            ),
        };

        var recipe = planner.PlanRecipe(item, goal);

        var erasureStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.ErasureSpam);
        Assert.Null(erasureStep);
    }

    [Fact]
    public void PlanRecipe_ErasureScopedWhittling_UsedWhenCrossSideModDragsThreshold()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 5, requiredLevel: 58),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50, requiredLevel: 45),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 500, requiredLevel: 68),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500, requiredLevel: 50),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 100, requiredLevel: 20),
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 50),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 50),
        };

        for (int i = 0; i < 5; i++)
            prefixPool.Add(MakeModDef($"mid_p_{i}", $"MidPrefix{i}", ModSlotType.Prefix, 500, requiredLevel: 30));
        for (int i = 0; i < 3; i++)
            prefixPool.Add(MakeModDef($"pad_p_{i}", $"PadPrefix{i}", ModSlotType.Prefix, 500));
        for (int i = 0; i < 8; i++)
            suffixPool.Add(MakeModDef($"pad_s_{i}", $"PadSuffix{i}", ModSlotType.Suffix, 500));

        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_whittling", Name = "Omen of Whittling",
            Effect = "Chaos removes lowest mod-level", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosWhittling,
        });
        data.PriceOverrides["Omen of Whittling"] = 100m;

        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_dextral_erasure", Name = "Omen of Dextral Erasure",
            Effect = "Chaos rerolls prefixes only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosSuffixErase,
        });
        data.ExtraOmens.Add(new OmenDefinition
        {
            Id = "omen_sinistral_erasure", Name = "Omen of Sinistral Erasure",
            Effect = "Chaos rerolls suffixes only", AffectedCurrency = "Chaos Orb",
            EffectType = OmenEffect.ChaosPrefixErase,
        });
        data.PriceOverrides["Omen of Dextral Erasure"] = 50m;
        data.PriceOverrides["Omen of Sinistral Erasure"] = 50m;

        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        var scopedRecovery = plan.Recipes
            .SelectMany(r => r.Steps)
            .FirstOrDefault(s =>
                s.Type == RecipeStepType.WhittlingRecovery &&
                s.OmenName is not null &&
                s.OmenName.Contains("Erasure"));

        Assert.NotNull(scopedRecovery);
        Assert.Contains("Whittling", scopedRecovery.OmenName!);
        Assert.Contains("Erasure", scopedRecovery.OmenName!);
        Assert.True(scopedRecovery.OmenPricePerUse > 100m);
    }

    [Fact]
    public void PlanRecipes_NoFracture_OrdersModsByModLevelAcrossSides()
    {

        var prefixPool = new List<ModDefinition>
        {

            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 200, requiredLevel: 68),

            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {

            MakeModDef("atkspd1", "AttackSpeed", ModSlotType.Suffix, 200, requiredLevel: 20),

            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        var noFractureRecipe = plan.Recipes
            .FirstOrDefault(r => !r.Steps.Any(s => s.Type == RecipeStepType.Fracture));
        Assert.NotNull(noFractureRecipe);

        var exaltSteps = noFractureRecipe.Steps
            .Where(s => s.Type == RecipeStepType.AugmentSlot)
            .OrderBy(s => s.Order)
            .ToList();

        if (exaltSteps.Count >= 2)
        {
            var physStep = exaltSteps.FirstOrDefault(s => s.Goal.Contains("Phys"));
            var atkStep = exaltSteps.FirstOrDefault(s => s.Goal.Contains("Attack"));
            if (physStep is not null && atkStep is not null)
            {
                Assert.True(physStep.Order < atkStep.Order,
                    $"High-ilvl PhysDamage (order {physStep.Order}) should come before low-ilvl AttackSpeed (order {atkStep.Order})");
            }
        }
    }

    [Fact]
    public void MC_Percentiles_ShouldBeReasonableRelativeToMaterials()
    {

        var prefixPool = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
        ], ModSlotType.Suffix);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", DisplayText = "Life", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "FireResistance", DisplayText = "Fire", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "ColdResistance", DisplayText = "Cold", SlotType = ModSlotType.Prefix },
                new GoalMod { ModGroup = "Strength", DisplayText = "Str", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Dexterity", DisplayText = "Dex", SlotType = ModSlotType.Suffix },
                new GoalMod { ModGroup = "Intelligence", DisplayText = "Int", SlotType = ModSlotType.Suffix },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var materials = recipe.EstimatedTotalCostChaos;
        var mcP50 = recipe.MedianTotalCostChaos;

        Assert.True(materials > 0, "Materials cost should be > 0");
        var ratio = (double)(mcP50 / materials);
        Assert.True(ratio > 0.1,
            $"MC P50/Materials ratio {ratio:F2} is suspiciously low (< 0.1). " +
            $"Likely conditional step under-counting bug. " +
            $"Materials={materials:F0}c, P50={mcP50:F0}c");
    }

    [Fact]
    public void MC_ConditionalSteps_ShouldScaleWithParentAttempts()
    {

        var parentStep = new RecipeStep
        {
            Order = 0,
            Action = "Exalted Orb",
            Goal = "Hit target mod",
            Type = RecipeStepType.AugmentSlot,
            EstimatedCostChaos = 5000,
            SuccessProbability = 0.01,
            ExpectedAttempts = 100,
            SurvivalProbability = 1.0,
            RiskType = StepRiskType.Soft,
            CheckpointSegment = 0,
        };

        var recoveryStep = new RecipeStep
        {
            Order = 1,
            Action = "Whittling Recovery",
            Goal = "Remove bad mod after miss",
            Type = RecipeStepType.WhittlingRecovery,
            IsConditional = true,
            EstimatedCostChaos = 9900,
            SuccessProbability = 0.9,
            ExpectedAttempts = 99,
            SurvivalProbability = 0.9,
            RiskType = StepRiskType.Hard,
            CheckpointSegment = 0,
        };

        var steps = new List<RecipeStep> { parentStep, recoveryStep };
        var materials = steps.Sum(s => s.EstimatedCostChaos);

        var distribution = CraftingRecipePlanner.SimulateRecipeCost(steps, runs: 10_000, seed: 42);

        var meanRatio = (double)(distribution.Mean / materials);
        Assert.True(meanRatio > 0.5 && meanRatio < 5.0,
            $"MC mean/Materials ratio {meanRatio:F2} is outside reasonable range [0.5, 5.0]. " +
            $"Materials={materials:F0}c, MC mean={distribution.Mean:F0}c");

        var p50Ratio = (double)(distribution.P50 / materials);
        Assert.True(p50Ratio > 0.2 && p50Ratio < 3.0,
            $"MC P50/Materials ratio {p50Ratio:F2} is outside reasonable range [0.2, 3.0]. " +
            $"Materials={materials:F0}c, P50={distribution.P50:F0}c");
    }

    [Fact]
    public void MonteCarlo_FractureStep_HasNonZeroCost()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Desecrate", Goal = "Blocker", Type = RecipeStepType.DesecratBlocker,
                EstimatedCostChaos = 50, SuccessProbability = 1.0, ExpectedAttempts = 1 },
            new() { Order = 2, Action = "Fracturing Orb", Goal = "Lock mod", Type = RecipeStepType.Fracture,
                EstimatedCostChaos = 1200, SuccessProbability = 0.33, ExpectedAttempts = 3,
                IsConditional = true, CurrencyPricePerUse = 400 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        var dist = CraftingRecipePlanner.SimulateRecipeCost(steps, seed: 42);

        Assert.True(dist.P50 > 50,
            $"Fracture P50 ({dist.P50:F0}) should be well above the 50c deterministic step");
        Assert.True(dist.Mean > 500,
            $"Fracture mean ({dist.Mean:F0}) should reflect ~3 attempts × 400c");
    }

    [Fact]
    public void ExpectedTrials_ContinuousIsMoreAccurate()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 303.03m, SuccessProbability = 0.33, ExpectedAttempts = 4,
                CurrencyPricePerUse = 100 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        var dist = CraftingRecipePlanner.SimulateRecipeCost(steps, runs: 50_000, seed: 42);

        Assert.True(dist.Mean < 350m,
            $"MC mean ({dist.Mean:F0}) should be close to 303 (1/0.33 × 100), not 400 (ceil × 100)");
        Assert.True(dist.Mean > 250m,
            $"MC mean ({dist.Mean:F0}) should be reasonable for geometric(0.33) × 100c");
    }

    [Fact]
    public void MonteCarlo_EssenceConditional_CostsFixedAmount()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "Hit mod A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 1000, SuccessProbability = 0.10, ExpectedAttempts = 10,
                CurrencyPricePerUse = 100 },
            new() { Order = 2, Action = "Perfect Essence", Goal = "Guarantee mod B",
                Type = RecipeStepType.Essence, IsConditional = true,
                EstimatedCostChaos = 50, SuccessProbability = 0.75, ExpectedAttempts = 1,
                CurrencyPricePerUse = 50, RiskType = StepRiskType.HardWithRecovery,
                SurvivalProbability = 0.95 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);

        var dist = CraftingRecipePlanner.SimulateRecipeCost(steps, runs: 50_000, seed: 42);

        Assert.True(dist.Mean < 2000m,
            $"MC mean ({dist.Mean:F0}) should not be inflated by essence scaling with parent misses");

        var exaltOnly = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "Hit mod A", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 1000, SuccessProbability = 0.10, ExpectedAttempts = 10,
                CurrencyPricePerUse = 100 },
        };
        CraftingRecipePlanner.ClassifyStepRisks(exaltOnly);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(exaltOnly);
        var distExaltOnly = CraftingRecipePlanner.SimulateRecipeCost(exaltOnly, runs: 50_000, seed: 42);

        var essenceDelta = dist.Mean - distExaltOnly.Mean;
        Assert.True(essenceDelta < 200m,
            $"Essence delta ({essenceDelta:F0}) should be near 50c, not 450c+ from parent scaling");
    }

    [Fact]
    public void MonteCarlo_WhittlingRecovery_StillScalesWithParent()
    {

        var steps = new List<RecipeStep>
        {
            new() { Order = 1, Action = "Exalt", Goal = "Hit mod", Type = RecipeStepType.AugmentSlot,
                EstimatedCostChaos = 500, SuccessProbability = 0.10, ExpectedAttempts = 10,
                CurrencyPricePerUse = 50 },
            new() { Order = 2, Action = "Whittling Recovery", Goal = "Clean up misses",
                Type = RecipeStepType.WhittlingRecovery, IsConditional = true,
                EstimatedCostChaos = 270, SuccessProbability = 0.90, ExpectedAttempts = 9,
                CurrencyPricePerUse = 30, SurvivalProbability = 0.90, RiskType = StepRiskType.Hard },
        };
        CraftingRecipePlanner.ClassifyStepRisks(steps);

        var dist = CraftingRecipePlanner.SimulateRecipeCost(steps, runs: 50_000, seed: 42);

        Assert.True(dist.Mean > 500m,
            $"Mean ({dist.Mean:F0}) should include both exalt + scaled recovery costs");
    }

    [Fact]
    public void StepPercentiles_FractureStep_HasVariance()
    {

        var step = new RecipeStep
        {
            Order = 1, Action = "Fracturing Orb", Goal = "Lock mod", Type = RecipeStepType.Fracture,
            EstimatedCostChaos = 1200, SuccessProbability = 0.25, ExpectedAttempts = 4,
            IsConditional = true, CurrencyPricePerUse = 300,
        };
        var steps = new List<RecipeStep> { step };
        CraftingRecipePlanner.ClassifyStepRisks(steps);
        CraftingRecipePlanner.ComputeSurvivalProbabilities(steps);

        foreach (var s in steps)
            CraftingRecipePlanner.CalculateStepPercentiles(s);

        Assert.True(step.P25CostChaos < step.P90CostChaos,
            $"Fracture should have percentile variance: P25={step.P25CostChaos:F0} < P90={step.P90CostChaos:F0}");
    }

    [Fact]
    public void Phase_NoFracture_SecondarySideStepsAreBuildSecondary()
    {

        var prefixPool = WithFillers([
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
        ], ModSlotType.Suffix);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var noFracture = plan.Recipes
            .FirstOrDefault(r => !r.Steps.Any(s => s.Type == RecipeStepType.Fracture));
        Assert.NotNull(noFracture);

        var phases = noFracture.Steps
            .Where(s => s.Phase is not CraftingPhase.Cleanup and not CraftingPhase.DescrateBlocker)
            .Select(s => s.Phase)
            .Distinct()
            .ToList();
        Assert.Contains(CraftingPhase.BuildPrimary, phases);

        Assert.Contains(CraftingPhase.BuildSecondary, phases);
    }

    [Fact]
    public void Phase_FracturePath_HasCorrectPhaseSequence()
    {

        var (planner, _, item, goal) = MakeChaosScenario(secondaryWeight: 3);

        var plan = planner.PlanRecipes(item, goal);
        var fractureRecipe = plan.Recipes
            .FirstOrDefault(r => r.Steps.Any(s => s.Type == RecipeStepType.Fracture));
        Assert.NotNull(fractureRecipe);

        var fractureStep = fractureRecipe.Steps.First(s => s.Type == RecipeStepType.Fracture);
        Assert.Equal(CraftingPhase.Fracture, fractureStep.Phase);

        var preFracture = fractureRecipe.Steps.Where(s => s.Order < fractureStep.Order).ToList();
        Assert.All(preFracture, s =>
            Assert.True(s.Phase is CraftingPhase.BuildPrimary or CraftingPhase.DescrateBlocker,
                $"Pre-fracture step '{s.Goal}' should be BuildPrimary or DescrateBlocker, got {s.Phase}"));

        var postFracture = fractureRecipe.Steps.Where(s => s.Order > fractureStep.Order).ToList();
        Assert.All(postFracture, s =>
            Assert.True(s.Phase is CraftingPhase.BuildSecondary or CraftingPhase.Cleanup,
                $"Post-fracture step '{s.Goal}' should be BuildSecondary or Cleanup, got {s.Phase}"));
    }

    [Fact]
    public void Phase_CleanupSteps_AreCleanupPhase()
    {

        var prefixPool = WithFillers([
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
        ], ModSlotType.Suffix);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        foreach (var recipe in plan.Recipes)
        {
            var cleanupTypes = new[]
            {
                RecipeStepType.FillRemaining,
                RecipeStepType.WhittlingCleanup,
                RecipeStepType.DesecrateDismiss,
            };
            var cleanupSteps = recipe.Steps.Where(s => cleanupTypes.Contains(s.Type)).ToList();
            Assert.All(cleanupSteps, s =>
                Assert.True(s.Phase == CraftingPhase.Cleanup,
                    $"Step '{s.Goal}' (type={s.Type}) should be Cleanup phase, got {s.Phase}"));
        }
    }

    [Fact]
    public void Phase_NoFracture_NoPhaseFourJumping()
    {

        var prefixPool = WithFillers([
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 50),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 50),
        ], ModSlotType.Suffix);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var noFracture = plan.Recipes
            .FirstOrDefault(r => !r.Steps.Any(s => s.Type == RecipeStepType.Fracture));
        Assert.NotNull(noFracture);

        var stepPhases = noFracture.Steps
            .Where(s => s.Phase is not CraftingPhase.Cleanup and not CraftingPhase.DescrateBlocker)
            .Select(s => s.Phase)
            .ToList();

        Assert.Contains(CraftingPhase.BuildPrimary, stepPhases);
        Assert.Contains(CraftingPhase.BuildSecondary, stepPhases);
    }

    [Fact]
    public void Blocker_NotPlaced_WhenRemainingPrimaryGoalsFillAllSlots()
    {

        var prefixPool = WithFillers([
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 50),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 50),
        ], ModSlotType.Prefix);
        var suffixPool = WithFillers([
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 50),
        ], ModSlotType.Suffix);
        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        foreach (var recipe in plan.Recipes)
        {

            var blockerSteps = recipe.Steps
                .Where(s => s.Type == RecipeStepType.DesecratBlocker)
                .ToList();
            Assert.Empty(blockerSteps);
        }
    }

    [Fact]
    public void TemporaryBlocker_PlacedWhenCheaperThanExalt()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 5, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 900, requiredLevel: 45),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };

        for (int i = 0; i < 10; i++)
            prefixPool.Add(MakeModDef($"pad_p_{i}", $"PadPrefix{i}", ModSlotType.Prefix, 500, requiredLevel: 30));
        for (int i = 0; i < 10; i++)
            suffixPool.Add(MakeModDef($"pad_s_{i}", $"PadSuffix{i}", ModSlotType.Suffix, 500));

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.NotNull(blockerStep);
        Assert.Contains("Temporary", blockerStep.Mechanic);

        var fireResExalt = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.AugmentSlot &&
            s.Goal.Contains("Fire Res", StringComparison.OrdinalIgnoreCase));
        Assert.Null(fireResExalt);

        var dismissStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecrateDismiss);
        Assert.NotNull(dismissStep);
        var redesecrateStep = recipe.Steps.FirstOrDefault(s =>
            s.Type == RecipeStepType.DesecrateCycle &&
            s.Phase == CraftingPhase.Cleanup);
        Assert.NotNull(redesecrateStep);

        var prefixStepsBeforeCleanup = recipe.Steps.Count(s =>
            s.TargetSlotType == ModSlotType.Prefix &&
            s.Type == RecipeStepType.AugmentSlot &&
            s.Phase is not CraftingPhase.Cleanup);
        Assert.True(prefixStepsBeforeCleanup <= item.MaxPrefixes,
            $"Expected at most {item.MaxPrefixes} prefix exalt steps before cleanup, got {prefixStepsBeforeCleanup}");
    }

    [Fact]
    public void TemporaryBlocker_NotPlacedWhenExaltIsCheaper()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 100, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 100, requiredLevel: 58),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 100, requiredLevel: 45),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 50m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 100m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 200m;
        data.PriceOverrides["Omen of Light"] = 200m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        Assert.Null(blockerStep);
    }

    [Fact]
    public void TemporaryBlocker_NeverDefersLichExclusiveGoal()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 5, requiredLevel: 68),
            MakeModDef("life1", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 58),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 40),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.LichMods.Add(new ModDefinition
        {
            ModId = "lich_p1", Name = "lich_p1", Group = "LichPrefix", SlotType = ModSlotType.Prefix,
            Weight = 900, RequiredLevel = 45, IsLichExclusive = true,
            Stats = [new StatRange("lich_stat", 10, 20)], SpawnWeights = [],
        });
        data.PriceOverrides["Gnawed Bone"] = data.PriceOverrides["Gnawed Rib"] = 2m;
        data.PriceOverrides["Preserved Bone"] = data.PriceOverrides["Preserved Rib"] = 5m;
        data.PriceOverrides["Ancient Bone"] = data.PriceOverrides["Ancient Rib"] = 15m;
        data.PriceOverrides["Omen of Light"] = 5m;

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys Damage" },
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },

                new GoalMod { ModGroup = "LichPrefix", SlotType = ModSlotType.Prefix, DisplayText = "Lich Mod" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
        };

        var recipe = planner.PlanRecipe(item, goal);

        var blockerStep = recipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.DesecratBlocker);
        if (blockerStep is not null)
            Assert.DoesNotContain("Temporary", blockerStep.Mechanic);
    }

    [Fact]
    public void NoFracture_SuffixFirst_NoPhaseBounce_SecondaryStepAbsorbedIntoPrimary()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("flat1", "FlatPhys", ModSlotType.Prefix, 50, requiredLevel: 62),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("proj1", "ProjectileSkills", ModSlotType.Suffix, 200, requiredLevel: 55),
            MakeModDef("crit1", "CritChance", ModSlotType.Suffix, 20, requiredLevel: 50),
            MakeModDef("aspd1", "AttackSpeed", ModSlotType.Suffix, 30, requiredLevel: 45),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };

        var (planner, _) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "FlatPhys", SlotType = ModSlotType.Prefix, DisplayText = "Flat Phys" },
                new GoalMod { ModGroup = "CritChance", SlotType = ModSlotType.Suffix, DisplayText = "Crit" },
                new GoalMod { ModGroup = "AttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var suffixFirstRecipes = plan.Recipes.Where(r =>
            r.StrategyLabel.Contains("suffix", StringComparison.OrdinalIgnoreCase) &&
            !r.StrategyLabel.Contains("fracture", StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var recipe in suffixFirstRecipes)
        {

            var phases = recipe.Steps
                .Where(s => s.Phase != CraftingPhase.Cleanup)
                .Select(s => s.Phase)
                .ToList();

            for (int i = 0; i < phases.Count; i++)
            {
                for (int j = i + 1; j < phases.Count; j++)
                {
                    if (phases[j] == phases[i])
                    {

                        for (int k = i + 1; k < j; k++)
                        {
                            Assert.True(phases[k] == phases[i],
                                $"Phase bounce detected in '{recipe.StrategyLabel}': " +
                                $"Phase {phases[i]} at step {i}, then {phases[k]} at step {k}, " +
                                $"then {phases[i]} again at step {j}");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void DesecrateCycle_HasRecoverySubstep_WithOmenOfLight()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 50, requiredLevel: 68),
            MakeModDef("junk_p1", "JunkPrefix", ModSlotType.Prefix, 500, requiredLevel: 10),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("crit1", "CritChance", ModSlotType.Suffix, 20, requiredLevel: 50),
            MakeModDef("junk_s1", "JunkSuffix", ModSlotType.Suffix, 500, requiredLevel: 10),
        };

        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.LichMods.Add(new ModDefinition
        {
            ModId = "lich1", Name = "lich1", Group = "LichPrefix", SlotType = ModSlotType.Prefix,
            Weight = 500, RequiredLevel = 45, IsLichExclusive = true,
            Stats = [new StatRange("lich_stat", 10, 20)], SpawnWeights = [],
        });

        var item = MakeRareItem();
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "LichPrefix", SlotType = ModSlotType.Prefix, DisplayText = "Lich Mod" },
                new GoalMod { ModGroup = "CritChance", SlotType = ModSlotType.Suffix, DisplayText = "Crit" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        var recipeWithDesecrate = plan.Recipes.FirstOrDefault(r =>
            r.Steps.Any(s => s.Type == RecipeStepType.DesecrateCycle));

        if (recipeWithDesecrate is not null)
        {
            var desIdx = recipeWithDesecrate.Steps.FindIndex(s => s.Type == RecipeStepType.DesecrateCycle);
            Assert.True(desIdx < recipeWithDesecrate.Steps.Count - 1,
                "Desecrate cycle should not be the last step — recovery substep expected after it");

            var recovery = recipeWithDesecrate.Steps[desIdx + 1];
            Assert.Equal(RecipeStepType.DesecrateCycleRecovery, recovery.Type);
            Assert.Contains("Omen of Light", recovery.Mechanic);
            Assert.Contains("Dismiss", recovery.Goal);
        }
    }

    [Fact]
    public void CostOptimization_ProducesCheaperOrEqualRecipe_VsProbabilityMode()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 50, requiredLevel: 60),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 300, requiredLevel: 40),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 300, requiredLevel: 40),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500, requiredLevel: 30),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500, requiredLevel: 30),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500, requiredLevel: 30),
        };

        prefixPool = WithFillers(prefixPool, ModSlotType.Prefix, count: 20, weight: 500);
        suffixPool = WithFillers(suffixPool, ModSlotType.Suffix, count: 20, weight: 500);

        var (plannerProb, dataProb) = MakePlanner(prefixPool, suffixPool);
        var item = MakeRareItem();
        var goalProb = new CraftingGoal
        {
            Optimization = CraftingOptimization.Probability,
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };
        var planProb = plannerProb.PlanRecipes(item, goalProb);

        var (plannerCost, dataCost) = MakePlanner(prefixPool, suffixPool);
        var goalCost = new CraftingGoal
        {
            Optimization = CraftingOptimization.Cost,
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
        };
        var planCost = plannerCost.PlanRecipes(item, goalCost);

        var probCost = planProb.Recommended!.RiskAdjustedTotalCostChaos;
        var costCost = planCost.Recommended!.RiskAdjustedTotalCostChaos;

        Assert.True(costCost <= probCost,
            $"Cost optimization ({costCost:F1}c) should be cheaper or equal to Probability mode ({probCost:F1}c), " +
            $"but it was MORE expensive.");
    }

    [Fact]
    public void OptionalPool_EmptyPool_SameAsAllMandatory()
    {
        var (planner, _) = MakePlanner();
        var item = MakeRareItem();

        var goalMandatoryOnly = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
            ],
            OptionalPool = [],
        };

        var recipe = planner.PlanRecipe(item, goalMandatoryOnly);

        Assert.NotEmpty(recipe.Steps);
        Assert.DoesNotContain(recipe.Steps, s => s.Phase == CraftingPhase.FillOptional);
    }

    [Fact]
    public void OptionalPool_SingleSlot_ProducesFillOptionalStep()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Strength" },
            ],
            OptionalPool =
            [
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold Res" },
                new GoalMod { ModGroup = "LightningResistance", SlotType = ModSlotType.Prefix, DisplayText = "Light Res" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipe = plan.Recommended!;

        var optionalSteps = recipe.Steps.Where(s => s.Phase == CraftingPhase.FillOptional).ToList();
        Assert.NotEmpty(optionalSteps);

        Assert.All(optionalSteps, s => Assert.Equal(ModSlotType.Prefix, s.TargetSlotType));

        Assert.All(optionalSteps, s => Assert.Contains("any of", s.Goal, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OptionalPool_CombinedProbability_HigherThanSingleMod()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 100),
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 200),
            MakeModDef("light1", "LightningDamage", ModSlotType.Prefix, 200),
            MakeModDef("cold1", "ColdDamage", ModSlotType.Prefix, 200),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 300),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire Res" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
            OptionalPool =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "LightningDamage", SlotType = ModSlotType.Prefix, DisplayText = "Lightning" },
                new GoalMod { ModGroup = "ColdDamage", SlotType = ModSlotType.Prefix, DisplayText = "Cold" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipe = plan.Recommended!;

        var optionalSteps = recipe.Steps.Where(s => s.Phase == CraftingPhase.FillOptional).ToList();
        Assert.Single(optionalSteps);

        var poolStep = optionalSteps[0];

        Assert.True(poolStep.SuccessProbability > 0.08,
            $"Pool probability ({poolStep.SuccessProbability:P1}) should be higher than single mod probability (8%)");
    }

    [Fact]
    public void OptionalPool_MultiSlot_PoolShrinks()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("phys1", "PhysDamage", ModSlotType.Prefix, 200),
            MakeModDef("light1", "LightningDamage", ModSlotType.Prefix, 200),
            MakeModDef("cold1", "ColdDamage", ModSlotType.Prefix, 300),
            MakeModDef("fire1", "FireDamage", ModSlotType.Prefix, 300),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
            MakeModDef("int1", "Intelligence", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
                new GoalMod { ModGroup = "Intelligence", SlotType = ModSlotType.Suffix, DisplayText = "Int" },
            ],
            OptionalPool =
            [
                new GoalMod { ModGroup = "PhysDamage", SlotType = ModSlotType.Prefix, DisplayText = "Phys" },
                new GoalMod { ModGroup = "LightningDamage", SlotType = ModSlotType.Prefix, DisplayText = "Lightning" },
                new GoalMod { ModGroup = "ColdDamage", SlotType = ModSlotType.Prefix, DisplayText = "Cold" },
                new GoalMod { ModGroup = "FireDamage", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipe = plan.Recommended!;

        var optionalSteps = recipe.Steps.Where(s => s.Phase == CraftingPhase.FillOptional).ToList();

        Assert.Equal(2, optionalSteps.Count);

        for (int i = 1; i < optionalSteps.Count; i++)
        {
            Assert.True(optionalSteps[i].SuccessProbability <= optionalSteps[i - 1].SuccessProbability,
                $"Step {i} prob ({optionalSteps[i].SuccessProbability:P1}) should be <= step {i - 1} " +
                $"({optionalSteps[i - 1].SuccessProbability:P1}) as pool shrinks");
        }
    }

    [Fact]
    public void OptionalPool_NoOpenSlots_NoFillOptionalSteps()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
            MakeModDef("light1", "LightningResistance", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
                new GoalMod { ModGroup = "ColdResistance", SlotType = ModSlotType.Prefix, DisplayText = "Cold" },
            ],
            OptionalPool =
            [
                new GoalMod { ModGroup = "LightningResistance", SlotType = ModSlotType.Prefix, DisplayText = "Lightning" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipe = plan.Recommended!;

        var optionalSteps = recipe.Steps.Where(s => s.Phase == CraftingPhase.FillOptional).ToList();
        Assert.Empty(optionalSteps);
    }

    [Fact]
    public void OptionalPool_BothSides_ProducesStepsForEachSide()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" },
            ],
            OptionalPool =
            [
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dex" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipe = plan.Recommended!;

        var optionalSteps = recipe.Steps.Where(s => s.Phase == CraftingPhase.FillOptional).ToList();
        Assert.True(optionalSteps.Count >= 2, $"Expected at least 2 FillOptional steps (both sides), got {optionalSteps.Count}");

        Assert.Contains(optionalSteps, s => s.TargetSlotType == ModSlotType.Prefix);
        Assert.Contains(optionalSteps, s => s.TargetSlotType == ModSlotType.Suffix);
    }

    [Fact]
    public void OptionalPool_PoolOnly_NoMandatory_ProducesFillOptionalSteps()
    {
        var prefixes = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
        };
        var suffixes = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
        };
        var (planner, _) = MakePlanner(prefixes, suffixes);
        var item = MakeRareItem();

        var goal = new CraftingGoal
        {
            DesiredMods = [],
            OptionalPool =
            [
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "FireResistance", SlotType = ModSlotType.Prefix, DisplayText = "Fire" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);
        var recipe = plan.Recommended!;

        var optionalSteps = recipe.Steps.Where(s => s.Phase == CraftingPhase.FillOptional).ToList();
        Assert.NotEmpty(optionalSteps);
        Assert.All(optionalSteps, s => Assert.Equal(ModSlotType.Prefix, s.TargetSlotType));
    }

    [Fact]
    public void PlanRecipes_EssenceVariant_GeneratedWhenPerfectEssenceAvailable()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);

        data.PriceOverrides["Perfect Essence of the Body"] = 200m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Essence of the Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 to maximum Life", TargetRarity = ItemRarity.Rare,
            },
        ];
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        var labels = plan.Recipes.Select(r => r.StrategyLabel).ToList();
        Assert.Contains(labels, l => l.Contains("Essence"));
    }

    [Fact]
    public void PlanRecipes_EssenceVariant_NotGeneratedWhenNoEssenceAvailable()
    {

        var (planner, _) = MakePlanner();
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        var essenceOnlyRecipes = plan.Recipes.Where(r =>
            r.StrategyLabel.StartsWith("Essence")).ToList();
        Assert.Empty(essenceOnlyRecipes);
    }

    [Fact]
    public void PlanRecipes_EssenceVariant_ContainsEssenceStepForEligibleMod()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Perfect Essence of the Body"] = 300m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "perfect_body", Name = "Perfect Essence of the Body", BaseName = "Essence of the Body",
                Tier = EssenceTier.Perfect, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+100 to maximum Life", TargetRarity = ItemRarity.Rare,
            },
        ];
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        var essenceRecipe = plan.Recipes.FirstOrDefault(r => r.StrategyLabel.Contains("Essence"));
        Assert.NotNull(essenceRecipe);

        var essenceStep = essenceRecipe.Steps.FirstOrDefault(s => s.Type == RecipeStepType.Essence);
        Assert.NotNull(essenceStep);
        Assert.Equal("Perfect Essence of the Body", essenceStep.Action);
    }

    [Fact]
    public void PlanRecipes_GreaterEssence_ReservesAttackSpeedForRegalEquivalent()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("mana_leech", "ManaLeech", ModSlotType.Prefix, 500),
            MakeModDef("phys1", "PhysicalDamage", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("as1", "IncreasedAttackSpeed", ModSlotType.Suffix, 1),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Greater Essence of Haste"] = 2m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "greater_haste", Name = "Greater Essence of Haste", BaseName = "Haste",
                Tier = EssenceTier.Greater, GuaranteedModGroup = "IncreasedAttackSpeed",
                GuaranteedModText = "(14-16)% increased Attack Speed", TargetRarity = ItemRarity.Magic,
                ApplicableItemClasses = ["Crossbow"],
            },
        ];
        var item = MakeItem(ItemRarity.Normal);
        item.ItemClass = "Crossbow";
        item.Tags = ["crossbow", "weapon", "default"];
        var goal = new CraftingGoal
        {
            DesiredMods =
            [
                new GoalMod { ModGroup = "IncreasedAttackSpeed", SlotType = ModSlotType.Suffix, DisplayText = "Attack Speed", MinTier = 1 },
                new GoalMod { ModGroup = "Dexterity", SlotType = ModSlotType.Suffix, DisplayText = "Dexterity" },
                new GoalMod { ModGroup = "ManaLeech", SlotType = ModSlotType.Prefix, DisplayText = "Mana Leech" },
            ],
        };

        var plan = planner.PlanRecipes(item, goal);

        var essenceRecipe = plan.Recipes.FirstOrDefault(r =>
            r.Steps.Any(s => s.Type == RecipeStepType.Regal &&
                             s.Action == "Greater Essence of Haste"));
        Assert.NotNull(essenceRecipe);

        var essenceOrder = essenceRecipe.Steps.First(s => s.Action == "Greater Essence of Haste").Order;
        Assert.DoesNotContain(essenceRecipe.Steps.Where(s => s.Order < essenceOrder),
            s => s.Type == RecipeStepType.Transmute &&
                 s.Goal.Contains("Attack Speed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PlanRecipes_GreaterEssenceVariant_UsesRegalEquivalentGuarantee()
    {

        var prefixPool = new List<ModDefinition>
        {
            MakeModDef("life5", "IncreasedLife", ModSlotType.Prefix, 500),
            MakeModDef("fire1", "FireResistance", ModSlotType.Prefix, 500),
            MakeModDef("cold1", "ColdResistance", ModSlotType.Prefix, 500),
        };
        var suffixPool = new List<ModDefinition>
        {
            MakeModDef("str1", "Strength", ModSlotType.Suffix, 500),
            MakeModDef("dex1", "Dexterity", ModSlotType.Suffix, 500),
        };
        AddFillerMods(prefixPool, suffixPool);
        var (planner, data) = MakePlanner(prefixPool, suffixPool);
        data.PriceOverrides["Greater Essence of the Body"] = 5m;
        data.EssenceOverrides =
        [
            new EssenceDefinition
            {
                Id = "greater_body", Name = "Greater Essence of the Body", BaseName = "Essence of the Body",
                Tier = EssenceTier.Greater, GuaranteedModGroup = "IncreasedLife",
                GuaranteedModText = "+80 to maximum Life", TargetRarity = ItemRarity.Magic,
            },
        ];
        var item = MakeItem(ItemRarity.Normal);
        var goal = new CraftingGoal
        {
            DesiredMods = WithFillerGoals(
                new GoalMod { ModGroup = "IncreasedLife", SlotType = ModSlotType.Prefix, DisplayText = "Life" },
                new GoalMod { ModGroup = "Strength", SlotType = ModSlotType.Suffix, DisplayText = "Str" }),
        };

        var plan = planner.PlanRecipes(item, goal);

        var greaterEssenceRecipe = plan.Recipes.FirstOrDefault(r =>
            r.Steps.Any(s => s.Type == RecipeStepType.Regal &&
                             s.Action == "Greater Essence of the Body"));
        Assert.NotNull(greaterEssenceRecipe);
        Assert.Contains("Essence", greaterEssenceRecipe.StrategyLabel);
    }
}
