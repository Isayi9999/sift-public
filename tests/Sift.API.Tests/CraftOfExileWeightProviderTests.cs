using Microsoft.Extensions.Logging.Abstractions;
using Sift.API.CraftingData;
using Xunit;

namespace Sift.API.Tests;

public class CraftOfExileWeightProviderTests
{

    private const string SampleJson = """
        {
          "modifiers": {
            "seq": [
              { "id_modifier": 101, "modgroups": "[\"LocalPhysicalDamagePercent\"]", "affix": "prefix" },
              { "id_modifier": 102, "modgroups": "[\"IncreasedAccuracy\"]", "affix": "suffix" },
              { "id_modifier": 103, "modgroups": "[\"SpellDamage\"]", "affix": "corrupted" }
            ]
          },
          "tiers": {
            "101": {
              "20": [
                { "ilvl": 75, "weighting": 50 },
                { "ilvl": 60, "weighting": 100 }
              ],
              "99": [
                { "ilvl": 75, "weighting": 200 }
              ]
            },
            "102": {
              "20": [
                { "ilvl": 60, "weighting": 1000 }
              ]
            }
          },
          "bases": {
            "seq": [
              { "id_base": 20, "name_base": "Bow" },
              { "id_base": 99, "name_base": "Signet Ring" },
              { "id_base": 228, "name_base": "Crossbow" },
              { "id_base": 229, "name_base": "Focus" },
              { "id_base": 5, "name_base": "Shield (STR)" },
              { "id_base": 6, "name_base": "Shield (DEX)" },
              { "id_base": 30, "name_base": "Body Armour (STR)" },
              { "id_base": 31, "name_base": "Body Armour (DEX)" },
              { "id_base": 32, "name_base": "Body Armour (DEX/INT)" },
              { "id_base": 40, "name_base": "Boots (DEX/INT)" },
              { "id_base": 1, "name_base": "Ring" },
              { "id_base": 2, "name_base": "Amulet" },
              { "id_base": 3, "name_base": "Belt" }
            ]
          }
        }
        """;

    private static CraftOfExileWeightProvider CreateProvider(string? json = null)
    {
        var provider = new CraftOfExileWeightProvider(NullLogger<CraftOfExileWeightProvider>.Instance);
        provider.InitializeFromJson(json ?? SampleJson);
        return provider;
    }

    [Fact]
    public void ParseJson_LoadsData()
    {
        var provider = CreateProvider();

        Assert.True(provider.IsInitialized);

        Assert.True(provider.TryGetWeight("LocalPhysicalDamagePercent", 20, 75, out var weight));
        Assert.Equal(50, weight);
    }

    [Fact]
    public void ParseJson_SkipsCorruptedAffixes()
    {
        var provider = CreateProvider();

        Assert.False(provider.TryGetWeight("SpellDamage", 20, 75, out _));
    }

    [Fact]
    public void TryGetWeight_ReturnsCorrectWeight_ForKnownCombo()
    {
        var provider = CreateProvider();

        Assert.True(provider.TryGetWeight("LocalPhysicalDamagePercent", 20, 75, out var w1));
        Assert.Equal(50, w1);

        Assert.True(provider.TryGetWeight("LocalPhysicalDamagePercent", 20, 60, out var w2));
        Assert.Equal(100, w2);

        Assert.True(provider.TryGetWeight("LocalPhysicalDamagePercent", 99, 75, out var w3));
        Assert.Equal(200, w3);

        Assert.True(provider.TryGetWeight("IncreasedAccuracy", 20, 60, out var w4));
        Assert.Equal(1000, w4);
    }

    [Fact]
    public void TryGetWeight_ReturnsFalse_ForUnknownCombo()
    {
        var provider = CreateProvider();

        Assert.False(provider.TryGetWeight("NonexistentGroup", 20, 75, out _));

        Assert.False(provider.TryGetWeight("LocalPhysicalDamagePercent", 999, 75, out _));

        Assert.False(provider.TryGetWeight("LocalPhysicalDamagePercent", 20, 99, out _));

        Assert.False(provider.TryGetWeight("LocalPhysicalDamagePercent", -1, 75, out _));
    }

    [Theory]
    [InlineData(new[] { "bow", "weapon", "ranged", "default" }, "Bow", 20)]
    [InlineData(new[] { "crossbow", "weapon", "ranged", "default" }, "Bow", 228)]
    [InlineData(new[] { "focus", "default" }, "Focus", 229)]
    [InlineData(new[] { "ring", "default" }, "Ring", 1)]
    [InlineData(new[] { "amulet", "default" }, "Amulet", 2)]
    [InlineData(new[] { "belt", "default" }, "Belt", 3)]
    public void ResolveCoeBaseId_MapsWeaponAndJewelryTags(string[] tags, string itemClass, int expectedId)
    {
        var provider = CreateProvider();
        var result = provider.ResolveCoeBaseId(tags, itemClass);
        Assert.Equal(expectedId, result);
    }

    [Fact]
    public void ResolveCoeBaseId_MapsShieldAttributes()
    {
        var provider = CreateProvider();

        Assert.Equal(5, provider.ResolveCoeBaseId(["shield", "str_shield", "default"], "Shield"));
        Assert.Equal(6, provider.ResolveCoeBaseId(["shield", "dex_shield", "default"], "Shield"));
    }

    [Fact]
    public void ResolveCoeBaseId_MapsArmourByClassAndAttribute()
    {
        var provider = CreateProvider();

        Assert.Equal(30, provider.ResolveCoeBaseId(
            ["body_armour", "str_armour", "default"], "Body Armour"));

        Assert.Equal(31, provider.ResolveCoeBaseId(
            ["body_armour", "dex_armour", "default"], "Body Armour"));

        Assert.Equal(32, provider.ResolveCoeBaseId(
            ["body_armour", "dex_int_armour", "default"], "Body Armour"));

        Assert.Equal(40, provider.ResolveCoeBaseId(
            ["boots", "dex_int_armour", "default"], "Boots"));
    }

    [Fact]
    public void ResolveCoeBaseId_ReturnsNegativeOne_ForUnknownTags()
    {
        var provider = CreateProvider();

        Assert.Equal(-1, provider.ResolveCoeBaseId(["unknown_tag"], "Unknown"));
    }
}
