namespace Sift.Core.Models;

public record OmenDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Effect { get; init; }
    public required string AffectedCurrency { get; init; }
    public required OmenEffect EffectType { get; init; }

    public ModSlotType? TargetSide { get; init; }
}

public enum OmenEffect
{
    ForcePrefix,
    ForceSuffix,
    DoubleAction,
    CatalysingExalt,
    ForceAnnulPrefix,
    ForceAnnulSuffix,
    ChaosWhittling,
    ChaosPrefixErase,
    ChaosSuffixErase,
    OmenOfLight,
    AbyssalEchoes,
    SinistralNecromancy,
    DextralNecromancy,
    Blackblooded,
    Liege,
    Sovereign,
}
