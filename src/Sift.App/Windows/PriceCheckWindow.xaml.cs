using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.AspNetCore.Components.WebView.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Sift.Core.Interfaces;

namespace Sift.App.Windows;

public partial class PriceCheckWindow : Window
{
    private readonly IOverlayStateService _overlayState;
    private int _targetX, _targetY;
    private bool _pendingPosition;
    private bool _pendingCenter;
    private bool _isWarmingUp;
    private bool _webViewReady;
    private DispatcherTimer? _warmupTimer;

    public PriceCheckWindow(IServiceProvider serviceProvider)
    {
        InitializeComponent();

        _overlayState = serviceProvider.GetRequiredService<IOverlayStateService>();
        _overlayState.StateChanged += OnOverlayStateChanged;

        BlazorWebView.Services = serviceProvider;
        BlazorWebView.BlazorWebViewInitialized += (_, _) =>
        {
            RunOnUi(() =>
            {
                _webViewReady = true;
                if (_isWarmingUp)
                    CompleteWarmUp();
            });
        };
        BlazorWebView.UrlLoading += OnUrlLoading;
        BlazorWebView.RootComponents.Add(new RootComponent
        {
            Selector = "#overlay-app",
            ComponentType = typeof(Sift.UI.OverlayRoot)
        });

        Deactivated += (_, _) =>
        {
            if (_isWarmingUp)
                return;

            _overlayState.Hide();
            Hide();
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _overlayState.Hide();
                Hide();
            }
        };
    }

    private void OnOverlayStateChanged()
    {
        RunOnUi(() =>
        {
            if (!_overlayState.IsVisible && IsVisible)
                Hide();
        });
    }

    private static void OnUrlLoading(object? sender, UrlLoadingEventArgs e)
    {
        if (e.Url.Host != "0.0.0.1")
        {
            e.UrlLoadingStrategy = UrlLoadingStrategy.OpenExternally;
        }
    }

    public void ShowCentered()
    {
        CancelWarmUp();

        _pendingPosition = false;
        _pendingCenter = true;

        Left = -10000;
        Top = -10000;

        Show();
        Activate();
    }

    public void ShowAt(int x, int y)
    {
        CancelWarmUp();

        _targetX = x;
        _targetY = y;
        _pendingPosition = true;

        Left = -10000;
        Top = -10000;

        Show();
        Activate();
    }

    public void WarmUp()
    {
        RunOnUi(() =>
        {
            if (IsVisible || _warmupTimer is not null)
                return;

            _isWarmingUp = true;
            _pendingPosition = false;
            _pendingCenter = false;
            ShowActivated = false;
            Left = -10000;
            Top = -10000;

            Show();
            if (!_isWarmingUp)
                return;

            _warmupTimer = new DispatcherTimer
            {
                Interval = _webViewReady ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(5)
            };
            _warmupTimer.Tick += (_, _) => CompleteWarmUp();
            _warmupTimer.Start();
        });
    }

    private void CompleteWarmUp()
    {
        _warmupTimer?.Stop();
        _warmupTimer = null;

        if (_isWarmingUp)
            Hide();

        _isWarmingUp = false;
        ShowActivated = true;
    }

    private void CancelWarmUp()
    {
        _warmupTimer?.Stop();
        _warmupTimer = null;
        _isWarmingUp = false;
        ShowActivated = true;
    }

    public void SetContentWidth(double contentWidth)
    {
        RunOnUi(() =>
        {
            if (!IsVisible) return;
            var screen = SystemParameters.WorkArea;
            Width = Math.Clamp(contentWidth + 2, 200, screen.Width);
        });
    }

    public void SetContentHeight(double contentHeight)
    {
        RunOnUi(() =>
        {
            if (!IsVisible) return;

            var newHeight = Math.Max(contentHeight + 2, 80);
            var screen = SystemParameters.WorkArea;
            Height = Math.Min(newHeight, screen.Height);

            if (_pendingPosition)
            {
                _pendingPosition = false;
                var left = Math.Min(_targetX, screen.Right - Width);
                var top = Math.Min(_targetY, screen.Bottom - Height);
                Left = Math.Max(screen.Left, left);
                Top = Math.Max(screen.Top, top);
            }
            else if (_pendingCenter)
            {
                _pendingCenter = false;
                Left = (screen.Width - Width) / 2;
                Top = (screen.Height - Height) / 2;
            }
            else if (Top + Height > screen.Bottom)
            {
                Top = Math.Max(screen.Top, screen.Bottom - Height);
            }
        });
    }

    private void RunOnUi(Action action)
    {
        if (Dispatcher.CheckAccess())
            action();
        else
            Dispatcher.BeginInvoke(action);
    }
}
