using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public record TradeSearchResponse(string QueryId, IReadOnlyList<string> ResultIds, int Total);

public interface ITradeApiClient
{
    Task<TradeSearchResponse> SearchAsync(TradeQuery query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TradeListing>> FetchListingsAsync(string queryId, IReadOnlyList<string> resultIds, CancellationToken cancellationToken = default);
}
