using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IXpTrackingService
{
    bool IsTracking { get; }
    bool IsGameConnected { get; }
    string? ActiveCharacter { get; }
    string? CurrentZone { get; }
    int CurrentAreaLevel { get; }
    bool CurrentMapCompleted { get; }
    IReadOnlyList<GameMapMod>? CurrentMapMods { get; }
    XpSessionState? CurrentSession { get; }
    string? CurrentSessionLabel { get; }
    IReadOnlyList<ActivityEvent> Events { get; }

    Task StartTrackingAsync(string characterName, string? sessionLabel = null, CancellationToken ct = default);
    Task StartNewSessionAsync(string? sessionLabel = null, CancellationToken ct = default);
    Task SetCurrentSessionLabelAsync(string? sessionLabel, CancellationToken ct = default);
    Task RenameSessionAsync(int sessionId, string? sessionLabel, CancellationToken ct = default);
    void StopTracking();
    Task<IReadOnlyList<ZoneXpSummary>> GetZoneStatsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SessionSummary>> GetSessionHistoryAsync(string characterName, CancellationToken ct = default);
    Task<IReadOnlyList<ZoneXpSummary>> GetAllTimeZoneStatsAsync(string characterName, CancellationToken ct = default);
    Task<IReadOnlyList<ModEffectiveness>> GetModEffectivenessAsync(string characterName, CancellationToken ct = default);
    Task<IReadOnlyList<MapTierEntry>> GetMapTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default);
    Task<IReadOnlyList<LevelTierEntry>> GetLevelTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default);
    Task<IReadOnlyList<ModTierEntry>> GetModTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default);
    Task<IReadOnlyList<int>> GetAvailableDeltasAsync(string characterName, CancellationToken ct = default);
    int CurrentLevelDelta { get; }
    Task<Dictionary<string, IReadOnlyList<ZoneVisitMods>>> GetZoneModsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<MapRunSummary>> GetMapRunsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SessionLootSummary>> GetSessionLootAsync(string characterName, CancellationToken ct = default);
    Task<IReadOnlyList<UnknownInventoryItemObservation>> GetUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default);
    Task ClearUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default);
    Task DeleteMapRunAsync(MapRunSummary run, CancellationToken ct = default);

    event Action<XpSessionState>? SessionUpdated;
    event Action<ActivityEvent>? ActivityOccurred;
}
