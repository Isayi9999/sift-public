using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using H.NotifyIcon;
using Sift.App.Services;

namespace Sift.App.Tray;

public class TrayIconManager : IDisposable
{
    private readonly ViewManager _viewManager;
    private readonly Application _application;
    private TaskbarIcon? _trayIcon;

    public TrayIconManager(ViewManager viewManager, Application application)
    {
        _viewManager = viewManager;
        _application = application;
    }

    public void Initialize()
    {
        _trayIcon = new TaskbarIcon
        {
            ToolTipText = "Sift",
            ContextMenu = CreateContextMenu(),
            Icon = CreateIcon()
        };
        _trayIcon.ForceCreate();

        _trayIcon.TrayLeftMouseDown += (_, _) => _viewManager.ShowSettings();
    }

    private static System.Drawing.Icon CreateIcon()
    {
        const int size = 32;
        var pngBytes = LoadEmbeddedPng(size);

        using var icoStream = new MemoryStream();
        using var writer = new BinaryWriter(icoStream);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write((byte)size);
        writer.Write((byte)size);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(pngBytes.Length);
        writer.Write(6 + 16);
        writer.Write(pngBytes);
        writer.Flush();

        icoStream.Position = 0;
        return new System.Drawing.Icon(icoStream);
    }

    private static byte[] LoadEmbeddedPng(int size)
    {
        var assembly = typeof(TrayIconManager).Assembly;
        using var stream = assembly.GetManifestResourceStream("Sift.App.Resources.sift-chest.png");
        if (stream is null)
            return FallbackPng(size);

        var source = new BitmapImage();
        source.BeginInit();
        source.StreamSource = stream;
        source.CacheOption = BitmapCacheOption.OnLoad;
        source.EndInit();
        source.Freeze();

        var visual = new DrawingVisual();
        using (var ctx = visual.RenderOpen())
        {
            ctx.DrawImage(source, new Rect(0, 0, size, size));
        }

        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static byte[] FallbackPng(int size)
    {
        var visual = new DrawingVisual();
        using (var ctx = visual.RenderOpen())
        {
            ctx.DrawRectangle(
                new SolidColorBrush(Color.FromRgb(217, 119, 6)),
                null, new Rect(0, 0, size, size));
            var text = new FormattedText("S",
                System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"),
                20, Brushes.White, 96);
            ctx.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
        }
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private ContextMenu CreateContextMenu()
    {
        var menu = new ContextMenu();

        var settingsItem = new MenuItem { Header = "Settings" };
        settingsItem.Click += (_, _) => _viewManager.ShowSettings();
        menu.Items.Add(settingsItem);

        menu.Items.Add(new Separator());

        var donateItem = new MenuItem { Header = "Support Sift (Ko-fi)" };
        donateItem.Click += (_, _) => Process.Start(new ProcessStartInfo
        {
            FileName = "https://ko-fi.com/isayi",
            UseShellExecute = true
        });
        menu.Items.Add(donateItem);

        menu.Items.Add(new Separator());

        var exitItem = new MenuItem { Header = "Exit" };
        exitItem.Click += (_, _) => _application.Shutdown();
        menu.Items.Add(exitItem);

        return menu;
    }

    public void ShowUpdateAvailable(UpdateService updateService)
    {
        if (_trayIcon is null || updateService.PendingVersion is null) return;

        var version = updateService.PendingVersion;

        _trayIcon.ToolTipText = $"Sift — Update {version} ready";

        if (_trayIcon.ContextMenu is not null)
        {
            var updateItem = new MenuItem
            {
                Header = $"Update to {version} (restart)",
                Foreground = new SolidColorBrush(Color.FromRgb(34, 197, 94))
            };
            updateItem.Click += (_, _) => updateService.ApplyAndRestart();

            _trayIcon.ContextMenu.Items.Insert(1, updateItem);
            _trayIcon.ContextMenu.Items.Insert(2, new Separator());
        }

        _trayIcon.ShowNotification(
            "Sift Update Available",
            $"Version {version} is ready. Right-click the tray icon to update.",
            H.NotifyIcon.Core.NotificationIcon.Info);
    }

    public void Dispose()
    {
        _trayIcon?.Dispose();
    }
}
