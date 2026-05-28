using System.Windows;
using Microsoft.Web.WebView2.Core;
using Sift.Core.Interfaces;

namespace Sift.App.Windows;

public partial class LoginWindow : Window
{
    private readonly ISessionCookieStorage _cookieStorage;
    private readonly TaskCompletionSource<bool> _loginTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public LoginWindow(ISessionCookieStorage cookieStorage)
    {
        _cookieStorage = cookieStorage;
        InitializeComponent();
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var userDataFolder = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sift", "WebView2");

            var env = await CoreWebView2Environment.CreateAsync(
                userDataFolder: userDataFolder);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.CoreWebView2.CookieManager.DeleteAllCookies();

            WebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            WebView.CoreWebView2.Navigate("https://www.pathofexile.com/login");
        }
        catch (Exception ex)
        {
            StatusText.Text = $"WebView2 failed: {ex.Message}";
            _loginTcs.TrySetResult(false);
        }
    }

    private static bool IsAuthFlowPage(string url)
    {
        return url.Contains("/login", StringComparison.OrdinalIgnoreCase)
            || url.Contains("/authorise", StringComparison.OrdinalIgnoreCase)
            || url.Contains("/authorize", StringComparison.OrdinalIgnoreCase)
            || url.Contains("/oauth", StringComparison.OrdinalIgnoreCase)
            || url.Contains("/consent", StringComparison.OrdinalIgnoreCase);
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (IsAuthFlowPage(WebView.CoreWebView2.Source))
            return;

        var cookies = await WebView.CoreWebView2.CookieManager
            .GetCookiesAsync("https://www.pathofexile.com");

        foreach (var cookie in cookies)
        {
            if (cookie.Name == "POESESSID" && !string.IsNullOrEmpty(cookie.Value))
            {
                _cookieStorage.SaveSessionId(cookie.Value);
                StatusText.Text = "Login successful! Closing...";
                _loginTcs.TrySetResult(true);

                await Task.Delay(500);
                _ = Dispatcher.BeginInvoke(Close);
                return;
            }
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _loginTcs.TrySetResult(false);
        if (WebView.CoreWebView2 is not null)
            WebView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
        WebView.Dispose();
    }

    public Task<bool> GetResultAsync() => _loginTcs.Task;
}
