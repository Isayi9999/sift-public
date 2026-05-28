using Sift.Core.Interfaces;

namespace Sift.App.Services;

public class HotkeyServiceHolder : IHotkeyService
{
    public HotkeyService? Service { get; set; }

    public string PriceCheckHotkey => Service?.PriceCheckHotkey ?? "F2";
    public string SettingsHotkey => Service?.SettingsHotkey ?? "F12";
    public string ScannerHotkey => Service?.ScannerHotkey ?? "F3";
    public IReadOnlyList<string> AvailableKeys => Service?.AvailableKeys ?? ["F2"];
    public bool SetPriceCheckHotkey(string key) => Service?.SetPriceCheckHotkey(key) ?? false;
    public bool SetSettingsHotkey(string key) => Service?.SetSettingsHotkey(key) ?? false;
    public bool SetScannerHotkey(string key) => Service?.SetScannerHotkey(key) ?? false;
}
