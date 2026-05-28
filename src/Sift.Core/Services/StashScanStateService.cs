using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class StashScanStateService : IStashScanStateService
{
    public StashScanProgress CurrentProgress { get; private set; } = new();
    public event Action? StateChanged;

    public void UpdateProgress(StashScanProgress progress)
    {
        CurrentProgress = progress;
        StateChanged?.Invoke();
    }

    public void Reset()
    {
        CurrentProgress = new StashScanProgress();
        StateChanged?.Invoke();
    }
}
