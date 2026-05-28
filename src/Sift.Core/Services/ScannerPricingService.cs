using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class ScannerPricingService : IScannerPricingService
{
    private readonly IClipboardMonitorService _clipboardMonitor;
    private readonly IPriceCheckService _priceCheckService;
    private readonly IOverlayWindowService _overlayWindow;
    private readonly IScannerSettingsProvider _settings;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _queueGate = new(1, 1);

    private readonly Dictionary<string, ScannerPriceResult> _results = new();
    private CancellationTokenSource? _pricingCts;
    private bool _isProcessing;
    private string? _currentlyPricingHash;

    public IReadOnlyDictionary<string, ScannerPriceResult> Results
    {
        get
        {
            lock (_sync)
            {
                return new Dictionary<string, ScannerPriceResult>(_results);
            }
        }
    }
    public string? CurrentlyPricingHash => _currentlyPricingHash;
    public bool IsProcessing => _isProcessing;
    public event Action? StateChanged;

    public ScannerPricingService(
        IClipboardMonitorService clipboardMonitor,
        IPriceCheckService priceCheckService,
        IOverlayWindowService overlayWindow,
        IScannerSettingsProvider settings)
    {
        _clipboardMonitor = clipboardMonitor;
        _priceCheckService = priceCheckService;
        _overlayWindow = overlayWindow;
        _settings = settings;
    }

    public async Task InitializeAsync()
    {
        await _settings.LoadAsync();
        _clipboardMonitor.ItemCaptured += OnItemCaptured;
    }

    public void OnItemCaptured()
    {
        if (_settings.AutoScan)
            _ = ProcessQueueAsync();
    }

    public void RemoveResult(string hash)
    {
        lock (_sync)
        {
            _results.Remove(hash);
        }
    }

    public void ClearResults()
    {
        _pricingCts?.Cancel();
        lock (_sync)
        {
            _results.Clear();
        }
        RaiseStateChanged();
    }

    public async Task ReloadSettingsAsync() => await _settings.LoadAsync();

    private async Task ProcessQueueAsync()
    {
        if (string.IsNullOrEmpty(_settings.League) || !await _queueGate.WaitAsync(0)) return;

        _isProcessing = true;
        var previous = _pricingCts;
        previous?.Cancel();
        previous?.Dispose();
        _pricingCts = new CancellationTokenSource();
        var ct = _pricingCts.Token;
        RaiseStateChanged();

        try
        {
            while (!ct.IsCancellationRequested)
            {
                Dictionary<string, ScannerPriceResult> resultsSnapshot;
                lock (_sync)
                {
                    resultsSnapshot = new Dictionary<string, ScannerPriceResult>(_results);
                }

                var next = _clipboardMonitor.CapturedItems
                    .FirstOrDefault(c => !resultsSnapshot.ContainsKey(c.RawTextHash));
                if (next is null) break;

                _currentlyPricingHash = next.RawTextHash;
                RaiseStateChanged();

                var result = await PriceItemAsync(next, ct);
                if (result is not null)
                {
                    lock (_sync)
                    {
                        _results[next.RawTextHash] = result;
                    }
                }

                _currentlyPricingHash = null;
                RaiseStateChanged();
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _isProcessing = false;
            _currentlyPricingHash = null;
            RaiseStateChanged();
            _queueGate.Release();
        }
    }

    private async Task<ScannerPriceResult?> PriceItemAsync(CapturedItem captured, CancellationToken ct)
    {
        try
        {
            var threshold = _settings.StatThreshold / 100.0;
            var currentThreshold = threshold;
            var thresholdLowered = false;
            PriceCheckResult? bestResult = null;
            PriceCheckContext? bestContext = null;
            const int maxRetries = 2;
            const double step = 0.30;
            const double minThreshold = 0.40;

            var context = await _priceCheckService.PrepareAsync(
                captured.RawText, _settings.League, 1.0, ct);
            if (context is null) return null;

            if (context.Estimate is not null)
            {
                var isSimple = captured.Item.Rarity is ItemRarity.Currency or ItemRarity.Gem or ItemRarity.DivinationCard;
                var isUnique = captured.Item.Rarity is ItemRarity.Unique;
                if (isSimple || (isUnique && (context.Estimate.ListingCount ?? 0) >= 5))
                {
                    var ninjaResult = BuildNinjaResult(captured, context.Estimate);
                    CheckValueAlert(captured, ninjaResult.ListingAmount, ninjaResult.ListingCurrency);
                    return ninjaResult;
                }
            }

            foreach (var mod in context.ModFilters)
            {
                if (_settings.ExcludedStatIds.Contains(mod.StatId))
                    mod.Enabled = false;
            }

            context.WeightedResistances = _settings.WeightedResistances;
            context.WeightedAttributes = _settings.WeightedAttributes;
            context.InstantBuyout = true;
            if (captured.Item.Rarity is ItemRarity.Normal or ItemRarity.Magic)
            {
                context.MatchRarity = _settings.MatchRarity;
                context.MatchBaseType = _settings.MatchBaseType;
            }

            var rawModValues = context.ModFilters.Select(f => f.Value).ToList();
            var rawArmour = context.ArmourMin;
            var rawEvasion = context.EvasionMin;
            var rawES = context.EnergyShieldMin;

            for (var attempt = 0; attempt <= maxRetries; attempt++)
            {
                for (var i = 0; i < context.ModFilters.Count; i++)
                {
                    if (rawModValues[i] is { } rawValue)
                        context.ModFilters[i].Value = Math.Floor(rawValue * currentThreshold);
                }
                if (rawArmour.HasValue) context.ArmourMin = (int)Math.Floor(rawArmour.Value * currentThreshold);
                if (rawEvasion.HasValue) context.EvasionMin = (int)Math.Floor(rawEvasion.Value * currentThreshold);
                if (rawES.HasValue) context.EnergyShieldMin = (int)Math.Floor(rawES.Value * currentThreshold);

                var result = await _priceCheckService.SearchAsync(context, RequestPriority.Low, ct);

                if (result.TotalResultCount > 0)
                {
                    bestResult = result;
                    bestContext = context;
                    break;
                }

                if (!_settings.AutoLowerThreshold || currentThreshold - step < minThreshold)
                {
                    bestResult = result;
                    bestContext = context;
                    break;
                }

                currentThreshold -= step;
                thresholdLowered = true;
            }

            if (bestResult is null || bestContext is null) return null;

            var firstListing = bestResult.Listings.FirstOrDefault();
            var chaosValue = bestResult.Estimate?.ChaosValue
                ?? firstListing?.Price.Amount ?? 0;
            var listingAmount = firstListing?.Price.Amount ?? chaosValue;
            var listingCurrency = firstListing?.Price.Currency ?? "chaos";

            CheckValueAlert(captured, listingAmount, listingCurrency);

            var notes = new List<string>();
            notes.Add($"{bestResult.TotalResultCount} results @ {(int)(currentThreshold * 100)}%");
            if (thresholdLowered)
                notes.Add($"lowered from {(int)(threshold * 100)}%");
            if (bestResult.Warnings.Count > 0)
                notes.AddRange(bestResult.Warnings);
            if (bestResult.Error is not null)
                notes.Add(bestResult.Error);

            return new ScannerPriceResult
            {
                Name = captured.Item.Name,
                TypeLine = captured.Item.TypeLine,
                Rarity = captured.Item.Rarity,
                Icon = firstListing?.IconUrl,
                ChaosValue = chaosValue,
                ListingAmount = listingAmount,
                ListingCurrency = listingCurrency,
                Confidence = bestResult.Confidence.ToString(),
                ThresholdLowered = thresholdLowered,
                LoweredThresholdPercent = thresholdLowered ? (int)(currentThreshold * 100) : null,
                SearchNote = string.Join(" · ", notes),
                TradeUrl = bestResult.TradeUrl,
                Context = bestContext
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new ScannerPriceResult
            {
                Name = captured.Item.Name,
                TypeLine = captured.Item.TypeLine,
                Rarity = captured.Item.Rarity,
                SearchNote = $"Error: {ex.Message}",
                Confidence = "Low"
            };
        }
    }

    private void CheckValueAlert(CapturedItem captured, double listingAmount, string listingCurrency)
    {
        var alertThreshold = listingCurrency switch
        {
            "chaos" => _settings.AlertChaos,
            "exalted" => _settings.AlertExalted,
            "divine" => _settings.AlertDivine,
            "annul" => _settings.AlertAnnul,
            _ => _settings.AlertChaos
        };
        if (listingAmount >= alertThreshold && alertThreshold > 0)
        {
            var name = captured.Item.Name != captured.Item.TypeLine
                ? captured.Item.Name : captured.Item.TypeLine;
            _overlayWindow.ShowValueAlert(name, captured.Item.Rarity, listingAmount, listingCurrency);
        }
    }

    private ScannerPriceResult BuildNinjaResult(CapturedItem captured, PriceEstimate estimate)
    {
        return new ScannerPriceResult
        {
            Name = captured.Item.Name,
            TypeLine = captured.Item.TypeLine,
            Rarity = captured.Item.Rarity,
            ChaosValue = estimate.ChaosValue,
            ListingAmount = estimate.ChaosValue,
            ListingCurrency = "chaos",
            Confidence = estimate.ListingCount >= 10 ? "High" : "Medium",
            SearchNote = $"poe.ninja estimate ({estimate.ListingCount ?? 0} listings)"
        };
    }

    private void RaiseStateChanged() => StateChanged?.Invoke();
}
