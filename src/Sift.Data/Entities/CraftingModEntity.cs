namespace Sift.Data.Entities;

public class CraftingModEntity
{
    public int Id { get; set; }
    public required string ModId { get; set; }
    public required string Name { get; set; }
    public required string SlotType { get; set; }
    public required string ModGroup { get; set; }
    public int RequiredLevel { get; set; }
    public int Tier { get; set; }
    public required string StatsJson { get; set; }
    public string? Text { get; set; }
    public int Weight { get; set; }
    public bool WeightIsEstimated { get; set; }
    public bool IsEssenceOnly { get; set; }
    public required string TagsJson { get; set; }
    public required string SpawnWeightsJson { get; set; }
    public required string AddsTagsJson { get; set; }
}
