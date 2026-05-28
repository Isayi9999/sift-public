using Sift.Core.Interfaces;

namespace Sift.Core.Services;

public sealed class NullGameMemoryReader : IGameMemoryReader
{
    public bool IsConnected => false;
    public GameXpReading? ReadXpData() => null;
    public GameAreaData? ReadAreaData() => null;
    public GameMapCompletionReading? ReadMapCompletion() => null;
    public IReadOnlyList<GameMapMod>? ReadMapMods() => null;
    public IReadOnlyList<GameInventoryItem>? ReadCachedInventoryItems() => null;
    public IReadOnlyList<GameInventoryItem>? ReadInventoryItems() => null;
    public Task<bool> TryConnectAsync() => Task.FromResult(false);
    public void Disconnect() { }
    public void InvalidatePlayerCache() { }
    public void Dispose() { }
}
