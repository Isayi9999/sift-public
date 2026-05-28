using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICraftingPresetService
{
    Task<List<CraftingPreset>> GetAllPresetsAsync();
    Task SavePresetAsync(CraftingPreset preset);
    Task DeletePresetAsync(string presetId);
}
