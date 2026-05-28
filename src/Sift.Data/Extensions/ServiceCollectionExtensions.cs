using System.Runtime.Versioning;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;
using Sift.Data.Repositories;
using Sift.Data.Security;
using Sift.Data.Services;

namespace Sift.Data.Extensions;

[SupportedOSPlatform("windows")]
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSiftData(this IServiceCollection services, string dataDirectory)
    {
        var dbPath = Path.Combine(dataDirectory, "sift.db");
        var connectionString = $"Data Source={dbPath}";

        services.AddDbContext<SiftDbContext>(options =>
            options.UseSqlite(connectionString));

        services.AddDbContextFactory<SiftDbContext>(options =>
            options.UseSqlite(connectionString), ServiceLifetime.Singleton);

        services.AddSingleton<IPricingCacheRepository, PricingCacheRepository>();
        services.AddSingleton<IStashScanRepository, StashScanRepository>();
        services.AddSingleton<ICraftingDataRepository, CraftingDataRepository>();
        services.AddSingleton<IOAuthTokenStorage>(new DpapiOAuthTokenStorage(dataDirectory));
        services.AddSingleton<ISessionCookieStorage>(new DpapiSessionCookieStorage(dataDirectory));
        services.AddSingleton<ICurrencyDisplayService, CurrencyDisplayService>();
        services.AddSingleton<IScannerSettingsProvider, ScannerSettingsProvider>();
        services.AddSingleton<IXpTrackingRepository, XpTrackingRepository>();
        services.AddSingleton<IMemoryReaderSettingsService, MemoryReaderSettingsService>();

        return services;
    }
}
