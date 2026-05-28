namespace Sift.Core.Interfaces;

public interface ICurrencyValueService
{
    Task<IReadOnlyDictionary<string, double>> GetChaosValuesAsync(string league, CancellationToken ct = default);
}
