using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.AspNetCore.Components.WebView.Wpf;
namespace Sift.App.Windows;

public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    public MainWindow(IServiceProvider serviceProvider)
    {
        InitializeComponent();
        SetWindowIcon();
        EnableDarkTitleBar();

        BlazorWebView.Services = serviceProvider;
        BlazorWebView.RootComponents.Add(new RootComponent
        {
            Selector = "#app",
            ComponentType = typeof(Sift.UI.Routes)
        });
    }

    private void EnableDarkTitleBar()
    {
        if (new WindowInteropHelper(this).EnsureHandle() is var hwnd && hwnd != nint.Zero)
        {
            var darkMode = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));
        }
    }

    private void SetWindowIcon()
    {
        var stream = typeof(MainWindow).Assembly
            .GetManifestResourceStream("Sift.App.Resources.sift-chest.png");
        if (stream is null) return;

        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        Icon = image;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
