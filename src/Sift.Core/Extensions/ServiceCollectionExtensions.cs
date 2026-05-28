using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Core.Parsing;
using Sift.Core.Services;
using Sift.Core.Trading;

namespace Sift.Core.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSiftCore(this IServiceCollection services)
    {
        services.AddSingleton<IItemParser, ItemParser>();
        services.AddSingleton<ITradeQueryBuilder, TradeQueryBuilder>();
        services.AddSingleton<IOverlayStateService, OverlayStateService>();
        services.AddSingleton<IPriceCheckService, PriceCheckService>();
        services.AddSingleton<IStashScanStateService, StashScanStateService>();
        services.AddSingleton<IStashScannerService, StashScannerService>();
        services.AddSingleton<IRateMatrixService, PoeNinjaRateMatrixService>();
        services.AddSingleton<IArbitrageDetector, ArbitrageDetector>();
        services.AddSingleton<ICurrencyArbitrageScanner, CurrencyArbitrageScanner>();
        services.AddSingleton<ISpreadEstimator, SpreadEstimator>();
        services.AddSingleton<ITrendAdvisor, TrendAdvisor>();
        services.AddSingleton<ICurrencyMarketPulseService, CurrencyMarketPulseService>();
        services.AddSingleton<ICurrencyValueService, CurrencyValueService>();
        services.AddSingleton<ICurrencyExchangeStrategyService, CurrencyExchangeStrategyService>();
        services.AddSingleton<ICraftingEngine, CraftingEngine>();
        services.AddSingleton<ICraftingRecipePlanner, CraftingRecipePlanner>();
        services.AddSingleton<ICraftingItemAnalyzer, CraftingItemAnalyzer>();
        services.AddSingleton<IScannerPricingService, ScannerPricingService>();
        services.AddSingleton<IXpTrackingService, XpTrackingService>();
        services.AddSingleton<IGameLogWatcher, GameLogWatcher>();

        return services;
    }
}
