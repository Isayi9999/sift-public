using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class OverlayStateServiceTests
{
    [Fact]
    public void ClearPriceCheckResult_KeepsCurrentContextVisible()
    {
        var service = new OverlayStateService();
        var context = new PriceCheckContext
        {
            League = "Standard",
            Item = new ParsedItem
            {
                Name = "Mystic Talons",
                TypeLine = "Nettle Talisman",
                Rarity = ItemRarity.Unique
            }
        };
        var eventCount = 0;
        service.StateChanged += () => eventCount++;

        service.ShowFilters(context);
        service.ShowPriceCheck(new PriceCheckResult { TotalResultCount = 10 });

        service.ClearPriceCheckResult();

        Assert.True(service.IsVisible);
        Assert.Same(context, service.CurrentContext);
        Assert.Null(service.CurrentResult);
        Assert.Equal(3, eventCount);
    }
}
