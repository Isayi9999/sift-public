namespace Sift.Core.Models;

public class CraftableItem
{
    public required string BaseItemId { get; set; }
    public required string BaseName { get; set; }
    public required string ItemClass { get; set; }
    public required List<string> Tags { get; set; }
    public required int ItemLevel { get; set; }
    public ItemRarity Rarity { get; set; } = ItemRarity.Rare;
    public CraftingBaseMarketProfile BaseMarketProfile { get; set; } = CraftingBaseMarketProfile.Normal;
    public int? ExceptionalSockets { get; set; }
    public int? ExceptionalQuality { get; set; }
    public int? Sockets { get; set; }
    public int? Quality { get; set; }
    public decimal? BaseMarketPriceChaos { get; set; }

    public List<CraftedMod> Prefixes { get; set; } = [];
    public List<CraftedMod> Suffixes { get; set; } = [];
    public List<CraftedMod> Implicits { get; set; } = [];

    public HashSet<string> FracturedMods { get; set; } = [];

    public bool HasCraftedModifier { get; set; }

    public bool HasDesecrateMod { get; set; }

    public int MaxPrefixes => Rarity == ItemRarity.Magic ? 1 : 3;
    public int MaxSuffixes => Rarity == ItemRarity.Magic ? 1 : 3;
    public int OpenPrefixes => MaxPrefixes - Prefixes.Count;
    public int OpenSuffixes => MaxSuffixes - Suffixes.Count;
    public bool HasOpenPrefix => OpenPrefixes > 0;
    public bool HasOpenSuffix => OpenSuffixes > 0;
    public int TotalMods => Prefixes.Count + Suffixes.Count;

    public HashSet<string> OccupiedGroups =>
        [..Prefixes.Select(m => m.Definition.Family), ..Suffixes.Select(m => m.Definition.Family)];

    public CraftableItem DeepCopy() => new()
    {
        BaseItemId = BaseItemId,
        BaseName = BaseName,
        ItemClass = ItemClass,
        Tags = [..Tags],
        ItemLevel = ItemLevel,
        Rarity = Rarity,
        BaseMarketProfile = BaseMarketProfile,
        ExceptionalSockets = ExceptionalSockets,
        ExceptionalQuality = ExceptionalQuality,
        Sockets = Sockets,
        Quality = Quality,
        BaseMarketPriceChaos = BaseMarketPriceChaos,
        Prefixes = Prefixes.Select(m => m.Copy()).ToList(),
        Suffixes = Suffixes.Select(m => m.Copy()).ToList(),
        Implicits = Implicits.Select(m => m.Copy()).ToList(),
        FracturedMods = [..FracturedMods],
        HasCraftedModifier = HasCraftedModifier,
        HasDesecrateMod = HasDesecrateMod,
    };
}

public enum CraftingBaseMarketProfile
{
    Normal,
    ExceptionalSockets,
    ExceptionalQuality,
}

public class CraftedMod
{
    public required ModDefinition Definition { get; set; }
    public required List<int> RolledValues { get; set; }
    public bool IsCrafted { get; set; }
    public bool IsDesecrated { get; set; }

    public CraftedMod Copy() => new()
    {
        Definition = Definition,
        RolledValues = [..RolledValues],
        IsCrafted = IsCrafted,
        IsDesecrated = IsDesecrated,
    };
}
