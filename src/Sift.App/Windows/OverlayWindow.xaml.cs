using System.Windows;
using Microsoft.AspNetCore.Components.WebView.Wpf;

namespace Sift.App.Windows;

public partial class OverlayWindow : Window
{
    public OverlayWindow(IServiceProvider serviceProvider)
    {
        InitializeComponent();

        BlazorWebView.BlazorWebViewInitialized += (_, args) =>
        {
            args.WebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
        };

        BlazorWebView.Services = serviceProvider;
        BlazorWebView.RootComponents.Add(new RootComponent
        {
            Selector = "#overlay-app",
            ComponentType = typeof(Sift.UI.OverlayRoot)
        });
    }
}
