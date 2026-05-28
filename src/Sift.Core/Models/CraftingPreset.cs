namespace Sift.Core.Models;

public class CraftingPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public string BaseItemId { get; set; } = "";
    public string BaseName { get; set; } = "";
    public string ItemClass { get; set; } = "";
    public int ItemLevel { get; set; } = 85;

    public List<PresetMod> Mods { get; set; } = [];

    public List<PresetMod> PoolMods { get; set; } = [];
}

public class PresetMod
{
    public string ModGroup { get; set; } = "";
    public string? ExclusionGroup { get; set; }
    public string? DisplayText { get; set; }
    public string? SlotType { get; set; }
    public int? MinTier { get; set; }
}
