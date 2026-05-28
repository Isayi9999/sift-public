namespace Sift.Core.Interfaces;

public interface IHotkeyService
{
    string PriceCheckHotkey { get; }
    bool SetPriceCheckHotkey(string key);
    string SettingsHotkey { get; }
    bool SetSettingsHotkey(string key);
    string ScannerHotkey { get; }
    bool SetScannerHotkey(string key);
    IReadOnlyList<string> AvailableKeys { get; }
}
