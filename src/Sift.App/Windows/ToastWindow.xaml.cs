using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sift.Core.Models;

namespace Sift.App.Windows;

public partial class ToastWindow : Window
{
    private const double ToastMargin = 16;
    private const double ToastSpacing = 4;
    private const int WsExToolwindow = 0x00000080;
    private const int GwlExstyle = -20;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    private readonly DispatcherTimer _dismissTimer;

    public event Action? Dismissed;
    public event Action? Clicked;

    public ToastWindow()
    {
        InitializeComponent();

        var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("Sift.App.Resources.sift-chest.png");
        if (stream is not null)
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            SiftIcon.Source = bitmap;
        }

        _dismissTimer = new DispatcherTimer();
        _dismissTimer.Tick += (_, _) =>
        {
            _dismissTimer.Stop();
            SlideOut();
        };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = GetWindowLong(hwnd, GwlExstyle);
            SetWindowLong(hwnd, GwlExstyle, style | WsExToolwindow);
        };

        Closed += (_, _) => _dismissTimer.Stop();
    }

    public void ShowCapture(string itemName, ItemRarity rarity, int durationSeconds)
    {
        StatusIcon.Text = "\u2713";
        StatusIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x4a, 0xde, 0x80));
        ToastBorder.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3f3f46"));
        PriceText.Visibility = Visibility.Collapsed;

        ItemNameText.Text = itemName;
        ItemNameText.Foreground = new SolidColorBrush(ParseHexColor(RarityDisplay.GetHexColor(rarity)));

        ShowToast(durationSeconds);
    }

    public void ShowMapCompleted(string zoneName, int durationSeconds)
    {
        StatusIcon.Text = "\u2713";
        StatusIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x4a, 0xde, 0x80));
        ToastBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x4a, 0xde, 0x80));

        ItemNameText.Text = "Map Completed";
        ItemNameText.Foreground = new SolidColorBrush(Color.FromRgb(0x4a, 0xde, 0x80));
        PriceText.Text = zoneName;
        PriceText.Foreground = new SolidColorBrush(Color.FromRgb(0xc8, 0xc8, 0xc8));
        PriceText.Visibility = Visibility.Visible;

        ShowToast(durationSeconds);
    }

    public void ShowValue(string itemName, ItemRarity rarity, double amount, string currency, int durationSeconds, bool playSound = true)
    {
        StatusIcon.Text = "\uD83D\uDCB0";
        StatusIcon.Foreground = new SolidColorBrush(Color.FromRgb(0xfb, 0xbf, 0x24));
        ToastBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0xfb, 0xbf, 0x24));

        ItemNameText.Text = itemName;
        ItemNameText.Foreground = new SolidColorBrush(ParseHexColor(RarityDisplay.GetHexColor(rarity)));

        var formattedAmount = amount >= 1000 ? $"{amount / 1000:F1}k" : amount >= 1 ? $"{amount:F0}" : $"{amount:F2}";
        PriceText.Text = $"{formattedAmount} {currency}";
        PriceText.Foreground = new SolidColorBrush(Color.FromRgb(0xfb, 0xbf, 0x24));
        PriceText.Visibility = Visibility.Visible;

        ShowToast(durationSeconds);
        if (playSound)
            PlayCurrencySound(currency);
    }

    private static void PlayCurrencySound(string currency)
    {
        var isDivine = currency is "divine" or "annul";
        var resourceName = isDivine
            ? "Sift.App.Resources.divine_ching.mp3"
            : "Sift.App.Resources.other_ching.mp3";

        try
        {
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if (stream is null) return;

            var tempFile = Path.Combine(Path.GetTempPath(), isDivine ? "sift_divine.mp3" : "sift_other.mp3");
            if (!File.Exists(tempFile))
            {
                using var fs = File.Create(tempFile);
                stream.CopyTo(fs);
            }
            else
            {
                stream.Dispose();
            }

            var player = new MediaPlayer();
            player.Open(new Uri(tempFile));
            player.Play();
        }
        catch
        {
            // Silently fail — sound is non-critical
        }
    }

    public void AnimateToSlot(int slotIndex)
    {
        if (!IsLoaded) return;

        var workArea = SystemParameters.WorkArea;
        var targetTop = workArea.Bottom - (ActualHeight + ToastSpacing) * (slotIndex + 1) - ToastMargin + ToastSpacing;

        var anim = new DoubleAnimation(targetTop, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        BeginAnimation(TopProperty, anim);
    }

    private void ShowToast(int durationSeconds)
    {
        Show();
        UpdateLayout();

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right + 10;
        Top = workArea.Bottom - ActualHeight - ToastMargin;

        var slideIn = new DoubleAnimation(workArea.Right - ActualWidth - ToastMargin, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        BeginAnimation(LeftProperty, slideIn);

        if (durationSeconds > 0)
        {
            _dismissTimer.Interval = TimeSpan.FromSeconds(durationSeconds);
            _dismissTimer.Stop();
            _dismissTimer.Start();
        }
    }

    private void SlideOut()
    {
        var workArea = SystemParameters.WorkArea;
        var slideOut = new DoubleAnimation(workArea.Right + 10, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        slideOut.Completed += (_, _) =>
        {
            Hide();
            Close();
            Dismissed?.Invoke();
        };
        BeginAnimation(LeftProperty, slideOut);
    }

    private void OnToastClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _dismissTimer.Stop();
        Clicked?.Invoke();
        SlideOut();
    }

    private void OnCloseBtnClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        _dismissTimer.Stop();
        SlideOut();
    }

    private static Color ParseHexColor(string hex)
    {
        if (hex.Length < 7)
            return Color.FromRgb(0xc8, 0xc8, 0xc8);
        var r = Convert.ToByte(hex.Substring(1, 2), 16);
        var g = Convert.ToByte(hex.Substring(3, 2), 16);
        var b = Convert.ToByte(hex.Substring(5, 2), 16);
        return Color.FromRgb(r, g, b);
    }
}
