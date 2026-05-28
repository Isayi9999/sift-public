using Sift.Core.Models;
using Sift.Core.Interfaces;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CompositeRateMatrixServiceTests
{
    [Fact]
    public async Task BuildMatrix_CombinesTwoSources()
    {
        var source1 = new FakeRateMatrixService(
            new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "ninja" });
        var source2 = new FakeRateMatrixService(
            new ExchangeRate { Have = "A", Want = "B", Rate = 11.0, Source = "trade" });

        var composite = new CompositeRateMatrixService([source1, source2]);
        var matrix = await composite.BuildMatrixAsync("test");

        var rates = matrix.GetAllRates("A", "B");
        Assert.Equal(2, rates.Count);
        Assert.Contains(rates, r => r.Source == "ninja" && r.Rate == 10.0);
        Assert.Contains(rates, r => r.Source == "trade" && r.Rate == 11.0);
    }

    [Fact]
    public async Task BuildMatrix_EmptySources_ReturnsEmptyMatrix()
    {
        var composite = new CompositeRateMatrixService([]);
        var matrix = await composite.BuildMatrixAsync("test");

        Assert.Empty(matrix.GetAllPairs());
    }

    [Fact]
    public async Task BuildMatrix_SingleSource_PassThrough()
    {
        var source = new FakeRateMatrixService(
            new ExchangeRate { Have = "X", Want = "Y", Rate = 5.0, Source = "s1" },
            new ExchangeRate { Have = "Y", Want = "X", Rate = 0.2, Source = "s1" });

        var composite = new CompositeRateMatrixService([source]);
        var matrix = await composite.BuildMatrixAsync("test");

        Assert.Equal(2, matrix.GetAllPairs().Count);
    }

    [Fact]
    public async Task BuildMatrix_MultiSourceEnablesArbitrageDetection()
    {

        var ninja = new FakeRateMatrixService(
            new ExchangeRate { Have = "A", Want = "B", Rate = 10.0, Source = "ninja" },
            new ExchangeRate { Have = "B", Want = "A", Rate = 0.1, Source = "ninja" },
            new ExchangeRate { Have = "B", Want = "C", Rate = 5.0, Source = "ninja" },
            new ExchangeRate { Have = "C", Want = "B", Rate = 0.2, Source = "ninja" },
            new ExchangeRate { Have = "C", Want = "A", Rate = 0.02, Source = "ninja" },
            new ExchangeRate { Have = "A", Want = "C", Rate = 50.0, Source = "ninja" });

        var trade = new FakeRateMatrixService(
            new ExchangeRate { Have = "C", Want = "A", Rate = 0.025, Source = "trade", Volume = 50 });

        var composite = new CompositeRateMatrixService([ninja, trade]);
        var matrix = await composite.BuildMatrixAsync("test");

        var caRates = matrix.GetAllRates("C", "A");
        Assert.Equal(2, caRates.Count);

        var best = matrix.GetRate("C", "A");
        Assert.Equal("trade", best!.Source);
    }

    private class FakeRateMatrixService : IRateMatrixService
    {
        private readonly ExchangeRate[] _rates;

        public FakeRateMatrixService(params ExchangeRate[] rates) => _rates = rates;

        public Task<ExchangeRateMatrix> BuildMatrixAsync(string league, CancellationToken ct = default)
        {
            var matrix = new ExchangeRateMatrix();
            foreach (var rate in _rates)
                matrix.Add(rate);
            return Task.FromResult(matrix);
        }
    }
}
