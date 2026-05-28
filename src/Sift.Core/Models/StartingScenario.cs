namespace Sift.Core.Models;

public record StartingScenario
{
    public required StartingScenarioType Type { get; init; }

    public decimal EstimatedCost { get; init; }

    public required string Description { get; init; }

    public bool IsRecommended { get; init; }

    public string? MethodLabel { get; init; }

    public string? TargetModName { get; init; }

    public string? DetailText { get; init; }

    public TradeQuery? TradeQuery { get; init; }
}

public class StartingPointEvaluation
{
    public required StartingScenario Recommended { get; init; }

    public required IReadOnlyList<StartingScenario> AllScenarios { get; init; }
}

public enum StartingScenarioType
{
    MagicBaseFromTrade,

    NormalBaseTransmute,

    FracturedRareFromTrade,

    BaseFromTrade,
}
