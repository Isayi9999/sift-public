using System.Runtime.InteropServices;
using System.Windows;

namespace Sift.App.Services;

public sealed class GameInputService
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private const byte VK_RETURN = 0x0D;
    private const byte VK_CONTROL = 0x11;
    private const byte VK_A = 0x41;
    private const byte VK_V = 0x56;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    public async Task SendChatCommandAsync(string text, bool autoSend)
    {
        string? previousClipboard = null;
        try
        {
            previousClipboard = Clipboard.GetText();
        }
        catch
        {
        }

        Clipboard.SetText(text);

        PressKey(VK_RETURN);
        PressCombo(VK_CONTROL, VK_A);
        PressCombo(VK_CONTROL, VK_V);
        if (autoSend)
            PressKey(VK_RETURN);

        await Task.Delay(200);
        try
        {
            if (previousClipboard is not null)
                Clipboard.SetText(previousClipboard);
            else
                Clipboard.Clear();
        }
        catch
        {
        }
    }

    private static void PressKey(byte vk)
    {
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static void PressCombo(byte modifier, byte key)
    {
        keybd_event(modifier, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(modifier, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }
}
