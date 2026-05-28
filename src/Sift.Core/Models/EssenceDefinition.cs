namespace Sift.Core.Models;

public class EssenceDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    public required string BaseName { get; init; }

    public required EssenceTier Tier { get; init; }

    public required string GuaranteedModGroup { get; init; }

    public required string GuaranteedModText { get; init; }

    public required ItemRarity TargetRarity { get; init; }

    public IReadOnlyList<string> ApplicableItemClasses { get; init; } = [];

    public IReadOnlyList<EssenceModVariant> Variants { get; init; } = [];

    public bool IsTargetedChaos => Tier is EssenceTier.Perfect or EssenceTier.Corrupted;

    public (string ModGroup, string ModText) GetModForItemClass(string itemClass)
    {
        foreach (var v in Variants)
        {
            if (v.ItemClasses.Contains(itemClass))
                return (v.GuaranteedModGroup, v.GuaranteedModText);
        }
        return (GuaranteedModGroup, GuaranteedModText);
    }
}

public class EssenceModVariant
{
    public required string GuaranteedModGroup { get; init; }
    public required string GuaranteedModText { get; init; }
    public required IReadOnlyList<string> ItemClasses { get; init; }
}

public enum EssenceTier
{
    Lesser,
    Normal,
    Greater,
    Perfect,
    Corrupted,
}
