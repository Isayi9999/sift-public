using Sift.Core.Models;
using Xunit;

namespace Sift.Core.Tests;

public class LeagueTests
{
    [Fact]
    public void League_Record_Equality()
    {
        var a = new League("league1", "League 1", "pc", LeagueCategory.Challenge);
        var b = new League("league1", "League 1", "pc", LeagueCategory.Challenge);

        Assert.Equal(a, b);
    }
}
