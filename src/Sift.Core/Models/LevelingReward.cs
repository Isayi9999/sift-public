namespace Sift.Core.Models;

public enum LevelingRewardKind
{
    Permanent,
    SkillGem,
    SupportGem,
    SpiritGem,
    Currency,
    Unlock,
    Trial,
    Gear,
    Choice
}

public sealed record LevelingReward(
    string Id,
    string Act,
    int Order,
    string Zone,
    string Objective,
    string Reward,
    LevelingRewardKind Kind,
    int? GemLevel = null,
    string[]? Choices = null,
    string[]? Tags = null)
{
    public IReadOnlyList<string> ChoiceOptions => Choices ?? [];
    public IReadOnlyList<string> SearchTags => Tags ?? [];
}
