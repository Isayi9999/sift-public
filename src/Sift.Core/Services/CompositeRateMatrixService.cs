using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class CompositeRateMatrixService : IRateMatrixService
{
    private readonly IReadOnlyList<IRateMatrixService> _sources;

    public CompositeRateMatrixService(IEnumerable<IRateMatrixService> sources)
    {
        _sources = sources.ToList();
    }

    public async Task<ExchangeRateMatrix> BuildMatrixAsync(string league, CancellationToken ct = default)
    {
        var composite = new ExchangeRateMatrix();

        foreach (var source in _sources)
        {
            var matrix = await source.BuildMatrixAsync(league, ct);
            foreach (var rate in matrix.AllRates)
                composite.Add(rate);
        }

        return composite;
    }
}
