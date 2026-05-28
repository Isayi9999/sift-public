using Sift.Core.Interfaces;

namespace Sift.Core.Services;

public sealed class PermissionedGameMemoryReader : IGameMemoryReader
{
    private readonly IMemoryReaderSettingsService _settings;
    private readonly IGameMemoryReader _inner;

    public PermissionedGameMemoryReader(IMemoryReaderSettingsService settings, IGameMemoryReader inner)
    {
        _settings = settings;
        _inner = inner;
        _settings.Changed += OnSettingsChanged;
    }

    public bool IsConnected => CanReadMemory && _inner.IsConnected;

    public GameXpReading? ReadXpData() => CanReadMemory ? _inner.ReadXpData() : null;

    public GameAreaData? ReadAreaData() => CanReadMemory ? _inner.ReadAreaData() : null;

    public GameMapCompletionReading? ReadMapCompletion() => CanReadMemory ? _inner.ReadMapCompletion() : null;

    public IReadOnlyList<GameMapMod>? ReadMapMods() => CanReadMemory ? _inner.ReadMapMods() : null;

    public IReadOnlyList<GameInventoryItem>? ReadCachedInventoryItems() =>
        CanReadMemory ? _inner.ReadCachedInventoryItems() : null;

    public IReadOnlyList<GameInventoryItem>? ReadInventoryItems() =>
        CanReadMemory ? _inner.ReadInventoryItems() : null;

    public Task<bool> TryConnectAsync() =>
        CanReadMemory ? _inner.TryConnectAsync() : Task.FromResult(false);

    public void Disconnect() => _inner.Disconnect();

    public void InvalidatePlayerCache()
    {
        if (CanReadMemory)
            _inner.InvalidatePlayerCache();
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _inner.Dispose();
    }

    private bool CanReadMemory => _settings.IsMemoryReadingEnabled;

    private void OnSettingsChanged(MemoryReaderSettings settings)
    {
        if (!settings.CanReadMemory)
            _inner.Disconnect();
    }
}
