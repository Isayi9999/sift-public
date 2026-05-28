using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Sift.App.Windows;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.App.Services;

public class ViewManager : ISettingsWindowService, IOverlayWindowService, ITradeLoginService, IDisposable
{
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly IServiceProvider _serviceProvider;
    private readonly ISessionCookieStorage _sessionCookieStorage;
    private MainWindow? _mainWindow;
    private OverlayWindow? _overlayWindow;
    private PriceCheckWindow? _priceCheckWindow;
    private LoginWindow? _loginWindow;
    private readonly List<ToastWindow> _activeToasts = [];

    public event Action<string>? NavigationRequested;

    public int ToastDurationSeconds { get; set; } = 10;
    public bool SoundEnabled { get; set; } = true;

    public ViewManager(IServiceProvider serviceProvider, ISessionCookieStorage sessionCookieStorage)
    {
        _serviceProvider = serviceProvider;
        _sessionCookieStorage = sessionCookieStorage;
    }

    public void ShowSettings()
    {
        if (!RunOnUi(ShowSettings)) return;

        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow(_serviceProvider);
        }

        BringSettingsWindowToForeground(_mainWindow);
    }

    public void ToggleOverlay()
    {
        if (!RunOnUi(ToggleOverlay)) return;

        if (_overlayWindow is null)
        {
            _overlayWindow = new OverlayWindow(_serviceProvider);
            _overlayWindow.Show();
        }
        else if (_overlayWindow.IsVisible)
        {
            _overlayWindow.Hide();
        }
        else
        {
            _overlayWindow.Show();
        }
    }

    public void HideSettings()
    {
        if (!RunOnUi(HideSettings)) return;

        _mainWindow?.Hide();
    }

    public void RequestClose() => HideSettings();

    public void ShowPriceCheck(int cursorX, int cursorY)
    {
        if (!RunOnUi(() => ShowPriceCheck(cursorX, cursorY))) return;

        if (_priceCheckWindow is null)
        {
            _priceCheckWindow = new PriceCheckWindow(_serviceProvider);
        }

        _priceCheckWindow.ShowAt(cursorX, cursorY);
    }

    public void WarmPriceCheck()
    {
        if (!RunOnUi(WarmPriceCheck)) return;

        if (_priceCheckWindow is null)
        {
            _priceCheckWindow = new PriceCheckWindow(_serviceProvider);
        }

        _priceCheckWindow.WarmUp();
    }

    public void HidePriceCheck()
    {
        if (!RunOnUi(HidePriceCheck)) return;

        _priceCheckWindow?.Hide();
    }

    public void ShowCentered()
    {
        if (!RunOnUi(ShowCentered)) return;

        if (_priceCheckWindow is null)
            _priceCheckWindow = new PriceCheckWindow(_serviceProvider);

        _priceCheckWindow.ShowCentered();
    }

    public void ResizeHeight(double height)
    {
        if (!RunOnUi(() => ResizeHeight(height))) return;

        _priceCheckWindow?.SetContentHeight(height);
    }

    public void ResizeWidth(double width)
    {
        if (!RunOnUi(() => ResizeWidth(width))) return;

        _priceCheckWindow?.SetContentWidth(width);
    }

    public void ShowCaptureToast(string itemName, ItemRarity rarity)
    {
        if (!RunOnUi(() => ShowCaptureToast(itemName, rarity))) return;

        CreateToast("/stash", (toast, duration) => toast.ShowCapture(itemName, rarity, duration));
    }

    public void ShowValueAlert(string itemName, ItemRarity rarity, double amount, string currency)
    {
        if (!RunOnUi(() => ShowValueAlert(itemName, rarity, amount, currency))) return;

        CreateToast("/stash", (toast, duration) => toast.ShowValue(itemName, rarity, amount, currency, duration, SoundEnabled));
    }

    public void ShowMapCompletedToast(string zoneName)
    {
        if (!RunOnUi(() => ShowMapCompletedToast(zoneName))) return;

        var displayName = ZoneDisplayName.Format(zoneName);
        CreateToast("/xp", (toast, duration) => toast.ShowMapCompleted(displayName, duration));
    }

    private void CreateToast(string navigationPath, Action<ToastWindow, int> showToast)
    {
        var duration = ToastDurationSeconds;
        var toast = new ToastWindow();
        toast.Dismissed += () => OnToastDismissed(toast);
        toast.Clicked += () =>
        {
            ShowSettings();
            NavigationRequested?.Invoke(navigationPath);
        };

        _activeToasts.Add(toast);
        showToast(toast, duration);
        RepositionToasts();
    }

    private void OnToastDismissed(ToastWindow toast)
    {
        _activeToasts.Remove(toast);
        RepositionToasts();
    }

    private void RepositionToasts()
    {
        for (var i = 0; i < _activeToasts.Count; i++)
        {
            _activeToasts[i].AnimateToSlot(i);
        }
    }

    public bool IsConnected => _sessionCookieStorage.HasSession();

    public async Task<bool> LoginAsync()
    {
        if (_loginWindow is not null)
            return false;

        try
        {
            _loginWindow = new LoginWindow(_sessionCookieStorage);
            _loginWindow.Show();
            return await _loginWindow.GetResultAsync();
        }
        finally
        {
            _loginWindow = null;
        }
    }

    public void Disconnect()
    {
        _sessionCookieStorage.Clear();
    }

    public void Dispose()
    {
        if (!RunOnUi(Dispose)) return;

        foreach (var toast in _activeToasts)
            toast.Close();
        _activeToasts.Clear();
    }

    private static bool RunOnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            return true;

        dispatcher.BeginInvoke(action);
        return false;
    }

    private static void BringSettingsWindowToForeground(Window window)
    {
        if (!window.IsVisible)
            window.Show();

        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;

        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        if (hwnd != IntPtr.Zero)
            ShowWindow(hwnd, SW_RESTORE);

        window.Show();
        window.Activate();
        window.Focus();

        if (hwnd != IntPtr.Zero)
            SetForegroundWindow(hwnd);

        window.Topmost = true;
        window.Topmost = false;
        window.Activate();
    }
}
