using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IClipboardMonitorService
{
    bool IsCapturing { get; }
    IReadOnlyList<CapturedItem> CapturedItems { get; }
    event Action? ItemCaptured;
    event Action? StateChanged;
    void Start();
    void Stop();
    void Clear();
    void Remove(string rawTextHash);
    void SuppressNext();
}

public record CapturedItem
{
    public required ParsedItem Item { get; init; }
    public required string RawText { get; init; }
    public required string RawTextHash { get; init; }
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
}
