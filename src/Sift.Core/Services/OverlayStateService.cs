using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class OverlayStateService : IOverlayStateService
{
    public PriceCheckResult? CurrentResult { get; private set; }
    public PriceCheckContext? CurrentContext { get; private set; }
    public bool IsVisible { get; private set; }
    public int CursorX { get; private set; }
    public int CursorY { get; private set; }
    public event Action? StateChanged;

    public void ShowFilters(PriceCheckContext context)
    {
        CurrentContext = context;
        CurrentResult = null;
        IsVisible = true;
        StateChanged?.Invoke();
    }

    public void ShowPriceCheck(PriceCheckResult result)
    {
        CurrentResult = result;
        IsVisible = true;
        StateChanged?.Invoke();
    }

    public void ClearPriceCheckResult()
    {
        CurrentResult = null;
        StateChanged?.Invoke();
    }

    public void ShowLoading(int cursorX, int cursorY)
    {
        CursorX = cursorX;
        CursorY = cursorY;
        CurrentContext = null;
        CurrentResult = new PriceCheckResult { IsLoading = true };
        IsVisible = true;
        StateChanged?.Invoke();
    }

    public void ShowError(string message)
    {
        CurrentResult = new PriceCheckResult { Error = message };
        IsVisible = true;
        StateChanged?.Invoke();
    }

    public void Hide()
    {
        IsVisible = false;
        CurrentResult = null;
        CurrentContext = null;
        StateChanged?.Invoke();
    }
}
