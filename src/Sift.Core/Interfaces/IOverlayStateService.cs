using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IOverlayStateService
{
    PriceCheckResult? CurrentResult { get; }
    PriceCheckContext? CurrentContext { get; }
    bool IsVisible { get; }
    int CursorX { get; }
    int CursorY { get; }
    event Action? StateChanged;

    void ShowFilters(PriceCheckContext context);
    void ShowPriceCheck(PriceCheckResult result);
    void ClearPriceCheckResult();
    void ShowLoading(int cursorX, int cursorY);
    void ShowError(string message);
    void Hide();
}
