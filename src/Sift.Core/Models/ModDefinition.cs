namespace Sift.Core.Models;

public record ModDefinition
{
    public required string ModId { get; init; }
    public required string Name { get; init; }
    public required ModSlotType SlotType { get; init; }
    public required string Group { get; init; }

    public string? ExclusionGroup { get; init; }

    public string Family => ExclusionGroup ?? Group;

    public required int RequiredLevel { get; init; }

    public int Tier { get; init; } = 1;

    public required IReadOnlyList<StatRange> Stats { get; init; }
    public string? Text { get; init; }

    public int Weight { get; init; } = 100;

    public bool WeightIsEstimated { get; init; }

    public bool IsEssenceOnly { get; init; }

    public bool IsLichExclusive { get; init; }

    public string? LichType { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<SpawnWeight> SpawnWeights { get; init; } = [];

    public IReadOnlyList<string> AddsTags { get; init; } = [];
}

public enum ModSlotType { Prefix, Suffix }

public record StatRange(string StatId, int Min, int Max);

public record SpawnWeight(string Tag, int Weight);
