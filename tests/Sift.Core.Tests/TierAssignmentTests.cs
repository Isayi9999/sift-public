using Sift.Core.Interfaces;
using Sift.Data.Repositories;
using Xunit;

namespace Sift.Core.Tests;

public class TierAssignmentTests
{
    [Theory]
    [InlineData(0, 20, Tier.SPlus)]   // 0% → S+
    [InlineData(1, 20, Tier.SPlus)]   // 5% → S+
    [InlineData(2, 20, Tier.S)]   // 10% → S (<=0.10)
    [InlineData(3, 20, Tier.A)]   // 15% → A
    [InlineData(6, 20, Tier.A)]   // 30% → A (<=0.30)
    [InlineData(7, 20, Tier.B)]   // 35% → B
    [InlineData(12, 20, Tier.B)]  // 60% → B (<=0.60)
    [InlineData(13, 20, Tier.C)]  // 65% → C
    [InlineData(17, 20, Tier.C)]  // 85% → C (<=0.85)
    [InlineData(18, 20, Tier.D)]  // 90% → D
    [InlineData(19, 20, Tier.D)]  // 95% → D
    public void AssignTier_ReturnsCorrectTier(int rank, int total, Tier expected)
    {
        Assert.Equal(expected, XpTrackingRepository.AssignTier(rank, total));
    }

    [Fact]
    public void AssignTier_SingleEntry_IsSPlus()
    {
        // 0/1 = 0% → S+
        Assert.Equal(Tier.SPlus, XpTrackingRepository.AssignTier(0, 1));
    }

    [Fact]
    public void AssignTier_ZeroTotal_IsD()
    {
        Assert.Equal(Tier.D, XpTrackingRepository.AssignTier(0, 0));
    }

    [Fact]
    public void AssignTier_TwoEntries()
    {
        // 0/2 = 0% → S+, 1/2 = 50% → B
        Assert.Equal(Tier.SPlus, XpTrackingRepository.AssignTier(0, 2));
        Assert.Equal(Tier.B, XpTrackingRepository.AssignTier(1, 2));
    }

    [Fact]
    public void AssignTier_TenEntries_Distribution()
    {
        Assert.Equal(Tier.SPlus, XpTrackingRepository.AssignTier(0, 10));  // 0% → S+
        Assert.Equal(Tier.S, XpTrackingRepository.AssignTier(1, 10));  // 10% → S (<=0.10)
        Assert.Equal(Tier.A, XpTrackingRepository.AssignTier(2, 10));  // 20% → A
        Assert.Equal(Tier.A, XpTrackingRepository.AssignTier(3, 10));  // 30% → A (<=0.30)
        Assert.Equal(Tier.B, XpTrackingRepository.AssignTier(5, 10));  // 50% → B
        Assert.Equal(Tier.B, XpTrackingRepository.AssignTier(6, 10));  // 60% → B (<=0.60)
        Assert.Equal(Tier.C, XpTrackingRepository.AssignTier(7, 10));  // 70% → C
        Assert.Equal(Tier.C, XpTrackingRepository.AssignTier(8, 10));  // 80% → C
        Assert.Equal(Tier.D, XpTrackingRepository.AssignTier(9, 10));  // 90% → D
    }
}
