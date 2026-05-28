using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICraftingDataRepository
{
    Task<IReadOnlyList<ModDefinition>> GetModsAsync(CancellationToken ct = default);
    Task SaveModsAsync(IReadOnlyList<ModDefinition> mods, CancellationToken ct = default);

    Task<IReadOnlyList<CraftingBaseItem>> GetBaseItemsAsync(CancellationToken ct = default);
    Task SaveBaseItemsAsync(IReadOnlyList<CraftingBaseItem> items, CancellationToken ct = default);

    Task<DateTimeOffset?> GetLastSyncTimeAsync(CancellationToken ct = default);
    Task SetLastSyncTimeAsync(DateTimeOffset time, CancellationToken ct = default);
}
