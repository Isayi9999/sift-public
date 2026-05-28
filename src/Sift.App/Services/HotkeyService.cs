using Sift.Core.Interfaces;

namespace Sift.App.Services;

public class HotkeyService : IHotkeyService
{
    private readonly GlobalHotkeyService _globalHotkeys;
    private readonly Action _priceCheckCallback;
    private readonly Action _settingsCallback;
    private readonly Action _scannerCallback;
    private int _priceCheckHotkeyId = -1;
    private int _settingsHotkeyId = -1;
    private int _scannerHotkeyId = -1;
    private string _currentKey = "F2";
    private string _settingsKey = "F12";
    private string _scannerKey = "F3";

    private static readonly Dictionary<string, (uint Modifiers, uint Vk)> KeyMap = new()
    {
        ["F1"] = (GlobalHotkeyService.MOD_NONE, 0x70),
        ["F2"] = (GlobalHotkeyService.MOD_NONE, 0x71),
        ["F3"] = (GlobalHotkeyService.MOD_NONE, 0x72),
        ["F4"] = (GlobalHotkeyService.MOD_NONE, 0x73),
        ["F5"] = (GlobalHotkeyService.MOD_NONE, 0x74),
        ["F6"] = (GlobalHotkeyService.MOD_NONE, 0x75),
        ["F7"] = (GlobalHotkeyService.MOD_NONE, 0x76),
        ["F8"] = (GlobalHotkeyService.MOD_NONE, 0x77),
        ["F9"] = (GlobalHotkeyService.MOD_NONE, 0x78),
        ["F10"] = (GlobalHotkeyService.MOD_NONE, 0x79),
        ["F11"] = (GlobalHotkeyService.MOD_NONE, 0x7A),
        ["F12"] = (GlobalHotkeyService.MOD_NONE, 0x7B),
        ["Ctrl+D"] = (GlobalHotkeyService.MOD_CTRL, 0x44),
    };

    public HotkeyService(GlobalHotkeyService globalHotkeys, Action priceCheckCallback, Action settingsCallback, Action scannerCallback)
    {
        _globalHotkeys = globalHotkeys;
        _priceCheckCallback = priceCheckCallback;
        _settingsCallback = settingsCallback;
        _scannerCallback = scannerCallback;
    }

    public string PriceCheckHotkey => _currentKey;
    public string SettingsHotkey => _settingsKey;
    public string ScannerHotkey => _scannerKey;

    public IReadOnlyList<string> AvailableKeys { get; } =
        ["Ctrl+D", "F1", "F2", "F3", "F4", "F5", "F7", "F8", "F9", "F10", "F11", "F12"];

    public bool SetPriceCheckHotkey(string key)
    {
        if (!KeyMap.TryGetValue(key, out var entry))
            return false;

        if (_priceCheckHotkeyId > 0)
            _globalHotkeys.UnregisterHotkeyById(_priceCheckHotkeyId);

        var id = _globalHotkeys.RegisterHotkey(entry.Modifiers, entry.Vk, _priceCheckCallback);
        if (id < 0)
            return false;

        _priceCheckHotkeyId = id;
        _currentKey = key;
        return true;
    }

    public bool SetSettingsHotkey(string key)
    {
        if (!KeyMap.TryGetValue(key, out var entry))
            return false;

        if (_settingsHotkeyId > 0)
            _globalHotkeys.UnregisterHotkeyById(_settingsHotkeyId);

        var id = _globalHotkeys.RegisterHotkey(
            entry.Modifiers,
            entry.Vk,
            _settingsCallback,
            interceptInKeyboardHook: true,
            preferKeyboardHook: entry.Vk == GlobalHotkeyService.VK_F12);
        if (id < 0)
            return false;

        _settingsHotkeyId = id;
        _settingsKey = key;
        return true;
    }

    public bool SetScannerHotkey(string key)
    {
        if (!KeyMap.TryGetValue(key, out var entry))
            return false;

        if (_scannerHotkeyId > 0)
            _globalHotkeys.UnregisterHotkeyById(_scannerHotkeyId);

        var id = _globalHotkeys.RegisterHotkey(entry.Modifiers, entry.Vk, _scannerCallback);
        if (id < 0)
            return false;

        _scannerHotkeyId = id;
        _scannerKey = key;
        return true;
    }
}
