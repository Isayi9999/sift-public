using System.Net;
using System.Text;
using Sift.API.GggApi;
using Xunit;

namespace Sift.API.Tests;

public class GggStatDataServiceTests
{
    [Fact]
    public async Task InitializeAsync_LoadsStats()
    {
        var json = """
            {
                "result": [
                    {
                        "label": "Explicit",
                        "entries": [
                            { "id": "explicit.stat_life", "text": "+# to maximum Life", "type": "explicit" },
                            { "id": "explicit.stat_fire_res", "text": "#% to Fire Resistance", "type": "explicit" }
                        ]
                    }
                ]
            }
            """;

        var service = CreateService(json);
        await service.InitializeAsync();

        var result = service.ResolveModText("+45 to maximum Life");

        Assert.NotNull(result);
        Assert.Equal("explicit.stat_life", result.StatId);
        Assert.Equal("+45 to maximum Life", result.ModText);
        Assert.Equal(45, result.Value);
    }

    [Fact]
    public async Task ResolveModText_StripsMutatedSuffix()
    {
        var json = """
            {
                "result": [
                    {
                        "label": "Explicit",
                        "entries": [
                            { "id": "explicit.stat_poison_magnitude", "text": "#% increased Magnitude of Poison you inflict", "type": "explicit" }
                        ]
                    }
                ]
            }
            """;

        var service = CreateService(json);
        await service.InitializeAsync();

        var result = service.ResolveModText("10% increased Magnitude of Poison you inflict (mutated)");

        Assert.NotNull(result);
        Assert.Equal("explicit.stat_poison_magnitude", result.StatId);
        Assert.Equal("10% increased Magnitude of Poison you inflict (mutated)", result.ModText);
        Assert.Equal(10, result.Value);
    }

    [Fact]
    public async Task ResolveModText_PluralCharmSlotsImplicit_PrefersImplicitTradeStat()
    {
        var json = """
            {
                "result": [
                    {
                        "label": "Explicit",
                        "entries": [
                            { "id": "explicit.stat_1416292992", "text": "Has # Charm Slot", "type": "explicit" },
                            { "id": "implicit.stat_1416292992", "text": "Has # Charm Slot", "type": "implicit" }
                        ]
                    }
                ]
            }
            """;

        var service = CreateService(json);
        await service.InitializeAsync();

        var result = service.ResolveModText("Has 2 Charm Slots (implicit)");

        Assert.NotNull(result);
        Assert.Equal("implicit.stat_1416292992", result.StatId);
        Assert.Equal(2, result.Value);
    }

    [Fact]
    public async Task ResolveModText_RuneSuffix_PrefersRuneTradeStat()
    {
        var json = """
            {
                "result": [
                    {
                        "label": "Explicit",
                        "entries": [
                            { "id": "explicit.stat_attack_speed", "text": "#% increased Attack Speed", "type": "explicit" },
                            { "id": "rune.stat_attack_speed", "text": "#% increased Attack Speed", "type": "augment" }
                        ]
                    }
                ]
            }
            """;

        var service = CreateService(json);
        await service.InitializeAsync();

        var result = service.ResolveModText("8% increased Attack Speed (rune)");

        Assert.NotNull(result);
        Assert.Equal("rune.stat_attack_speed", result.StatId);
        Assert.Equal(8, result.Value);
    }

    [Theory]
    [InlineData("Adds 4(1-8) to 130(128-162) Lightning Damage", "explicit.stat_lightning_damage", 4)]
    [InlineData("+25(25-27) to Strength", "explicit.stat_strength", 25)]
    [InlineData("Leeches 7.39(7-7.9)% of Physical Damage as Mana", "explicit.stat_mana_leech", 7.39)]
    public async Task ResolveModText_InlineCopiedRollRanges_MatchesTradeStats(
        string modText,
        string expectedStatId,
        double expectedValue)
    {
        var service = CreateService(InlineRangeTradeStatsJson);
        await service.InitializeAsync();

        var result = service.ResolveModText(modText);

        Assert.NotNull(result);
        Assert.Equal(expectedStatId, result.StatId);
        Assert.NotNull(result.Value);
        Assert.Equal(expectedValue, result.Value.Value, 2);
    }

    [Fact]
    public async Task ResolveModText_DesecratedSuffixAfterInlineRollRange_PrefersDesecratedTradeStat()
    {
        var service = CreateService(InlineRangeTradeStatsJson);
        await service.InitializeAsync();

        var result = service.ResolveModText("117(101-121)% increased Grenade Damage (desecrated)");

        Assert.NotNull(result);
        Assert.Equal("desecrated.stat_grenade_damage", result.StatId);
        Assert.Equal(117, result.Value);
    }

