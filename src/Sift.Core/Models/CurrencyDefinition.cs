namespace Sift.Core.Models;

public record CurrencyDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required CurrencyMechanic Mechanic { get; init; }

    public string? Tier { get; init; }

    public int? MinModLevel { get; init; }
}

public enum CurrencyMechanic
{
    Transmutation,
    Augmentation,
    Alchemy,
    Chaos,
    Regal,
    Exalted,
    Annulment,
    Divine,
    Vaal,
    Essence,
    Chance,
    Fracture,
}
