using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IOverlayWindowService
{
    void ResizeHeight(double height);
    void ResizeWidth(double width);
    void ShowCentered();
    void ShowValueAlert(string itemName, ItemRarity rarity, double amount, string currency);

    int ToastDurationSeconds { get; set; }
    bool SoundEnabled { get; set; }
}
