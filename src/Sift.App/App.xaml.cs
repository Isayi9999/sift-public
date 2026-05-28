using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Sift.App.Services;
using Sift.App.Tray;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Data;

namespace Sift.App;

public class App : Application
{
    private static readonly bool MapCompletionUiEnabled = false;

    private readonly ServiceProvider _serviceProvider;
    private TrayIconManager? _trayIconManager;
    private ViewManager _viewManager = null!;
    private GlobalHotkeyService? _hotkeyService;
    private CancellationTokenSource? _priceCheckCts;
    private CancellationTokenSource? _updateCts;
    private UpdateService? _updateService;
    private IXpTrackingService? _xpTrackingService;

    public App(ServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            _viewManager = _serviceProvider.GetRequiredService<ViewManager>();
            _trayIconManager = new TrayIconManager(_viewManager, this);
            _trayIconManager.Initialize();

            _xpTrackingService = _serviceProvider.GetRequiredService<IXpTrackingService>();
            _xpTrackingService.ActivityOccurred += OnXpActivityOccurred;

            _hotkeyService = _serviceProvider.GetRequiredService<GlobalHotkeyService>();
            _hotkeyService.Initialize();

            var startupSettings = await GetSettingsAsync(
                "PriceCheckHotkey",
                "SettingsHotkey",
                "ScannerHotkey",
                "ScannerAutoScan",
                "SelectedLeague",
                "XpTracker.LastCharacter",
                "XpTracker.AutoStart",
                MemoryReaderSettingKeys.Enabled,
                MemoryReaderSettingKeys.RiskAcknowledgedAt);

            var hotkeyService = new HotkeyService(_hotkeyService, OnPriceCheckHotkey,
                () => _viewManager.ShowSettings(),
                () => Dispatcher.BeginInvoke(OnScannerCaptureHotkey));
            var savedKey = startupSettings.GetValueOrDefault("PriceCheckHotkey") ?? "F2";
            hotkeyService.SetPriceCheckHotkey(savedKey);
            var savedSettingsKey = startupSettings.GetValueOrDefault("SettingsHotkey") ?? "F12";
            hotkeyService.SetSettingsHotkey(savedSettingsKey);
            var savedScannerKey = startupSettings.GetValueOrDefault("ScannerHotkey") ?? "F3";
            hotkeyService.SetScannerHotkey(savedScannerKey);

            _serviceProvider.GetRequiredService<HotkeyServiceHolder>().Service = hotkeyService;

            var selectedLeague = startupSettings.GetValueOrDefault("SelectedLeague");
            var hasLeague = !string.IsNullOrEmpty(selectedLeague);

            _ = Dispatcher.BeginInvoke(() => _viewManager.WarmPriceCheck(), DispatcherPriority.Loaded);
            TryAutoStartXpTracking(
                startupSettings.GetValueOrDefault("XpTracker.LastCharacter"),
                startupSettings.GetValueOrDefault("XpTracker.AutoStart"),
                startupSettings.GetValueOrDefault(MemoryReaderSettingKeys.Enabled),
                startupSettings.GetValueOrDefault(MemoryReaderSettingKeys.RiskAcknowledgedAt));

            var statDataService = _serviceProvider.GetRequiredService<IStatDataService>();
            var baseItemDataService = _serviceProvider.GetRequiredService<IBaseItemDataService>();
            var metadataTasks = new List<Task>
            {
                statDataService.InitializeAsync(),
                baseItemDataService.InitializeAsync()
            };

            if (hasLeague)
            {
                var pricingService = _serviceProvider.GetRequiredService<IPricingDataService>();
                metadataTasks.Add(pricingService.InitializeAsync(selectedLeague!));
            }

            _ = Task.WhenAll(metadataTasks).ContinueWith(t =>
            {
                if (t.Exception is not null)
                    Log.Warning(t.Exception, "Price-check metadata initialization failed");
            }, TaskScheduler.Default);

            var chatCommandService = _serviceProvider.GetRequiredService<ChatCommandService>();
            await chatCommandService.LoadAsync();

            var clipboardMonitor = _serviceProvider.GetRequiredService<IClipboardMonitorService>();
            clipboardMonitor.ItemCaptured += () => Dispatcher.BeginInvoke(() =>
            {
                var items = clipboardMonitor.CapturedItems;
                if (items.Count > 0)
                {
                    var last = items[^1];
                    _viewManager.ShowCaptureToast(last.Item.Name, last.Item.Rarity);
                }
            });

            var scannerPricing = _serviceProvider.GetRequiredService<IScannerPricingService>();
            await scannerPricing.InitializeAsync();

            var autoScan = startupSettings.GetValueOrDefault("ScannerAutoScan");
            if (autoScan != "false" && !clipboardMonitor.IsCapturing)
                clipboardMonitor.Start();

            if (!hasLeague)
                _viewManager.ShowSettings();

            _updateService = _serviceProvider.GetRequiredService<UpdateService>();
            _updateCts = new CancellationTokenSource();
            _ = _updateService.StartPeriodicCheckAsync(
                () => Dispatcher.BeginInvoke(() => _trayIconManager?.ShowUpdateAvailable(_updateService)),
                _updateCts.Token);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Sift startup failed");
            Shutdown(-1);
        }
    }

    private void OnXpActivityOccurred(ActivityEvent evt)
    {
        if (!MapCompletionUiEnabled)
            return;

        if (evt is not ActivityEvent.MapCompleted mapCompleted)
            return;

        Dispatcher.BeginInvoke(() => _viewManager.ShowMapCompletedToast(mapCompleted.ZoneName));
    }

    private void TryAutoStartXpTracking(
        string? characterName,
        string? autoStartSetting,
        string? memoryReaderEnabledSetting,
        string? memoryRiskAcknowledgedAt)
    {
        if (!string.Equals(memoryReaderEnabledSetting, "true", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(memoryRiskAcknowledgedAt))
        {
            return;
        }

        if (_xpTrackingService is null ||
            string.IsNullOrWhiteSpace(characterName) ||
            string.Equals(autoStartSetting, "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var normalizedCharacterName = characterName.Trim();
        _ = Task.Run(async () =>
        {
            try
            {
                if (_xpTrackingService.IsTracking)
                    return;

                await _xpTrackingService.StartTrackingAsync(normalizedCharacterName);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to auto-start XP tracking for {Character}", normalizedCharacterName);
            }
        });
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    private const byte VK_CONTROL = 0x11;
    private const byte VK_C = 0x43;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private static void SimulateCtrlC()
    {
        keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
        keybd_event(VK_C, 0, 0, UIntPtr.Zero);
        keybd_event(VK_C, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private void OnScannerCaptureHotkey()
    {
        var monitor = _serviceProvider.GetRequiredService<ClipboardMonitorService>();
        if (!monitor.IsCapturing)
            monitor.Start();
        SimulateCtrlC();
    }

    private async void OnPriceCheckHotkey()
    {
        _priceCheckCts?.Cancel();
        _priceCheckCts?.Dispose();
        var cts = _priceCheckCts = new CancellationTokenSource();

        try
        {
            var overlayState = _serviceProvider.GetRequiredService<IOverlayStateService>();
            if (overlayState.IsVisible)
            {
                overlayState.Hide();
                _viewManager!.HidePriceCheck();
                await Task.Delay(20, cts.Token);
            }

            GetCursorPos(out var cursorPos);

            var clipboardSequence = GetClipboardSequenceNumber();
            _serviceProvider.GetRequiredService<IClipboardMonitorService>().SuppressNext();

            SimulateCtrlC();
            await WaitForClipboardChangeAsync(clipboardSequence, TimeSpan.FromMilliseconds(120), cts.Token);

            var clipboardService = _serviceProvider.GetRequiredService<IClipboardService>();
            var clipboardText = clipboardService.GetText();
            if (string.IsNullOrWhiteSpace(clipboardText))
                return;

            if (cts.Token.IsCancellationRequested) return;

            _viewManager!.ShowPriceCheck(cursorPos.X, cursorPos.Y);
            overlayState.ShowLoading(cursorPos.X, cursorPos.Y);

            var settings = await GetSettingsAsync(
                "SelectedLeague",
                "StatThreshold",
                "InstantBuyout",
                "MatchRarity",
                "MatchBaseType");

            var league = settings.GetValueOrDefault("SelectedLeague");
            if (league is null)
            {
                overlayState.ShowError("No league selected. Please select a league in Settings.");
                return;
            }

            if (cts.Token.IsCancellationRequested) return;

            var priceCheckService = _serviceProvider.GetRequiredService<IPriceCheckService>();
            var threshold = ParseStatThreshold(settings.GetValueOrDefault("StatThreshold"));
            var context = await priceCheckService.PrepareAsync(clipboardText, league, threshold, cts.Token);

            if (cts.Token.IsCancellationRequested) return;

            if (context is null)
            {
                overlayState.ShowError("Could not parse item from clipboard text.");
                return;
            }

            var instantBuyoutVal = settings.GetValueOrDefault("InstantBuyout");
            context.InstantBuyout = instantBuyoutVal != "false";

            var isWhiteOrMagic = context.Item.Rarity is ItemRarity.Normal or ItemRarity.Magic;
            if (isWhiteOrMagic)
            {
                var matchRarityVal = settings.GetValueOrDefault("MatchRarity");
                context.MatchRarity = matchRarityVal != "false";

                var matchBaseTypeVal = settings.GetValueOrDefault("MatchBaseType");
                context.MatchBaseType = matchBaseTypeVal != "false";
            }

            overlayState.ShowFilters(context);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task WaitForClipboardChangeAsync(
        uint previousSequence, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (previousSequence == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(35), cancellationToken);
            return;
        }

        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (elapsed.Elapsed < timeout)
        {
            if (GetClipboardSequenceNumber() != previousSequence)
                return;

            await Task.Delay(TimeSpan.FromMilliseconds(5), cancellationToken);
        }
    }

    private async Task<Dictionary<string, string?>> GetSettingsAsync(params string[] keys)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SiftDbContext>();
        await db.Database.EnsureCreatedAsync();
        var distinctKeys = keys.Distinct(StringComparer.Ordinal).ToArray();
        var settings = await db.Settings
            .Where(s => distinctKeys.Contains(s.Key))
            .ToListAsync();

        var lookup = settings.ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        return distinctKeys.ToDictionary(
            key => key,
            key => lookup.GetValueOrDefault(key),
            StringComparer.Ordinal);
    }

    private static double ParseStatThreshold(string? val)
    {
        if (val is not null && double.TryParse(val, System.Globalization.CultureInfo.InvariantCulture, out var d))
            return d / 100.0;
        return 0.9;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_xpTrackingService is not null)
            _xpTrackingService.ActivityOccurred -= OnXpActivityOccurred;
        _updateCts?.Cancel();
        _updateService?.ApplyOnExit();
        _hotkeyService?.Dispose();
        _trayIconManager?.Dispose();
        _serviceProvider.Dispose();
        base.OnExit(e);
    }
}
