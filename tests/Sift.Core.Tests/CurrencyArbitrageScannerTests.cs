using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class CurrencyArbitrageScannerTests
{
    [Fact]
    public async Task ScanAsync_FindsTriangularRoute_WhenCrossQuoteBeatsBaseline()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry
                {
                    Name = "Divine Orb",
                    ChaosValue = 32.0,
                    PrimaryValue = 1.0,
                    PrimaryCurrency = "divine",
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                }
            ],
            [PricingCategory.Runes] =
            [
                new CachedPriceEntry
                {
                    Name = "Test Rune",
                    ChaosValue = 16.0,
                    DetailsId = "test-rune",
                    PrimaryValue = 0.5,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 50.0
                }
            ]
        });
        var provider = new FakeQuoteProvider(("test-rune", new CurrencyArbitrageQuote
        {
            DivinePerItem = 0.5,
            ExaltedPerItem = 100.0,
            DivineVolume = 50.0,
            ExaltedVolume = 40.0
        }));

        var scanner = new CurrencyArbitrageScanner(cache, provider);
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            MinProfitPercent = 15.0,
            MinVolume = 1.0
        });

        var opportunity = Assert.Single(snapshot.Opportunities);
        Assert.Equal("Test Rune", opportunity.ItemName);
        Assert.Equal("exalted", opportunity.RouteKind);
        Assert.Equal(200.0, opportunity.ImpliedOtherPerDivine, precision: 6);
        Assert.Equal(25.0, opportunity.ProfitPercent, precision: 6);
        Assert.Equal(0.05, opportunity.FillRatio, precision: 6);
        Assert.Equal(24700.0, opportunity.EstimatedGoldCost, precision: 6);
        Assert.Equal(1.012146, opportunity.DivinePer100KGold, precision: 5);
        Assert.Contains("buy 2 Test Rune", opportunity.Playbook);
    }

    [Fact]
    public async Task ScanAsync_FiltersRoute_WhenStarterTradeConsumesTooMuchVolume()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry
                {
                    Name = "Divine Orb",
                    ChaosValue = 32.0,
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                }
            ],
            [PricingCategory.Runes] =
            [
                new CachedPriceEntry
                {
                    Name = "Thin Rune",
                    ChaosValue = 16.0,
                    DetailsId = "thin-rune",
                    PrimaryValue = 0.5,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 1.0
                }
            ]
        });
        var provider = new FakeQuoteProvider(("thin-rune", new CurrencyArbitrageQuote
        {
            DivinePerItem = 0.5,
            ExaltedPerItem = 100.0,
            DivineVolume = 1.0,
            ExaltedVolume = 1.0
        }));

        var scanner = new CurrencyArbitrageScanner(cache, provider);
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            MinProfitPercent = 1.0,
            MinVolume = 0.0
        });

        Assert.Empty(snapshot.Opportunities);
    }

    [Fact]
    public async Task ScanAsync_DoesNotGenerateReverseRoute_WhenForwardRouteIsUnprofitable()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry
                {
                    Name = "Divine Orb",
                    ChaosValue = 32.0,
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                },
                new CachedPriceEntry
                {
                    Name = "Blacksmith's Whetstone",
                    ChaosValue = 1.6,
                    DetailsId = "blacksmiths-whetstone",
                    PrimaryValue = 0.05,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 80.0
                }
            ]
        });
        var provider = new FakeQuoteProvider(("blacksmiths-whetstone", new CurrencyArbitrageQuote
        {
            DivinePerItem = 0.05,
            ExaltedPerItem = 5.0,
            DivineVolume = 80.0,
            ExaltedVolume = 30.0
        }));

        var scanner = new CurrencyArbitrageScanner(cache, provider);
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            StartingCurrency = "Exalted Orb",
            TargetCurrency = "Divine Orb",
            MinProfitPercent = 15.0,
            MinVolume = 1.0
        });

        Assert.Empty(snapshot.Opportunities);
    }

    [Fact]
    public async Task ScanAsync_FiltersStaleReverseShape_WhenForwardRouteIsUnprofitable()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry
                {
                    Name = "Divine Orb",
                    ChaosValue = 30.23,
                    ExaltedPerDivine = 163.1,
                    ChaosPerDivine = 30.23
                }
            ],
            [PricingCategory.UncutGems] =
            [
                new CachedPriceEntry
                {
                    Name = "Uncut Support Gem (Level 5)",
                    ChaosValue = 45.345,
                    DetailsId = "uncut-support-gem-level-5",
                    PrimaryValue = 1.5,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 2122.0
                }
            ]
        });
        var provider = new FakeQuoteProvider(("uncut-support-gem-level-5", new CurrencyArbitrageQuote
        {
            DivinePerItem = 1.5,
            ExaltedPerItem = 120.4,
            DivineVolume = 2122.0,
            ExaltedVolume = 216.9
        }));

        var scanner = new CurrencyArbitrageScanner(cache, provider);
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            StartingCurrency = "Exalted Orb",
            TargetCurrency = "Chaos Orb",
            MinProfitPercent = 15.0,
            MinVolume = 1.0
        });

        Assert.Empty(snapshot.Opportunities);
    }

    [Fact]
    public async Task ScanAsync_ProjectsProfitIntoSelectedTargetCurrency()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry
                {
                    Name = "Divine Orb",
                    ChaosValue = 32.0,
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                },
                new CachedPriceEntry
                {
                    Name = "Exalted Orb",
                    ChaosValue = 0.2,
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                },
                new CachedPriceEntry
                {
                    Name = "Orb of Annulment",
                    ChaosValue = 8.0,
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                },
                new CachedPriceEntry
                {
                    Name = "Blacksmith's Whetstone",
                    ChaosValue = 1.6,
                    DetailsId = "blacksmiths-whetstone",
                    PrimaryValue = 0.05,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 80.0
                }
            ]
        });
        var provider = new FakeQuoteProvider(("blacksmiths-whetstone", new CurrencyArbitrageQuote
        {
            DivinePerItem = 0.05,
            ExaltedPerItem = 10.0,
            DivineVolume = 150.0,
            ExaltedVolume = 150.0
        }));

        var scanner = new CurrencyArbitrageScanner(cache, provider);
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            StartingCurrency = "Exalted Orb",
            TargetCurrency = "annulments",
            MinProfitPercent = 15.0,
            MinVolume = 1.0
        });

        var opportunity = Assert.Single(snapshot.Opportunities);
        Assert.Equal("Orb of Annulment", snapshot.TargetCurrency);
        Assert.Equal("Ex -> Div -> Item -> Ex -> Annul", opportunity.RouteLabel);
        Assert.Equal("Orb of Annulment", opportunity.TargetCurrencyName);
        Assert.Equal(5.0, opportunity.EndingAmount, precision: 6);
        Assert.Equal(1.0, opportunity.ProfitAmount, precision: 6);
        Assert.Contains("160 ex -> 1.00 div", opportunity.Playbook);
        Assert.Contains("convert to 5.00 annul", opportunity.Playbook);
    }

    [Fact]
    public async Task ScanAsync_FiltersRoute_WhenEstimatedGoldExceedsLimit()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry
                {
                    Name = "Divine Orb",
                    ChaosValue = 32.0,
                    PrimaryValue = 1.0,
                    PrimaryCurrency = "divine",
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                }
            ],
            [PricingCategory.Runes] =
            [
                new CachedPriceEntry
                {
                    Name = "Test Rune",
                    ChaosValue = 16.0,
                    DetailsId = "test-rune",
                    PrimaryValue = 0.5,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 50.0
                }
            ]
        });
        var provider = new FakeQuoteProvider(("test-rune", new CurrencyArbitrageQuote
        {
            DivinePerItem = 0.5,
            ExaltedPerItem = 100.0,
            DivineVolume = 50.0,
            ExaltedVolume = 40.0
        }));

        var scanner = new CurrencyArbitrageScanner(cache, provider);
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            MinProfitPercent = 15.0,
            MinVolume = 1.0,
            MaxGoldCost = 10_000.0
        });

        Assert.Empty(snapshot.Opportunities);
    }

    [Fact]
    public async Task ScanAsync_FiltersRoute_WhenQuoteLegMovedTooMuch()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Currency] =
            [
                new CachedPriceEntry
                {
                    Name = "Divine Orb",
                    ChaosValue = 32.0,
                    PrimaryValue = 1.0,
                    PrimaryCurrency = "divine",
                    ExaltedPerDivine = 160.0,
                    ChaosPerDivine = 32.0
                },
                new CachedPriceEntry
                {
                    Name = "Perfect Exalted Orb",
                    ChaosValue = 10.8,
                    DetailsId = "perfect-exalted-orb",
                    PrimaryValue = 0.3368,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 3864.0
                }
            ]
        });
        var provider = new FakeQuoteProvider(("perfect-exalted-orb", new CurrencyArbitrageQuote
        {
            DivinePerItem = 0.3368,
            ExaltedPerItem = 109.3,
            DivineVolume = 3864.0,
            ExaltedVolume = 28.48,
            ExaltedChangePercent = 95.4
        }));

        var scanner = new CurrencyArbitrageScanner(cache, provider);
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            MinProfitPercent = 15.0,
            MinVolume = 10.0,
            MaxQuoteChangePercent = 35.0
        });

        Assert.Empty(snapshot.Opportunities);
    }

    [Fact]
    public async Task ScanAsync_FindsProfitableThreeToOneRecipe()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Runes] =
            [
                new CachedPriceEntry
                {
                    Name = "Lesser Body Rune",
                    ChaosValue = 16.0,
                    PrimaryValue = 0.5,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 20.0
                },
                new CachedPriceEntry
                {
                    Name = "Body Rune",
                    ChaosValue = 64.0,
                    PrimaryValue = 2.0,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 10.0
                }
            ]
        });

        var scanner = new CurrencyArbitrageScanner(cache, new FakeQuoteProvider());
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            MinProfitPercent = 15.0
        });

        var recipe = Assert.Single(snapshot.Recipes);
        Assert.Equal("Lesser Body Rune", recipe.LowerTierName);
        Assert.Equal("Body Rune", recipe.HigherTierName);
        Assert.Equal(0.5, recipe.ProfitDivine, precision: 6);
        Assert.Equal(33.333333, recipe.ProfitPercent, precision: 5);
    }

    [Fact]
    public async Task ScanAsync_FiltersRecipeOutlier_WhenEdgeExceedsActionableCap()
    {
        var cache = new FakeCache(new Dictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>>
        {
            [PricingCategory.Runes] =
            [
                new CachedPriceEntry
                {
                    Name = "Lesser Iron Rune",
                    ChaosValue = 5.08,
                    PrimaryValue = 0.1681,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 1.26
                },
                new CachedPriceEntry
                {
                    Name = "Iron Rune",
                    ChaosValue = 227.6,
                    PrimaryValue = 7.53,
                    PrimaryCurrency = "divine",
                    VolumePrimaryValue = 47.67
                }
            ]
        });

        var scanner = new CurrencyArbitrageScanner(cache, new FakeQuoteProvider());
        var snapshot = await scanner.ScanAsync("test", new CurrencyArbitrageOptions
        {
            MinProfitPercent = 15.0,
            MaxRecipeProfitPercent = 75.0
        });

        Assert.Empty(snapshot.Recipes);
    }

    private sealed class FakeCache : IPricingCacheRepository
    {
        private readonly IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> _entries;

        public FakeCache(IReadOnlyDictionary<PricingCategory, IReadOnlyList<CachedPriceEntry>> entries)
        {
            _entries = entries;
        }

        public Task<IReadOnlyList<CachedPriceEntry>> GetEntriesAsync(
            string league,
            PricingCategory category,
            CancellationToken ct = default) =>
            Task.FromResult(_entries.GetValueOrDefault(category) ?? []);

        public Task SaveEntriesAsync(
            string league,
            PricingCategory category,
            IReadOnlyList<CachedPriceEntry> entries,
            CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<DateTimeOffset?> GetLastFetchTimeAsync(
            string league,
            PricingCategory category,
            CancellationToken ct = default) =>
            Task.FromResult<DateTimeOffset?>(null);
    }

    private sealed class FakeQuoteProvider : ICurrencyArbitrageQuoteProvider
    {
        private readonly IReadOnlyDictionary<string, CurrencyArbitrageQuote> _quotes;

        public FakeQuoteProvider(params (string DetailsId, CurrencyArbitrageQuote Quote)[] quotes)
        {
            _quotes = quotes.ToDictionary(q => q.DetailsId, q => q.Quote, StringComparer.OrdinalIgnoreCase);
        }

        public Task<CurrencyArbitrageQuote?> GetQuoteAsync(
            string league,
            PricingCategory category,
            CachedPriceEntry entry,
            CancellationToken ct = default) =>
            Task.FromResult(
                entry.DetailsId is not null && _quotes.TryGetValue(entry.DetailsId, out var quote)
                    ? quote
                    : null);
    }
}
