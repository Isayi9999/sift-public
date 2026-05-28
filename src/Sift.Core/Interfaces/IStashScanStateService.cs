using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IStashScanStateService
{
    StashScanProgress CurrentProgress { get; }
    event Action? StateChanged;

    void UpdateProgress(StashScanProgress progress);
    void Reset();
}
