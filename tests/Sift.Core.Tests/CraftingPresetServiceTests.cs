using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CraftingPresetServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly CraftingPresetService _service;

    public CraftingPresetServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "sift-test-presets-" + Guid.NewGuid().ToString("N")[..8]);
        _service = new CraftingPresetService(_tempDir, NullLogger<CraftingPresetService>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    [Fact]
    public async Task GetAllPresets_EmptyDir_ReturnsEmpty()
    {
        var result = await _service.GetAllPresetsAsync();
        Assert.Empty(result);
    }

    [Fact]
    public async Task SaveAndLoad_RoundTrip()
    {
        var preset = new CraftingPreset
        {
            Name = "My Bow Build",
            BaseItemId = "Metadata/Items/Weapons/TwoHandWeapons/Bows/Bow1",
            BaseName = "Obliterator Bow",
            ItemClass = "Bows",
            ItemLevel = 85,
            Mods =
            [
                new PresetMod { ModGroup = "IncreasedLife", SlotType = "Prefix", MinTier = 1, DisplayText = "+100 to Life" },
                new PresetMod { ModGroup = "CritChance", SlotType = "Suffix", MinTier = 2, ExclusionGroup = "CritFamily" },
            ],
        };

        await _service.SavePresetAsync(preset);
        var loaded = await _service.GetAllPresetsAsync();

        Assert.Single(loaded);
        var p = loaded[0];
        Assert.Equal("My Bow Build", p.Name);
        Assert.Equal("Obliterator Bow", p.BaseName);
        Assert.Equal("Bows", p.ItemClass);
        Assert.Equal(85, p.ItemLevel);
        Assert.Equal(2, p.Mods.Count);
        Assert.Equal("IncreasedLife", p.Mods[0].ModGroup);
        Assert.Equal("Prefix", p.Mods[0].SlotType);
        Assert.Equal(1, p.Mods[0].MinTier);
        Assert.Equal("CritFamily", p.Mods[1].ExclusionGroup);
    }

    [Fact]
    public async Task Delete_RemovesPreset()
    {
        var preset = new CraftingPreset
        {
            Name = "To Delete",
            BaseItemId = "test",
            BaseName = "Test Base",
            ItemClass = "Helmets",
        };

        await _service.SavePresetAsync(preset);
        var before = await _service.GetAllPresetsAsync();
        Assert.Single(before);

        await _service.DeletePresetAsync(preset.Id);
        var after = await _service.GetAllPresetsAsync();
        Assert.Empty(after);
    }

    [Fact]
    public async Task Delete_NonExistent_NoError()
    {
        await _service.DeletePresetAsync("nonexistent");

    }

    [Fact]
    public async Task CorruptFile_IsSkipped()
    {
        Directory.CreateDirectory(_tempDir);
        await File.WriteAllTextAsync(Path.Combine(_tempDir, "corrupt.json"), "{{not valid json}}");

        var good = new CraftingPreset
        {
            Name = "Good Preset",
            BaseItemId = "test",
            BaseName = "Test",
            ItemClass = "Bows",
        };
        await _service.SavePresetAsync(good);

        var result = await _service.GetAllPresetsAsync();
        Assert.Single(result);
        Assert.Equal("Good Preset", result[0].Name);
    }

    [Fact]
    public async Task GetAll_SortedByClassBaseName()
    {
        await _service.SavePresetAsync(new CraftingPreset
        {
            Name = "Z Build", BaseItemId = "z", BaseName = "Zephyr Bow", ItemClass = "Bows",
        });
        await _service.SavePresetAsync(new CraftingPreset
        {
            Name = "A Build", BaseItemId = "a", BaseName = "Alpha Helm", ItemClass = "Helmets",
        });
        await _service.SavePresetAsync(new CraftingPreset
        {
            Name = "B Build", BaseItemId = "b", BaseName = "Alpha Bow", ItemClass = "Bows",
        });

        var result = await _service.GetAllPresetsAsync();
        Assert.Equal(3, result.Count);

        Assert.Equal("Bows", result[0].ItemClass);
        Assert.Equal("Alpha Bow", result[0].BaseName);
        Assert.Equal("Bows", result[1].ItemClass);
        Assert.Equal("Zephyr Bow", result[1].BaseName);
        Assert.Equal("Helmets", result[2].ItemClass);
    }

    [Fact]
    public async Task SavePreset_CreatesDirectory()
    {
        Assert.False(Directory.Exists(_tempDir));

        await _service.SavePresetAsync(new CraftingPreset
        {
            Name = "Test",
            BaseItemId = "test",
            BaseName = "Test",
            ItemClass = "Bows",
        });

        Assert.True(Directory.Exists(_tempDir));
        Assert.Single(Directory.GetFiles(_tempDir, "*.json"));
    }

    [Fact]
    public async Task SavePreset_FileIsReadableJson()
    {
        var preset = new CraftingPreset
        {
            Name = "Readable",
            BaseItemId = "test",
            BaseName = "Test Bow",
            ItemClass = "Bows",
            ItemLevel = 90,
            Mods = [new PresetMod { ModGroup = "Life", SlotType = "Prefix" }],
        };

        await _service.SavePresetAsync(preset);

        var file = Directory.GetFiles(_tempDir, "*.json").Single();
        var json = await File.ReadAllTextAsync(file);
        var doc = JsonDocument.Parse(json);
        Assert.Equal("Readable", doc.RootElement.GetProperty("name").GetString());
        Assert.True(json.Contains('\n'));
    }
}
