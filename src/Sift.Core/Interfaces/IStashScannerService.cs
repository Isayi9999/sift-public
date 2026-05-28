namespace Sift.Core.Interfaces;

public interface IStashScannerService
{
    Task ScanAsync(string league, double minValueThreshold, CancellationToken cancellationToken = default);
    Task RecheckItemAsync(string league, ValuableStashItem item, CancellationToken cancellationToken = default);
}
