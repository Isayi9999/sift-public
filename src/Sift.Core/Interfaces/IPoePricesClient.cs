namespace Sift.Core.Interfaces;

public record PoePriceEstimate(
    double Min,
    double Max,
    string Currency,
    double Confidence);

public interface IPoePricesClient
{
    Task<PoePriceEstimate?> GetPriceAsync(string league, string itemText, CancellationToken cancellationToken = default);
}
