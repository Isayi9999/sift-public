using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class LevelingRewardCatalogTests
{
    [Theory]
    [InlineData("Uncut Skill Gem (Level 10)", "The Molten Vault")]
    [InlineData("Uncut Skill Gem (Level 13)", "Journey's End")]
    [InlineData("Lesser Jeweller's Orb", "Kedge Bay")]
    [InlineData("Lesser Jeweller's Orb", "Isle of Kin")]
    [InlineData("Lesser Jeweller's Orb", "Sandswept Marsh")]
    [InlineData("Lesser Jeweller's Orb", "Buried Shrines")]
    [InlineData("Greater Jeweller's Orb", "Ngakanu")]
    [InlineData("Orb of Alchemy", "Ogham Manor")]
    [InlineData("Orb of Alchemy", "The Lost City")]
    [InlineData("Orb of Alchemy", "Jungle Ruins")]
    [InlineData("Orb of Alchemy", "Journey's End")]
    [InlineData("Orb of Alchemy", "Pools of Khatal")]
    [InlineData("Artificer's Orb", "Jiquani's Machinarium")]
    [InlineData("Gemcutter's Prism", "Keth")]
    [InlineData("Gemcutter's Prism", "The Spires of Deshar")]
    [InlineData("Gemcutter's Prism", "Isle of Kin")]
    [InlineData("Blank Greater Rune", "Isle of Kin")]
    [InlineData("Greater Mind Rune", "Halls of the Dead")]
    [InlineData("Random Rune", "Halls of the Dead")]
    [InlineData("Chaos Orb", "Eye of Hinekora")]
    [InlineData("Chaos Orb", "Howling Caves")]
    [InlineData("Vaal Orb", "Apex of Filth")]
    [InlineData("Vaal Orb", "The Black Chambers")]
    [InlineData("Vaal Orb", "The Cuachic Vault")]
    [InlineData("3 Regal Orbs", "Arastas")]
    [InlineData("3 Exalted Orbs", "Arastas")]
    [InlineData("Uncut Spirit Gem (Level 10)", "Jiquani's Sanctum")]
    public void Rewards_ContainKeyGuaranteedTargets(string reward, string zone)
    {
        Assert.Contains(LevelingRewardCatalog.Rewards, r =>
            r.Reward == reward &&
            r.Zone == zone);
    }

    [Theory]
    [InlineData("Buried Shrines", 2)]
    [InlineData("Vastiri Outskirts", 2)]
    [InlineData("Mawdun Mine", 2)]
    [InlineData("Sandswept Marsh", 3)]
    [InlineData("The Drowned City", 3)]
    [InlineData("Utzaal", 3)]
    [InlineData("Isle of Kin", 4)]
    public void Rewards_ContainCurrentGuaranteedSupportGemLevels(string zone, int level)
    {
        Assert.Contains(LevelingRewardCatalog.Rewards, r =>
            r.Kind == LevelingRewardKind.SupportGem &&
            r.Zone == zone &&
            r.GemLevel == level);
    }

    [Theory]
    [InlineData("Mausoleum of the Praetor", "Random Lesser Rune")]
    [InlineData("Deshar", "Random Lesser Rune")]
    [InlineData("The Azak Bog", "Random Rune")]
    [InlineData("Solitary Confinement", "Random Rune")]
    [InlineData("Halls of the Dead", "Random Rune")]
    [InlineData("Isle of Kin", "Blank Greater Rune")]
    [InlineData("Halls of the Dead", "Greater Mind Rune")]
    [InlineData("Holten", "Random Greater Rune")]
    [InlineData("Kriar Village", "Random Greater Rune")]
    public void Rewards_ContainUsefulGuaranteedRunes(string zone, string reward)
    {
        Assert.Contains(LevelingRewardCatalog.Rewards, r =>
            r.Zone == zone &&
            r.Reward == reward &&
            r.SearchTags.Contains("rune"));
    }

    [Fact]
    public void Rewards_ContainUpdatedChoiceDetails()
    {
        Assert.Contains(LevelingRewardCatalog.Rewards, r =>
            r.Zone == "Valley of the Titans" &&
            r.Reward == "+1 Charm Slot and charm effect choice" &&
            r.ChoiceOptions.Contains("30% increased Charm Effect Duration"));

        Assert.Contains(LevelingRewardCatalog.Rewards, r =>
            r.Zone == "Buried Shrines" &&
            r.Reward == "Magic resistance ring and matching rune" &&
            r.ChoiceOptions.Contains("Topaz Ring + Storm Rune"));
    }

    [Fact]
    public void Rewards_AreInChronologicalOrder()
    {
        var orders = LevelingRewardCatalog.Rewards.Select(r => r.Order).ToList();
        Assert.Equal(orders.OrderBy(x => x), orders);
    }
}
