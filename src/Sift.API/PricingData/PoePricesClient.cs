using System.Net.Http.Json;
using Sift.API.Models;
using Sift.Core.Interfaces;

namespace Sift.API.PricingData;

public class PoePricesClient : IPoePricesClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SemaphoreSlim _rateLimiter = new(1, 1);
    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(6);

    public PoePricesClient(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public async Task<PoePriceEstimate?> GetPriceAsync(string league, string itemText, CancellationToken cancellationToken = default)
    {
        await _rateLimiter.WaitAsync(cancellationToken);
        try
        {
            var elapsed = DateTimeOffset.UtcNow - _lastRequest;
            if (elapsed < MinInterval)
                await Task.Delay(MinInterval - elapsed, cancellationToken);

            var client = _httpClientFactory.CreateClient("PoePrices");
            var encodedItem = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(itemText));
            var encodedLeague = Uri.EscapeDataString(league);

            var response = await client.GetAsync($"api?l={encodedLeague}&i={encodedItem}", cancellationToken);
            _lastRequest = DateTimeOffset.UtcNow;

            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<PoePricesResponse>(cancellationToken);
            if (result is null || result.Error != 0)
                return null;

            return new PoePriceEstimate(
                result.Min,
                result.Max,
                result.Currency,
                result.PredConfidenceScore);
        }
        finally
        {
            _rateLimiter.Release();
        }
    }
}
