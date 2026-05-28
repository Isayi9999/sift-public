namespace Sift.Core.Models;

public record AnointmentDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<string> Stats { get; init; }
    public required IReadOnlyList<AnointmentEmotion> Emotions { get; init; }
}

public record AnointmentEmotion
{
    public required string Name { get; init; }
    public required string ItemName { get; init; }
}
