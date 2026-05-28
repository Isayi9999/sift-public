using System.Security.Cryptography;
using System.Text;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class ClipboardCaptureProcessor
{
    private readonly IItemParser _itemParser;
    private readonly List<CapturedItem> _items = [];
    private readonly HashSet<string> _seenHashes = [];
    private IReadOnlyList<CapturedItem>? _snapshot;
    private long _suppressUntilTicks;
    private static readonly long SuppressWindowTicks = TimeSpan.FromMilliseconds(500).Ticks;

    public ClipboardCaptureProcessor(IItemParser itemParser)
    {
        _itemParser = itemParser;
    }

    public IReadOnlyList<CapturedItem> Items => _snapshot ??= _items.ToList().AsReadOnly();

    public bool TryCapture(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (DateTimeOffset.UtcNow.Ticks < _suppressUntilTicks) return false;

        var hash = ComputeHash(text);
        if (_seenHashes.Contains(hash)) return false;

        var parsed = _itemParser.Parse(text);
        if (parsed is null) return false;

        _items.Add(new CapturedItem { Item = parsed, RawText = text, RawTextHash = hash });
        _seenHashes.Add(hash);
        _snapshot = null;
        return true;
    }

    public void Suppress()
    {
        _suppressUntilTicks = DateTimeOffset.UtcNow.Ticks + SuppressWindowTicks;
    }

    public void Clear()
    {
        _items.Clear();
        _seenHashes.Clear();
        _snapshot = null;
    }

    public bool Remove(string rawTextHash)
    {
        var idx = _items.FindIndex(i => i.RawTextHash == rawTextHash);
        if (idx < 0) return false;

        _items.RemoveAt(idx);
        _seenHashes.Remove(rawTextHash);
        _snapshot = null;
        return true;
    }

    internal static string ComputeHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes);
    }
}
