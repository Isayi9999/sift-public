namespace Sift.Core.Models;

public static class RarityDisplay
{
    public static string GetCssClass(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Unique => "rarity-unique",
        ItemRarity.Rare => "rarity-rare",
        ItemRarity.Magic => "rarity-magic",
        ItemRarity.Currency => "rarity-currency",
        ItemRarity.Gem => "rarity-gem",
        ItemRarity.DivinationCard => "rarity-divcard",
        _ => ""
    };

    public static string GetHexColor(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Unique => "#af6025",
        ItemRarity.Rare => "#ffff77",
        ItemRarity.Magic => "#8888ff",
        ItemRarity.Currency => "#aa9e82",
        ItemRarity.Gem => "#1ba29b",
        ItemRarity.DivinationCard => "#0ebafc",
        _ => "#c8c8c8"
    };
}
