using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class CraftingEngine : ICraftingEngine
{
    private readonly ICraftingDataService _data;

    public CraftingEngine(ICraftingDataService data)
    {
        _data = data;
    }

    public bool CanApply(CurrencyDefinition currency, CraftableItem item)
    {
        return currency.Mechanic switch
        {
            CurrencyMechanic.Transmutation => item.Rarity == ItemRarity.Normal,
            CurrencyMechanic.Augmentation => item.Rarity == ItemRarity.Magic && (item.HasOpenPrefix || item.HasOpenSuffix),
            CurrencyMechanic.Alchemy => item.Rarity == ItemRarity.Normal,
            CurrencyMechanic.Chaos => item.Rarity == ItemRarity.Rare,
            CurrencyMechanic.Regal => item.Rarity == ItemRarity.Magic,
            CurrencyMechanic.Exalted => item.Rarity == ItemRarity.Rare && (item.HasOpenPrefix || item.HasOpenSuffix),
            CurrencyMechanic.Annulment => item.TotalMods > 0,
            CurrencyMechanic.Divine => item.TotalMods > 0,
            CurrencyMechanic.Vaal => true,
            CurrencyMechanic.Chance => item.Rarity == ItemRarity.Normal,
            CurrencyMechanic.Fracture => item.Rarity == ItemRarity.Rare && item.TotalMods >= 4,
            _ => false,
        };
    }

    public double ProbabilityOfHitting(CraftableItem item, GoalMod goal, ModSlotType slotType, int? minModLevel = null)
    {
        var pool = _data.GetEligibleMods(item, slotType, minModLevel);
        if (pool.Count == 0) return 0;

        var totalWeight = pool.Sum(m => m.Weight);
        if (totalWeight == 0) return 0;

        var matchingWeight = pool
            .Sum(m => m.Weight * GoalMatchProbability(m, goal));

        return (double)matchingWeight / totalWeight;
    }

    public double ProbabilityOfExalt(CraftableItem item, GoalMod goal, int? minModLevel = null)
    {
        var prefixPool = _data.GetEligibleMods(item, ModSlotType.Prefix, minModLevel);
        var suffixPool = _data.GetEligibleMods(item, ModSlotType.Suffix, minModLevel);

        var totalWeight = prefixPool.Sum(m => m.Weight) + suffixPool.Sum(m => m.Weight);
        if (totalWeight == 0) return 0;

        var matchingWeight = prefixPool.Concat(suffixPool)
            .Sum(m => m.Weight * GoalMatchProbability(m, goal));

        return (double)matchingWeight / totalWeight;
    }

    public double ProbabilityOfChaosHit(CraftableItem item, GoalMod goal, int? minModLevel = null)
    {
        var simItem = item.DeepCopy();
        simItem.Prefixes.Clear();
        simItem.Suffixes.Clear();
        return ProbabilityOfExalt(simItem, goal, minModLevel);
    }

    public double ProbabilityOfAnnulling(CraftableItem item, CraftedMod targetMod)
    {
        if (item.TotalMods == 0) return 0;
        return 1.0 / item.TotalMods;
    }

    public double ProbabilityWithOmen(CraftableItem item, GoalMod goal,
        CurrencyDefinition currency, OmenDefinition omen)
    {
        var slotType = omen.EffectType switch
        {
            OmenEffect.ForcePrefix or OmenEffect.ForceAnnulPrefix => ModSlotType.Prefix,
            OmenEffect.ForceSuffix or OmenEffect.ForceAnnulSuffix => ModSlotType.Suffix,
            _ => ModSlotType.Prefix,
        };

        if (omen.EffectType is OmenEffect.ForceAnnulPrefix)
            return item.Prefixes.Count > 0 ? 1.0 / item.Prefixes.Count : 0;
        if (omen.EffectType is OmenEffect.ForceAnnulSuffix)
            return item.Suffixes.Count > 0 ? 1.0 / item.Suffixes.Count : 0;

        return ProbabilityOfHitting(item, goal, slotType);
    }

    private static double GoalMatchProbability(ModDefinition mod, GoalMod goal)
    {
        if (!mod.Group.Equals(goal.ModGroup, StringComparison.OrdinalIgnoreCase)) return 0;
        if (goal.MinTier.HasValue && mod.Tier > goal.MinTier.Value) return 0;
        if (!goal.MinStatValue.HasValue) return 1;

        return mod.Stats
            .Select(s => RollMeetsMinimumProbability(s, goal.MinStatValue.Value))
            .DefaultIfEmpty(0)
            .Max();
    }

    private static double RollMeetsMinimumProbability(StatRange stat, int minimum)
    {
        if (stat.Max < minimum) return 0;
        if (stat.Min >= minimum) return 1;

        var totalOutcomes = stat.Max - stat.Min + 1;
        if (totalOutcomes <= 0) return 0;

        var passingOutcomes = stat.Max - minimum + 1;
        return Math.Clamp((double)passingOutcomes / totalOutcomes, 0, 1);
    }
}
