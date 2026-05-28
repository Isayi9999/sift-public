using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;
using Sift.Data.Entities;

namespace Sift.Data.Services;

public sealed class MemoryReaderSettingsService : IMemoryReaderSettingsService
{
    private readonly IDbContextFactory<SiftDbContext> _dbFactory;
    private readonly object _lock = new();
    private MemoryReaderSettings _current = new(false, null);
    private bool _loaded;

    public MemoryReaderSettingsService(IDbContextFactory<SiftDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public MemoryReaderSettings Current => EnsureLoaded();

    public bool IsMemoryReadingEnabled => Current.CanReadMemory;

    public event Action<MemoryReaderSettings>? Changed;

    public async Task<MemoryReaderSettings> LoadAsync(CancellationToken ct = default)
    {
        var settings = await LoadFromDatabaseAsync(ct);
        lock (_lock)
        {
            _current = settings;
            _loaded = true;
        }

        return settings;
    }

    public async Task<MemoryReaderSettings> SetMemoryReadingEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        var acknowledgedAt = enabled
            ? DateTimeOffset.UtcNow
            : Current.RiskAcknowledgedAt;

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        await db.Database.EnsureCreatedAsync(ct);

        await SaveSettingAsync(db, MemoryReaderSettingKeys.Enabled, enabled ? "true" : "false", ct);
        if (acknowledgedAt.HasValue)
        {
            await SaveSettingAsync(
                db,
                MemoryReaderSettingKeys.RiskAcknowledgedAt,
                acknowledgedAt.Value.ToString("O", CultureInfo.InvariantCulture),
                ct);
        }

        await db.SaveChangesAsync(ct);

        var updated = new MemoryReaderSettings(enabled, acknowledgedAt);
        lock (_lock)
        {
            _current = updated;
            _loaded = true;
        }

        Changed?.Invoke(updated);
        return updated;
    }

    private MemoryReaderSettings EnsureLoaded()
    {
        lock (_lock)
        {
            if (_loaded)
                return _current;
        }

        var loaded = LoadFromDatabaseAsync(CancellationToken.None).GetAwaiter().GetResult();
        lock (_lock)
        {
            if (!_loaded)
            {
                _current = loaded;
                _loaded = true;
            }

            return _current;
        }
    }

    private async Task<MemoryReaderSettings> LoadFromDatabaseAsync(CancellationToken ct)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct);
            await db.Database.EnsureCreatedAsync(ct);

            var keys = new[] { MemoryReaderSettingKeys.Enabled, MemoryReaderSettingKeys.RiskAcknowledgedAt };
            var values = await db.Settings
                .AsNoTracking()
                .Where(s => keys.Contains(s.Key))
                .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.Ordinal, ct);

            var enabled = values.TryGetValue(MemoryReaderSettingKeys.Enabled, out var enabledValue) &&
                string.Equals(enabledValue, "true", StringComparison.OrdinalIgnoreCase);

            DateTimeOffset? acknowledgedAt = null;
            if (values.TryGetValue(MemoryReaderSettingKeys.RiskAcknowledgedAt, out var acknowledgedValue) &&
                DateTimeOffset.TryParse(
                    acknowledgedValue,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var parsed))
            {
                acknowledgedAt = parsed;
            }

            return new MemoryReaderSettings(enabled, acknowledgedAt);
        }
        catch
        {
            return new MemoryReaderSettings(false, null);
        }
    }

    private static async Task SaveSettingAsync(SiftDbContext db, string key, string value, CancellationToken ct)
    {
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is not null)
        {
            setting.Value = value;
            return;
        }

        db.Settings.Add(new SettingEntity { Key = key, Value = value });
    }
}
