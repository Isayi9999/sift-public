using Sift.Core.Models;
using Xunit;

namespace Sift.Core.Tests;

public class ExchangeRateMatrixTests
{
    [Fact]
    public void Add_SingleRate_CanBeRetrieved()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "Chaos", Want = "Exalted", Rate = 0.02, Source = "test" });

        var rate = matrix.GetRate("Chaos", "Exalted");
        Assert.NotNull(rate);
        Assert.Equal(0.02, rate.Rate);
    }

    [Fact]
    public void GetRate_MissingPair_ReturnsNull()
    {
        var matrix = new ExchangeRateMatrix();
        Assert.Null(matrix.GetRate("Chaos", "Exalted"));
    }

    [Fact]
    public void Currencies_TracksAllAdded()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "Chaos", Want = "Exalted", Rate = 0.02, Source = "test" });
        matrix.Add(new ExchangeRate { Have = "Exalted", Want = "Divine", Rate = 0.25, Source = "test" });

        Assert.Contains("Chaos", matrix.Currencies);
        Assert.Contains("Exalted", matrix.Currencies);
        Assert.Contains("Divine", matrix.Currencies);
        Assert.Equal(3, matrix.Currencies.Count);
    }

    [Fact]
    public void GetRate_MultipleSourcesSamePair_ReturnsHighestVolume()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "low-vol", Volume = 5 });
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 11.0, Source = "high-vol", Volume = 100 });

        var rate = matrix.GetRate("A", "B");
        Assert.NotNull(rate);
        Assert.Equal("high-vol", rate.Source);
        Assert.Equal(11.0, rate.Rate);
    }

    [Fact]
    public void GetRate_BySource_ReturnsSpecificSource()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "ninja" });
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 11.0, Source = "trade" });

        var ninja = matrix.GetRate("A", "B", "ninja");
        var trade = matrix.GetRate("A", "B", "trade");

        Assert.NotNull(ninja);
        Assert.Equal(10.0, ninja.Rate);
        Assert.NotNull(trade);
        Assert.Equal(11.0, trade.Rate);
    }

    [Fact]
    public void GetAllRates_ReturnsBothSources()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "s1" });
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 11.0, Source = "s2" });

        var rates = matrix.GetAllRates("A", "B");
        Assert.Equal(2, rates.Count);
    }

    [Fact]
    public void GetAllPairs_ReturnsUniquePairs()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "s1" });
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 11.0, Source = "s2" });
        matrix.Add(new ExchangeRate { Have = "B", Want = "A", Rate = 0.1, Source = "s1" });

        var pairs = matrix.GetAllPairs();
        Assert.Equal(2, pairs.Count);
    }

    [Fact]
    public void AllRates_ReturnsAll()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "s1" });
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 11.0, Source = "s2" });
        matrix.Add(new ExchangeRate { Have = "B", Want = "A", Rate = 0.1, Source = "s1" });

        Assert.Equal(3, matrix.AllRates.Count);
    }
}
