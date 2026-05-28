using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class SpreadEstimatorTests
{
    private readonly SpreadEstimator _estimator = new();

    [Fact]
    public void Estimate_HighVolume_ReturnsTightSpread()
    {
        var rate = new ExchangeRate { Have = "A", Want = "B", Rate = 10, Source = "test", Volume = 100 };
        var estimate = _estimator.Estimate(rate);

        Assert.Equal(LiquidityTier.High, estimate.Liquidity);
        Assert.Equal(1.0, estimate.SpreadPercent);
    }

    [Fact]
    public void Estimate_MediumVolume_ReturnsModerateSpread()
    {
        var rate = new ExchangeRate { Have = "A", Want = "B", Rate = 10, Source = "test", Volume = 25 };
        var estimate = _estimator.Estimate(rate);

        Assert.Equal(LiquidityTier.Medium, estimate.Liquidity);
        Assert.Equal(3.0, estimate.SpreadPercent);
    }

    [Fact]
    public void Estimate_LowVolume_ReturnsWideSpread()
    {
        var rate = new ExchangeRate { Have = "A", Want = "B", Rate = 10, Source = "test", Volume = 5 };
        var estimate = _estimator.Estimate(rate);

        Assert.Equal(LiquidityTier.Low, estimate.Liquidity);
        Assert.Equal(8.0, estimate.SpreadPercent);
    }

    [Fact]
    public void Estimate_NullVolume_TreatedAsLow()
    {
        var rate = new ExchangeRate { Have = "A", Want = "B", Rate = 10, Source = "test" };
        var estimate = _estimator.Estimate(rate);

        Assert.Equal(LiquidityTier.Low, estimate.Liquidity);
    }

    [Fact]
    public void Estimate_BoundaryVolume50_IsHigh()
    {
        var rate = new ExchangeRate { Have = "A", Want = "B", Rate = 10, Source = "test", Volume = 50 };
        var estimate = _estimator.Estimate(rate);

        Assert.Equal(LiquidityTier.High, estimate.Liquidity);
    }

    [Fact]
    public void EstimateTotalSpread_SumsAllHops()
    {
        var matrix = new ExchangeRateMatrix();
        matrix.Add(new ExchangeRate { Have = "A", Want = "B", Rate = 10, Source = "s", Volume = 100 });
        matrix.Add(new ExchangeRate { Have = "B", Want = "C", Rate = 5, Source = "s", Volume = 25 });
        matrix.Add(new ExchangeRate { Have = "C", Want = "A", Rate = 0.025, Source = "s", Volume = 3 });

        var opp = new ArbitrageOpportunity
        {
            Path = ["A", "B", "C", "A"],
            Rates = [10, 5, 0.025],
            ProductOfRates = 1.25,
            Source = "test"
        };

        var totalSpread = _estimator.EstimateTotalSpread(opp, matrix);
        Assert.Equal(12.0, totalSpread);
    }

    [Fact]
    public void NetProfitPercent_SubtractsSpread()
    {
        var estimate = new SpreadEstimate
        {
            Rate = new ExchangeRate { Have = "A", Want = "B", Rate = 10, Source = "test" },
            SpreadPercent = 5.0,
            Liquidity = LiquidityTier.Medium
        };

        Assert.Equal(20.0, estimate.NetProfitPercent(25.0));
        Assert.Equal(-5.0, estimate.NetProfitPercent(0.0));
    }
}
