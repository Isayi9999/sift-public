using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ITradeQueryBuilder
{
    TradeQuery Build(PriceCheckContext context, IReadOnlyList<StatFilter> statFilters);
}
