using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IPriceCheckService
{
    Task<PriceCheckContext?> PrepareAsync(string clipboardText, string league, double statThreshold = 0.9, CancellationToken cancellationToken = default);
    Task<PriceCheckResult> SearchAsync(PriceCheckContext context, RequestPriority priority = RequestPriority.High, CancellationToken cancellationToken = default);
}
