namespace Sift.Core.Interfaces;

public sealed record MemoryReaderSettings(bool Enabled, DateTimeOffset? RiskAcknowledgedAt)
{
    public bool CanReadMemory => Enabled && RiskAcknowledgedAt.HasValue;
}

public static class MemoryReaderSettingKeys
{
    public const string Enabled = "MemoryReader.Enabled";
    public const string RiskAcknowledgedAt = "MemoryReader.RiskAcknowledgedAt";
}

public interface IMemoryReaderSettingsService
{
    MemoryReaderSettings Current { get; }
    bool IsMemoryReadingEnabled { get; }
    event Action<MemoryReaderSettings>? Changed;
    Task<MemoryReaderSettings> LoadAsync(CancellationToken ct = default);
    Task<MemoryReaderSettings> SetMemoryReadingEnabledAsync(bool enabled, CancellationToken ct = default);
}
