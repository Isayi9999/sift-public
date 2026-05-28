using Microsoft.Extensions.DependencyInjection;
using Sift.API.CraftingData;
using Sift.API.GggApi;
using Sift.API.PricingData;
using Sift.Core.Interfaces;

namespace Sift.API.Extensions;

public static class ServiceCollectionExtensions
{
    private const string UserAgent = "Sift/1.1.2";

    public static IServiceCollection AddSiftApi(this IServiceCollection services)
    {
        services.AddSingleton<GggRateLimiter>();
        services.AddSingleton<IGggRateLimiter>(sp => sp.GetRequiredService<GggRateLimiter>());
        services.AddTransient<RateLimitHandler>();

        services.AddHttpClient("GggApi", client =>
        {
            client.BaseAddress = new Uri("https://www.pathofexile.com/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        })
        .AddHttpMessageHandler<RateLimitHandler>();

        services.AddHttpClient("GggCharacterApi", client =>
        {
            client.BaseAddress = new Uri("https://api.pathofexile.com/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        })
        .AddHttpMessageHandler<RateLimitHandler>();

        services.AddHttpClient("RePoE", client =>
        {
            client.BaseAddress = new Uri("https://repoe-fork.github.io/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        });

        services.AddHttpClient("PoeNinja", client =>
        {
            client.BaseAddress = new Uri("https://poe.ninja/poe2/api/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        });

        services.AddSingleton<ILeagueService, GggLeagueService>();
        services.AddSingleton<IStatDataService, GggStatDataService>();
        services.AddSingleton<IBaseItemDataService, BaseItemDataService>();
        services.AddSingleton<ITradeApiClient, GggTradeApiClient>();
        services.AddSingleton<PoeNinjaClient>();
        services.AddSingleton<ICurrencyArbitrageQuoteProvider, PoeNinjaCurrencyArbitrageQuoteProvider>();
        services.AddSingleton<IPricingDataService, PricingDataService>();
        services.AddSingleton<IOAuthService, GggOAuthService>();
        services.AddSingleton<IStashApiClient, GggStashApiClient>();
        services.AddSingleton<ICharacterApiClient, GggCharacterApiClient>();

        services.AddHttpClient("PoePrices", client =>
        {
            client.BaseAddress = new Uri("https://www.poeprices.info/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        });
        services.AddSingleton<IPoePricesClient, PoePricesClient>();
        services.AddSingleton<CraftOfExileWeightProvider>();
        services.AddSingleton<ICraftingDataService, CraftingDataService>();

        return services;
    }
}
