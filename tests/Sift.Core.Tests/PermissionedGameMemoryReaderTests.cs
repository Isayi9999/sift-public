using Sift.Core.Interfaces;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class PermissionedGameMemoryReaderTests
{
    [Fact]
    public async Task DisabledReader_DoesNotDelegateConnectOrReads()
    {
        var settings = new StubMemoryReaderSettingsService(false);
        var inner = new StubGameMemoryReader();
        using var reader = new PermissionedGameMemoryReader(settings, inner);

        var connected = await reader.TryConnectAsync();

        Assert.False(connected);
        Assert.False(reader.IsConnected);
        Assert.Null(reader.ReadXpData());
        Assert.Equal(0, inner.ConnectCalls);
        Assert.Equal(0, inner.ReadXpCalls);
    }

    [Fact]
    public async Task EnabledReader_DelegatesConnectAndReads()
    {
        var settings = new StubMemoryReaderSettingsService(true);
        var inner = new StubGameMemoryReader { IsConnectedValue = true };
        using var reader = new PermissionedGameMemoryReader(settings, inner);

        var connected = await reader.TryConnectAsync();
        var xp = reader.ReadXpData();

        Assert.True(connected);
        Assert.True(reader.IsConnected);
        Assert.Equal(new GameXpReading(123, 12), xp);
        Assert.Equal(1, inner.ConnectCalls);
        Assert.Equal(1, inner.ReadXpCalls);
    }

    [Fact]
    public async Task DisablingSettings_DisconnectsInnerReader()
    {
        var settings = new StubMemoryReaderSettingsService(true);
        var inner = new StubGameMemoryReader { IsConnectedValue = true };
        using var reader = new PermissionedGameMemoryReader(settings, inner);

        await settings.SetMemoryReadingEnabledAsync(false);

        Assert.Equal(1, inner.DisconnectCalls);
        Assert.False(reader.IsConnected);
    }

    private sealed class StubMemoryReaderSettingsService : IMemoryReaderSettingsService
    {
        public StubMemoryReaderSettingsService(bool enabled)
        {
            Current = new MemoryReaderSettings(enabled, enabled ? DateTimeOffset.UtcNow : null);
        }

        public MemoryReaderSettings Current { get; private set; }
        public bool IsMemoryReadingEnabled => Current.CanReadMemory;
        public event Action<MemoryReaderSettings>? Changed;

        public Task<MemoryReaderSettings> LoadAsync(CancellationToken ct = default) => Task.FromResult(Current);

        public Task<MemoryReaderSettings> SetMemoryReadingEnabledAsync(bool enabled, CancellationToken ct = default)
        {
            Current = new MemoryReaderSettings(enabled, enabled ? DateTimeOffset.UtcNow : Current.RiskAcknowledgedAt);
            Changed?.Invoke(Current);
            return Task.FromResult(Current);
        }
    }

    private sealed class StubGameMemoryReader : IGameMemoryReader
    {
        public int ConnectCalls { get; private set; }
        public int ReadXpCalls { get; private set; }
        public int DisconnectCalls { get; private set; }
        public bool IsConnectedValue { get; set; }
        public bool IsConnected => IsConnectedValue;

        public GameXpReading? ReadXpData()
        {
            ReadXpCalls++;
            return new GameXpReading(123, 12);
        }

        public GameAreaData? ReadAreaData() => null;
        public GameMapCompletionReading? ReadMapCompletion() => null;
        public IReadOnlyList<GameMapMod>? ReadMapMods() => null;
        public IReadOnlyList<GameInventoryItem>? ReadCachedInventoryItems() => null;
        public IReadOnlyList<GameInventoryItem>? ReadInventoryItems() => null;

        public Task<bool> TryConnectAsync()
        {
            ConnectCalls++;
            return Task.FromResult(IsConnectedValue);
        }

        public void Disconnect()
        {
            DisconnectCalls++;
            IsConnectedValue = false;
        }

        public void InvalidatePlayerCache() { }
        public void Dispose() { }
    }
}