    [Fact]
    public async Task ResolveModText_NoMatch_ReturnsNull()
    {
        var json = """
            {
                "result": [
                    {
                        "label": "Explicit",
                        "entries": [
                            { "id": "explicit.stat_life", "text": "+# to maximum Life", "type": "explicit" }
                        ]
                    }
                ]
            }
            """;

        var service = CreateService(json);
        await service.InitializeAsync();

        var result = service.ResolveModText("some random text");

        Assert.Null(result);
    }

    [Fact]
    public void ResolveModText_BeforeInit_ReturnsNull()
    {
        var service = CreateService("{}");

        var result = service.ResolveModText("+45 to maximum Life");

        Assert.Null(result);
    }

    [Fact]
    public async Task InitializeAsync_CalledTwice_OnlyFetchesOnce()
    {
        var json = """
            {
                "result": [
                    {
                        "label": "Explicit",
                        "entries": [
                            { "id": "explicit.stat_life", "text": "+# to maximum Life", "type": "explicit" }
                        ]
                    }
                ]
            }
            """;

        var handler = new CountingHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };
        var service = new GggStatDataService(new MockHttpClientFactory(httpClient));

        await service.InitializeAsync();
        await service.InitializeAsync();

        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task ResolveModTemplate_SimpleRange_MatchesTradeStatId()
    {
        var service = CreateService(TradeStatsJson);
        await service.InitializeAsync();

        var result = service.ResolveModTemplate("+(10-19) to maximum Life");
        Assert.Equal("explicit.stat_life", result);
    }

    [Fact]
    public async Task ResolveModTemplate_BracketPipe_StripsMarkup()
    {
        var service = CreateService(TradeStatsJson);
        await service.InitializeAsync();

        var result = service.ResolveModTemplate("+(6-10)% to [Resistances|Fire Resistance]");
        Assert.Equal("explicit.stat_fire_res", result);
    }

    [Fact]
    public async Task ResolveModTemplate_SimpleBracket_StripsMarkup()
    {
        var service = CreateService(TradeStatsJson);
        await service.InitializeAsync();

        var result = service.ResolveModTemplate("(25-34)% increased [Spell] Damage");
        Assert.Equal("explicit.stat_spell_dmg", result);
    }

    [Fact]
    public async Task ResolveModTemplate_MultiLine_ResolvesFirstLine()
    {
        var service = CreateService(TradeStatsJson);
        await service.InitializeAsync();

        var result = service.ResolveModTemplate("+(8-14) to [Armour|Armour]\n+(6-9) to [Evasion] Rating");
        Assert.Equal("explicit.stat_armour", result);
    }

    [Fact]
    public async Task ResolveModTemplate_NoMatch_ReturnsNull()
    {
        var service = CreateService(TradeStatsJson);
        await service.InitializeAsync();

        var result = service.ResolveModTemplate("something completely unknown");
        Assert.Null(result);
    }

    private const string TradeStatsJson = """
        {
            "result": [
                {
                    "label": "Explicit",
                    "entries": [
                        { "id": "explicit.stat_life", "text": "+# to maximum Life", "type": "explicit" },
                        { "id": "explicit.stat_fire_res", "text": "+#% to Fire Resistance", "type": "explicit" },
                        { "id": "explicit.stat_spell_dmg", "text": "#% increased Spell Damage", "type": "explicit" },
                        { "id": "explicit.stat_armour", "text": "+# to Armour", "type": "explicit" },
                        { "id": "explicit.stat_evasion", "text": "+# to Evasion Rating", "type": "explicit" }
                    ]
                }
            ]
        }
        """;

    private const string InlineRangeTradeStatsJson = """
        {
            "result": [
                {
                    "label": "Explicit",
                    "entries": [
                        { "id": "explicit.stat_lightning_damage", "text": "Adds # to # Lightning Damage", "type": "explicit" },
                        { "id": "explicit.stat_strength", "text": "+# to Strength", "type": "explicit" },
                        { "id": "explicit.stat_mana_leech", "text": "Leeches #% of Physical Damage as Mana", "type": "explicit" },
                        { "id": "explicit.stat_grenade_damage", "text": "#% increased Grenade Damage", "type": "explicit" },
                        { "id": "desecrated.stat_grenade_damage", "text": "#% increased Grenade Damage", "type": "explicit" }
                    ]
                }
            ]
        }
        """;

    private static GggStatDataService CreateService(string json)
    {
        var handler = new MockHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://www.pathofexile.com/") };
        return new GggStatDataService(new MockHttpClientFactory(httpClient));
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        public MockHttpMessageHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_response);
    }

    private class CountingHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage _response;
        public int CallCount { get; private set; }

        public CountingHttpMessageHandler(HttpResponseMessage response) => _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(_response);
        }
    }

    private class MockHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public MockHttpClientFactory(HttpClient client) => _client = client;
        public HttpClient CreateClient(string name) => _client;
    }
}
