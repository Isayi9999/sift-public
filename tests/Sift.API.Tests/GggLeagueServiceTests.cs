using System.Net;
using System.Text;
using Sift.API.GggApi;
using Sift.Core.Models;
using Xunit;

namespace Sift.API.Tests;

public class GggLeagueServiceTests
{
    [Fact]
    public async Task GetLeaguesAsync_ParsesResponse()
    {
        var json = """
        {
            "result": [
                {"id": "Fate of the Vaal", "realm": "poe2", "text": "Fate of the Vaal"},
                {"id": "HC Fate of the Vaal", "realm": "poe2", "text": "HC Fate of the Vaal"},
                {"id": "Standard", "realm": "poe2", "text": "Standard"},
                {"id": "Hardcore", "realm": "poe2", "text": "Hardcore"}
            ]
        }
        """;

        var factory = CreateMockFactory(json);
        var service = new GggLeagueService(factory);

        var leagues = await service.GetLeaguesAsync();

        Assert.Equal(4, leagues.Count);
        Assert.Equal("Fate of the Vaal", leagues[0].Id);
        Assert.Equal(LeagueCategory.Challenge, leagues[0].Category);
        Assert.Equal("Standard", leagues[2].Id);
        Assert.Equal(LeagueCategory.Standard, leagues[2].Category);
    }

    [Fact]
    public async Task GetLeaguesAsync_FiltersNonPoe2Realms()
    {
        var json = """
        {
            "result": [
                {"id": "Keepers", "realm": "pc", "text": "Keepers"},
                {"id": "Standard", "realm": "poe2", "text": "Standard"}
            ]
        }
        """;

        var factory = CreateMockFactory(json);
        var service = new GggLeagueService(factory);

        var leagues = await service.GetLeaguesAsync();

        Assert.Single(leagues);
        Assert.Equal("Standard", leagues[0].Id);
    }

    [Fact]
    public async Task GetLeaguesAsync_EmptyResponse_ReturnsEmpty()
    {
        var factory = CreateMockFactory("""{"result": []}""");
        var service = new GggLeagueService(factory);

        var leagues = await service.GetLeaguesAsync();

        Assert.Empty(leagues);
    }

    private static IHttpClientFactory CreateMockFactory(string json)
    {
        var handler = new MockHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        return new MockHttpClientFactory(
            new HttpClient(handler) { BaseAddress = new Uri("https://example.com/") });
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;

        public MockHttpMessageHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_response);
    }

    private class MockHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;

        public MockHttpClientFactory(HttpClient client) => _client = client;

        public HttpClient CreateClient(string name) => _client;
    }
}
