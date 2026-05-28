using Sift.Core.Models;
using Xunit;

namespace Sift.Core.Tests;

public class ModFilterEntryTests
{
    [Fact]
    public void ToStatFilter_MinOperator_SetsMinOnly()
    {
        var entry = new ModFilterEntry
        {
            StatId = "explicit.stat_life",
            ModText = "+45 to maximum Life",
            Value = 45,
            Operator = FilterOperator.Min
        };

        var filter = entry.ToStatFilter();

        Assert.Equal("explicit.stat_life", filter.Id);
        Assert.Equal(45, filter.Value?.Min);
        Assert.Null(filter.Value?.Max);
    }

    [Fact]
    public void ToStatFilter_MaxOperator_SetsMaxOnly()
    {
        var entry = new ModFilterEntry
        {
            StatId = "explicit.stat_life",
            ModText = "+45 to maximum Life",
            Value = 45,
            Operator = FilterOperator.Max
        };

        var filter = entry.ToStatFilter();

        Assert.Equal("explicit.stat_life", filter.Id);
        Assert.Null(filter.Value?.Min);
        Assert.Equal(45, filter.Value?.Max);
    }

    [Fact]
    public void ToStatFilter_ExactOperator_SetsMinAndMax()
    {
        var entry = new ModFilterEntry
        {
            StatId = "explicit.stat_life",
            ModText = "+45 to maximum Life",
            Value = 45,
            Operator = FilterOperator.Exact
        };

        var filter = entry.ToStatFilter();

        Assert.Equal("explicit.stat_life", filter.Id);
        Assert.Equal(45, filter.Value?.Min);
        Assert.Equal(45, filter.Value?.Max);
    }

    [Fact]
    public void ToStatFilter_NullValue_ReturnsNullMinMax()
    {
        var entry = new ModFilterEntry
        {
            StatId = "explicit.stat_life",
            ModText = "Some mod",
            Value = null,
            Operator = FilterOperator.Min
        };

        var filter = entry.ToStatFilter();

        Assert.Equal("explicit.stat_life", filter.Id);
        Assert.Null(filter.Value);
    }
}
