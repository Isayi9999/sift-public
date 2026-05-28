using Sift.Core.Models;
using Sift.Core.Services;

namespace Sift.Core.Interfaces;

public record ZoneXpSummary(string ZoneName, int AreaLevel, int VisitCount, long TotalXpGained, double TotalSeconds, int Deaths)
{
    public double XpPerHour => TotalSeconds > 0 ? TotalXpGained / (TotalSeconds / 3600.0) : 0;
}

public record SessionSummary(
    int Id,
    string CharacterName,
    string League,
    int StartLevel,
    int EndLevel,
    long XpGained,
    int Deaths,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int ZonesVisited,
    string? Label = null)
{
    public TimeSpan Duration => (EndedAt ?? DateTimeOffset.UtcNow) - StartedAt;
    public double XpPerHour => Duration.TotalSeconds > 0 ? XpGained / (Duration.TotalSeconds / 3600.0) : 0;
}

public record ModEffectiveness(string ModName, int VisitCount, double AvgXpPerHour, int TotalDeaths);

public enum Tier { SPlus, S, A, B, C, D }

public record ZoneVisitMods(DateTimeOffset EnteredAt, long XpGained, IReadOnlyList<GameMapMod> Mods);
public record ZoneCurrencyDeltas(DateTimeOffset EnteredAt, IReadOnlyList<GameInventoryDelta> Deltas);
public record UnknownInventoryItemHit(
    string CharacterName,
    string League,
    string? ZoneName,
    int AreaLevel,
    string ItemId,
    string DisplayName,
    int StackSize,
    int? QuantityDelta,
    DateTimeOffset ObservedAt);

public record UnknownInventoryItemObservation(
    int Id,
    string CharacterName,
    string League,
    string? ZoneName,
    int AreaLevel,
    string ItemId,
    string DisplayName,
    int StackSize,
    int? LastQuantityDelta,
    int TotalQuantityDelta,
    int ObservationCount,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt);

public record SessionLootSummary(
    int SessionId,
    string CharacterName,
    string League,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int Maps,
    IReadOnlyList<GameInventoryDelta> Deltas,
    string? Label = null)
{
    public TimeSpan Duration => (EndedAt ?? DateTimeOffset.UtcNow) - StartedAt;
    public int TotalPositiveItems => Deltas.Where(d => d.QuantityDelta > 0).Sum(d => d.QuantityDelta);
    public int NetItems => Deltas.Sum(d => d.QuantityDelta);
}

public record MapRunSummary(
    string ZoneName, int AreaLevel, long InstanceId,
    int Entries, long TotalXpGained, double TotalSeconds, int Deaths,
    DateTimeOffset FirstEnteredAt, IReadOnlyList<GameMapMod> Mods, int PlayerLevel = 0,
    bool Completed = false, DateTimeOffset? CompletedAt = null, IReadOnlyList<GameInventoryDelta>? CurrencyDeltas = null)
{
    public double XpPerHour => TotalSeconds > 0 ? TotalXpGained / (TotalSeconds / 3600.0) : 0;
    public double NormalizedXpPerHour => PlayerLevel > 0
        ? Poe2XpTable.NormalizeXpPerHour(XpPerHour, PlayerLevel, AreaLevel)
        : XpPerHour;
    public double JuiceMultiplier => JuiceScoreCalculator.CalculateMultiplier(Mods);
    public double JuiceScore => JuiceScoreCalculator.Calculate(Mods);
    public double AdjustedXpPerHour => XpPerHour / JuiceMultiplier;
}

public record MapTierEntry(string ZoneName, int VisitCount, double AvgXpPerHour, double NormalizedXpPerHour, int TotalDeaths, Tier Tier);
public record LevelTierEntry(int AreaLevel, int VisitCount, double AvgXpPerHour, double NormalizedXpPerHour, int TotalDeaths, Tier Tier);
public record ModTierEntry(string ModName, int VisitCount, double AvgXpPerHour, double NormalizedXpPerHour, double XpDeltaPercent, int TotalDeaths, Tier Tier, ModXpRelevance XpRelevance = ModXpRelevance.Neutral);

public interface IXpTrackingRepository
{
    Task<int> CreateSessionAsync(string characterName, string league, int startLevel, long startXp, DateTimeOffset startedAt, string? label = null, CancellationToken ct = default);
    Task UpdateSessionLabelAsync(int sessionId, string? label, CancellationToken ct = default);
    Task CloseSessionAsync(int sessionId, int endLevel, long endXp, int deaths, DateTimeOffset endedAt, CancellationToken ct = default);
    Task AddSnapshotAsync(int sessionId, long experience, int level, string? zone, DateTimeOffset timestamp, CancellationToken ct = default);
    Task AddLevelUpAsync(int sessionId, int level, long experience, DateTimeOffset timestamp, CancellationToken ct = default);

    Task<int> OpenZoneVisitAsync(int sessionId, string zoneName, int areaLevel, int playerLevel, long entryXp, long instanceId, DateTimeOffset enteredAt, CancellationToken ct = default);
    Task CloseZoneVisitAsync(int zoneVisitId, long exitXp, int deaths, DateTimeOffset exitedAt, CancellationToken ct = default);
    Task MarkZoneVisitCompletedAsync(int zoneVisitId, DateTimeOffset completedAt, CancellationToken ct = default);
    Task UpdateZoneVisitInstanceIdAsync(int zoneVisitId, long instanceId, CancellationToken ct = default);
    Task DeleteZoneVisitsByInstanceAsync(string characterName, long instanceId, DateTimeOffset firstEnteredAt, CancellationToken ct = default);
    Task AddZoneMapModsAsync(int zoneVisitId, IReadOnlyList<GameMapMod> mods, CancellationToken ct = default);
    Task AddZoneCurrencyDeltasAsync(int zoneVisitId, IReadOnlyList<GameInventoryDelta> deltas, CancellationToken ct = default);
    Task AddUnknownInventoryItemsAsync(IReadOnlyList<UnknownInventoryItemHit> hits, CancellationToken ct = default);
    Task<IReadOnlyList<ZoneXpSummary>> GetTopZonesByXpRateAsync(int sessionId, int limit = 10, CancellationToken ct = default);

    Task<IReadOnlyList<SessionSummary>> GetSessionHistoryAsync(string characterName, int limit = 20, CancellationToken ct = default);
    Task<IReadOnlyList<ZoneXpSummary>> GetAllTimeZoneStatsAsync(string characterName, int limit = 15, CancellationToken ct = default);
    Task<IReadOnlyList<ModEffectiveness>> GetModEffectivenessAsync(string characterName, int limit = 20, CancellationToken ct = default);

    Task<IReadOnlyList<MapTierEntry>> GetMapTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default);
    Task<IReadOnlyList<LevelTierEntry>> GetLevelTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default);
    Task<IReadOnlyList<ModTierEntry>> GetModTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default);
    Task<IReadOnlyList<int>> GetAvailableDeltasAsync(string characterName, CancellationToken ct = default);
    Task<Dictionary<string, IReadOnlyList<ZoneVisitMods>>> GetZoneVisitModsAsync(string characterName, CancellationToken ct = default);
    Task<IReadOnlyList<MapRunSummary>> GetMapRunsAsync(string characterName, int limit = 50, CancellationToken ct = default);
    Task<IReadOnlyList<SessionLootSummary>> GetSessionLootAsync(string characterName, int limit = 30, CancellationToken ct = default);
    Task<IReadOnlyList<UnknownInventoryItemObservation>> GetUnknownInventoryItemsAsync(string? characterName = null, int limit = 100, CancellationToken ct = default);
    Task ClearUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default);
}
