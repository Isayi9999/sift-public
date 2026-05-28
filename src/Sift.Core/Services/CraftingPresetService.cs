using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class CraftingPresetService : ICraftingPresetService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _presetsDir;
    private readonly ILogger<CraftingPresetService> _logger;

    public CraftingPresetService(string presetsDir, ILogger<CraftingPresetService> logger)
    {
        _presetsDir = presetsDir;
        _logger = logger;
    }

    public async Task<List<CraftingPreset>> GetAllPresetsAsync()
    {
        if (!Directory.Exists(_presetsDir))
            return [];

        var presets = new List<CraftingPreset>();
        foreach (var file in Directory.GetFiles(_presetsDir, "*.json"))
        {
            try
            {
                var json = await File.ReadAllTextAsync(file);
                var preset = JsonSerializer.Deserialize<CraftingPreset>(json, JsonOptions);
                if (preset is not null)
                    presets.Add(preset);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Skipping corrupt preset file: {File}", Path.GetFileName(file));
            }
        }

        return presets
            .OrderBy(p => p.ItemClass)
            .ThenBy(p => p.BaseName)
            .ThenBy(p => p.Name)
            .ToList();
    }

    public async Task SavePresetAsync(CraftingPreset preset)
    {
        Directory.CreateDirectory(_presetsDir);
        var path = Path.Combine(_presetsDir, $"{preset.Id}.json");
        var json = JsonSerializer.Serialize(preset, JsonOptions);
        await File.WriteAllTextAsync(path, json);
        _logger.LogInformation("Saved preset {Name} ({Id}) for {Base}", preset.Name, preset.Id, preset.BaseName);
    }

    public async Task DeletePresetAsync(string presetId)
    {
        var path = Path.Combine(_presetsDir, $"{presetId}.json");
        if (File.Exists(path))
        {
            File.Delete(path);
            _logger.LogInformation("Deleted preset {Id}", presetId);
        }

        await Task.CompletedTask;
    }
}
