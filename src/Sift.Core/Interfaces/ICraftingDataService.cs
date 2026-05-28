using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICraftingDataService
{
    Task InitializeAsync(CancellationToken ct = default);

    List<ModDefinition> GetEligibleMods(CraftableItem item, ModSlotType slotType, int? minModLevel = null);

    List<ModDefinition> GetModPool(string baseItemId, int itemLevel, ModSlotType? slotType = null, int? minModLevel = null);

    CurrencyDefinition? GetCurrency(string currencyId);

    List<CurrencyDefinition> GetCurrencyTiers(CurrencyMechanic mechanic);

    List<OmenDefinition> GetOmens();

    List<OmenDefinition> GetOmensForCurrency(string currencyName);

    OmenDefinition? GetOmenByEffect(OmenEffect effect);

    List<EssenceDefinition> GetEssences();

    List<AnointmentDefinition> GetAnointments();

    List<EssenceDefinition> FindEssenceForMod(string modGroup, string? itemClass = null);

    List<ModDefinition> GetDesecratableModPool(CraftableItem item, ModSlotType slotType);

    List<ModDefinition> GetLichModsForItem(CraftableItem item);

    List<ModDefinition> GetEssenceModsForItem(CraftableItem item);

    decimal GetMarketPrice(string itemName);

    bool HasMarketPrices { get; }

    Task UpdateMarketPricesAsync(string league, CancellationToken ct = default);

    List<CraftingBaseItem> GetCraftableBases();

    CraftingBaseItem? GetBaseItem(string baseItemId);

    CraftingBaseItem? FindBaseItem(string baseName, string itemClass);

    CraftingBaseItem? FindBaseItemBySubstring(string text, string itemClass);

    int TotalModCount { get; }
    DateTime? LastUpdated { get; }
    bool IsInitialized { get; }
}

public record CraftingBaseItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string ItemClass { get; init; }
    public required IReadOnlyList<string> Tags { get; init; }
    public int DropLevel { get; init; }
    public IReadOnlyList<string> Implicits { get; init; } = [];
}
