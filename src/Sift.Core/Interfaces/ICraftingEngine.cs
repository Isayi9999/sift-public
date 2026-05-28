using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICraftingEngine
{
    bool CanApply(CurrencyDefinition currency, CraftableItem item);

    double ProbabilityOfHitting(CraftableItem item, GoalMod goal, ModSlotType slotType, int? minModLevel = null);

    double ProbabilityOfExalt(CraftableItem item, GoalMod goal, int? minModLevel = null);

    double ProbabilityOfChaosHit(CraftableItem item, GoalMod goal, int? minModLevel = null);

    double ProbabilityOfAnnulling(CraftableItem item, CraftedMod targetMod);

    double ProbabilityWithOmen(CraftableItem item, GoalMod goal,
        CurrencyDefinition currency, OmenDefinition omen);
}
