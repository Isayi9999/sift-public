using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sift.App.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    public const uint MOD_NONE = 0x0000;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CTRL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint VK_F2 = 0x71;
    public const uint VK_F6 = 0x75;
    public const uint VK_F12 = 0x7B;

    private const int VK_SHIFT_KEY = 0x10;
    private const int VK_CONTROL_KEY = 0x11;
    private const int VK_MENU = 0x12;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardHookEvent
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    private sealed class HotkeyRegistration
    {
        public required uint Modifiers { get; init; }
        public required uint Vk { get; init; }
        public required Action Callback { get; init; }
        public bool RegisteredWithWindows { get; init; }
        public bool InterceptInKeyboardHook { get; init; }
    }

    private HwndSource? _hwndSource;
    private readonly Dictionary<int, HotkeyRegistration> _registrations = new();
    private readonly HashSet<uint> _pressedHookKeys = [];
    private readonly LowLevelKeyboardProc _keyboardProc;
    private IntPtr _keyboardHook;
    private int _nextId = 1;

    public GlobalHotkeyService()
    {
        _keyboardProc = KeyboardHookProc;
    }

    public void Initialize()
    {
        var parameters = new HwndSourceParameters("SiftHotkeyWindow")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0, // not visible
        };

        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
    }

    public int RegisterHotkey(
        uint modifiers,
        uint vk,
        Action callback,
        bool interceptInKeyboardHook = false,
        bool preferKeyboardHook = false)
    {
        if (_hwndSource is null)
            throw new InvalidOperationException("GlobalHotkeyService not initialized");

        var id = _nextId++;
        if (preferKeyboardHook)
        {
            if (!EnsureKeyboardHook())
                return -1;

            _registrations[id] = new HotkeyRegistration
            {
                Modifiers = modifiers,
                Vk = vk,
                Callback = callback,
                RegisteredWithWindows = false,
                InterceptInKeyboardHook = interceptInKeyboardHook
            };
            return id;
        }

        if (!RegisterHotKey(_hwndSource.Handle, id, modifiers, vk))
        {
            var error = Marshal.GetLastWin32Error();
            Debug.WriteLine($"RegisterHotKey failed for id {id} with error {error}");
            return -1;
        }

        _registrations[id] = new HotkeyRegistration
        {
            Modifiers = modifiers,
            Vk = vk,
            Callback = callback,
            RegisteredWithWindows = true,
            InterceptInKeyboardHook = false
        };
        return id;
    }

    public void UnregisterHotkeyById(int id)
    {
        if (_hwndSource is null || !_registrations.Remove(id, out var registration))
            return;

        if (registration.RegisteredWithWindows)
            UnregisterHotKey(_hwndSource.Handle, id);

        if (!_registrations.Values.Any(r => !r.RegisteredWithWindows))
            RemoveKeyboardHook();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            if (_registrations.TryGetValue(id, out var registration))
            {
                InvokeCallback(registration.Callback);
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);

        var message = wParam.ToInt32();
        var keyEvent = Marshal.PtrToStructure<KeyboardHookEvent>(lParam);

        if (message is WM_KEYUP or WM_SYSKEYUP)
        {
            _pressedHookKeys.Remove(keyEvent.VkCode);
            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }

        if (message is not WM_KEYDOWN and not WM_SYSKEYDOWN)
            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);

        var firstKeyDown = _pressedHookKeys.Add(keyEvent.VkCode);

        var currentModifiers = GetCurrentModifiers();
        var matches = _registrations
            .Where(kvp => !kvp.Value.RegisteredWithWindows &&
                          kvp.Value.Vk == keyEvent.VkCode &&
                          ModifiersMatch(kvp.Value.Modifiers, currentModifiers))
            .Select(kvp => kvp.Value)
            .ToList();

        if (matches.Count == 0)
            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);

        if (firstKeyDown)
        {
            foreach (var match in matches)
                InvokeCallback(match.Callback);
        }

        return matches.Any(match => match.InterceptInKeyboardHook)
            ? new IntPtr(1)
            : CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private bool EnsureKeyboardHook()
    {
        if (_keyboardHook != IntPtr.Zero)
            return true;

        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule;
        var moduleHandle = GetModuleHandle(module?.ModuleName);

        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, moduleHandle, 0);
        if (_keyboardHook != IntPtr.Zero)
            return true;

        var error = Marshal.GetLastWin32Error();
        Debug.WriteLine($"SetWindowsHookEx failed with error {error}");
        return false;
    }

    private void RemoveKeyboardHook()
    {
        if (_keyboardHook == IntPtr.Zero)
            return;

        UnhookWindowsHookEx(_keyboardHook);
        _keyboardHook = IntPtr.Zero;
        _pressedHookKeys.Clear();
    }

    private static void InvokeCallback(Action callback)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            callback();
            return;
        }

        dispatcher.BeginInvoke(callback);
    }

    private static bool ModifiersMatch(uint expected, uint actual)
    {
        const uint knownModifiers = MOD_ALT | MOD_CTRL | MOD_SHIFT | MOD_WIN;
        return (actual & knownModifiers) == (expected & knownModifiers);
    }

    private static uint GetCurrentModifiers()
    {
        var modifiers = MOD_NONE;
        if (IsKeyDown(VK_CONTROL_KEY)) modifiers |= MOD_CTRL;
        if (IsKeyDown(VK_MENU)) modifiers |= MOD_ALT;
        if (IsKeyDown(VK_SHIFT_KEY)) modifiers |= MOD_SHIFT;
        if (IsKeyDown(VK_LWIN) || IsKeyDown(VK_RWIN)) modifiers |= MOD_WIN;
        return modifiers;
    }

    private static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & unchecked((short)0x8000)) != 0;

    public void Dispose()
    {
        if (_hwndSource is not null)
        {
            foreach (var (id, registration) in _registrations)
            {
                if (registration.RegisteredWithWindows)
                    UnregisterHotKey(_hwndSource.Handle, id);
            }

            _registrations.Clear();
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }

        RemoveKeyboardHook();
    }
}
