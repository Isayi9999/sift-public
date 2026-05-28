using System.Runtime.InteropServices;
using System.Windows.Interop;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;

namespace Sift.App.Services;

public class ClipboardMonitorService : IClipboardMonitorService, IDisposable
{
    private readonly IClipboardService _clipboardService;
    private readonly ClipboardCaptureProcessor _processor;
    private HwndSource? _hwndSource;
    private bool _isCapturing;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private const int WM_CLIPBOARDUPDATE = 0x031D;

    public ClipboardMonitorService(IItemParser itemParser, IClipboardService clipboardService)
    {
        _clipboardService = clipboardService;
        _processor = new ClipboardCaptureProcessor(itemParser);
    }

    public bool IsCapturing => _isCapturing;
    public IReadOnlyList<CapturedItem> CapturedItems => _processor.Items;
    public event Action? ItemCaptured;
    public event Action? StateChanged;

    public void SuppressNext() => _processor.Suppress();

    public void Start()
    {
        if (_isCapturing) return;
        _isCapturing = true;
        EnsureListener();
        StateChanged?.Invoke();
    }

    public void Stop()
    {
        if (!_isCapturing) return;
        _isCapturing = false;
        StateChanged?.Invoke();
    }

    public void Clear()
    {
        _processor.Clear();
        StateChanged?.Invoke();
    }

    public void Remove(string rawTextHash)
    {
        if (_processor.Remove(rawTextHash))
            StateChanged?.Invoke();
    }

    private void EnsureListener()
    {
        if (_hwndSource is not null) return;

        var parameters = new HwndSourceParameters("SiftClipboardMonitor")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };

        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
        AddClipboardFormatListener(_hwndSource.Handle);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE && _isCapturing)
        {
            try
            {
                var text = _clipboardService.GetText();
                if (_processor.TryCapture(text))
                {
                    ItemCaptured?.Invoke();
                    StateChanged?.Invoke();
                }
            }
            catch (ExternalException)
            {
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hwndSource is not null)
        {
            RemoveClipboardFormatListener(_hwndSource.Handle);
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }
}
