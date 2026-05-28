using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Sift.Data.Entities;
using static Sift.Core.Models.Poe2XpTable;

namespace Sift.Data.Repositories;

public class XpTrackingRepository : IXpTrackingRepository
{
    private readonly IDbContextFactory<SiftDbContext> _contextFactory;
    private bool _tableEnsured;

    public XpTrackingRepository(IDbContextFactory<SiftDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<int> CreateSessionAsync(string characterName, string league, int startLevel, long startXp, DateTimeOffset startedAt, string? label = null, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = new XpSessionEntity
        {
            CharacterName = characterName,
            League = league,
            Label = NormalizeSessionLabel(label),
            StartLevel = startLevel,
            EndLevel = startLevel,
            StartXp = startXp,
            EndXp = startXp,
            Deaths = 0,
            StartedAt = startedAt
        };

        db.XpSessions.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task UpdateSessionLabelAsync(int sessionId, string? label, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.XpSessions.FindAsync([sessionId], ct);
        if (entity is null) return;

        entity.Label = NormalizeSessionLabel(label);
        await db.SaveChangesAsync(ct);
    }

    public async Task CloseSessionAsync(int sessionId, int endLevel, long endXp, int deaths, DateTimeOffset endedAt, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.XpSessions.FindAsync([sessionId], ct);
        if (entity is null) return;

        entity.EndLevel = endLevel;
        entity.EndXp = endXp;
        entity.Deaths = deaths;
        entity.EndedAt = endedAt;
        await db.SaveChangesAsync(ct);
    }

    public async Task AddSnapshotAsync(int sessionId, long experience, int level, string? zone, DateTimeOffset timestamp, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        db.XpSnapshots.Add(new XpSnapshotEntity
        {
            SessionId = sessionId,
            Experience = experience,
            Level = level,
            Zone = zone,
            Timestamp = timestamp
        });

        var session = await db.XpSessions.FindAsync([sessionId], ct);
        if (session is not null && session.EndedAt is null)
        {
            session.EndXp = experience;
            session.EndLevel = level;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task AddLevelUpAsync(int sessionId, int level, long experience, DateTimeOffset timestamp, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        db.LevelUps.Add(new LevelUpEntity
        {
            SessionId = sessionId,
            Level = level,
            Experience = experience,
            Timestamp = timestamp
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> OpenZoneVisitAsync(int sessionId, string zoneName, int areaLevel, int playerLevel, long entryXp, long instanceId, DateTimeOffset enteredAt, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = new ZoneVisitEntity
        {
            SessionId = sessionId,
            ZoneName = zoneName,
            AreaLevel = areaLevel,
            PlayerLevel = playerLevel,
            InstanceId = instanceId,
            EntryXp = entryXp,
            Deaths = 0,
            EnteredAt = enteredAt
        };

        db.ZoneVisits.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task CloseZoneVisitAsync(int zoneVisitId, long exitXp, int deaths, DateTimeOffset exitedAt, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.ZoneVisits.FindAsync([zoneVisitId], ct);
        if (entity is null) return;

        entity.ExitXp = exitXp;
        entity.Deaths = deaths;
        entity.ExitedAt = exitedAt;

        var session = await db.XpSessions.FindAsync([entity.SessionId], ct);
        if (session is not null && session.EndedAt is null)
        {
            var priorDeaths = await db.ZoneVisits
                .Where(v => v.SessionId == entity.SessionId && v.Id != entity.Id && v.ExitedAt.HasValue)
                .SumAsync(v => v.Deaths, ct);

            session.EndXp = exitXp;
            session.Deaths = priorDeaths + deaths;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task MarkZoneVisitCompletedAsync(int zoneVisitId, DateTimeOffset completedAt, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.ZoneVisits.FindAsync([zoneVisitId], ct);
        if (entity is null || entity.Completed) return;

        entity.Completed = true;
        entity.CompletedAt = completedAt;
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateZoneVisitInstanceIdAsync(int zoneVisitId, long instanceId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var entity = await db.ZoneVisits.FindAsync([zoneVisitId], ct);
        if (entity is null) return;

        entity.InstanceId = instanceId;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteZoneVisitsByInstanceAsync(string characterName, long instanceId, DateTimeOffset firstEnteredAt, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var sessionIds = await db.XpSessions
            .Where(s => s.CharacterName == characterName)
            .Select(s => s.Id)
            .ToListAsync(ct);

        List<ZoneVisitEntity> visits;
        if (instanceId != 0)
        {
            visits = await db.ZoneVisits
                .Where(v => sessionIds.Contains(v.SessionId) && v.InstanceId == instanceId)
                .ToListAsync(ct);
        }
        else
        {
            // Legacy InstanceId=0: match by entered time
            visits = await db.ZoneVisits
                .Where(v => sessionIds.Contains(v.SessionId) && v.InstanceId == 0 && v.EnteredAt == firstEnteredAt)
                .ToListAsync(ct);
        }

        if (visits.Count == 0) return;

        var visitIds = visits.Select(v => v.Id).ToHashSet();
        var mods = await db.ZoneMapMods
            .Where(m => visitIds.Contains(m.ZoneVisitId))
            .ToListAsync(ct);
        var deltas = await db.ZoneCurrencyDeltas
            .Where(d => visitIds.Contains(d.ZoneVisitId))
            .ToListAsync(ct);

        db.ZoneMapMods.RemoveRange(mods);
        db.ZoneCurrencyDeltas.RemoveRange(deltas);
        db.ZoneVisits.RemoveRange(visits);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ZoneXpSummary>> GetTopZonesByXpRateAsync(int sessionId, int limit = 10, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var visits = await db.ZoneVisits
            .AsNoTracking()
            .Where(v => v.SessionId == sessionId && v.ExitXp.HasValue && v.ExitedAt.HasValue)
            .ToListAsync(ct);

        return visits
            .Where(v => !ZoneClassifier.IsTownOrHideout(v.ZoneName))
            .GroupBy(v => (v.ZoneName, v.AreaLevel))
            .Select(g =>
            {
                var totalXp = g.Sum(v => Math.Max(0, v.ExitXp!.Value - v.EntryXp));
                var totalSeconds = g.Sum(v => (v.ExitedAt!.Value - v.EnteredAt).TotalSeconds);
                var deaths = g.Sum(v => v.Deaths);
                return new ZoneXpSummary(g.Key.ZoneName, g.Key.AreaLevel, g.Count(), totalXp, totalSeconds, deaths);
            })
            .Where(z => z.TotalXpGained > 0)
            .OrderByDescending(z => z.XpPerHour)
            .Take(limit)
            .ToList();
    }

    public async Task<IReadOnlyList<SessionSummary>> GetSessionHistoryAsync(string characterName, int limit = 20, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var sessions = (await db.XpSessions
            .AsNoTracking()
            .Where(s => s.CharacterName == characterName)
            .OrderByDescending(s => s.Id)
            .Take(limit)
            .ToListAsync(ct))
            .OrderByDescending(s => s.StartedAt)
            .ToList();

        var sessionIds = sessions.Select(s => s.Id).ToArray();
        if (sessionIds.Length == 0)
            return [];

        var zoneCounts = await db.ZoneVisits
            .AsNoTracking()
            .Where(v => sessionIds.Contains(v.SessionId))
            .GroupBy(v => v.SessionId)
            .Select(g => new { SessionId = g.Key, Count = g.Select(v => v.ZoneName).Distinct().Count() })
            .ToListAsync(ct);

        var zoneCountMap = zoneCounts.ToDictionary(x => x.SessionId, x => x.Count);

        var snapshotTimes = await db.XpSnapshots
            .AsNoTracking()
            .Where(x => sessionIds.Contains(x.SessionId))
            .Select(x => new { x.SessionId, x.Timestamp })
            .ToListAsync(ct);

        var zoneExitTimes = await db.ZoneVisits
            .AsNoTracking()
            .Where(v => sessionIds.Contains(v.SessionId) && v.ExitedAt.HasValue)
            .Select(v => new { v.SessionId, ExitedAt = v.ExitedAt!.Value })
            .ToListAsync(ct);

        var lastActivityMap = snapshotTimes
            .Select(x => (x.SessionId, x.Timestamp))
            .Concat(zoneExitTimes.Select(x => (x.SessionId, Timestamp: x.ExitedAt)))
            .GroupBy(x => x.SessionId)
            .ToDictionary(g => g.Key, g => g.Max(x => x.Timestamp));

        return sessions.Select(s => new SessionSummary(
            s.Id,
            s.CharacterName,
            s.League,
            s.StartLevel,
            s.EndLevel,
            Math.Max(0, s.EndXp - s.StartXp),
            s.Deaths,
            s.StartedAt,
            s.EndedAt ?? (lastActivityMap.TryGetValue(s.Id, out var lastActivity) && lastActivity > s.StartedAt ? lastActivity : null),
            zoneCountMap.GetValueOrDefault(s.Id, 0),
            s.Label
        )).ToList();
    }

    public async Task<IReadOnlyList<ZoneXpSummary>> GetAllTimeZoneStatsAsync(string characterName, int limit = 15, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var visits = await LoadCompletedVisitsAsync(db, characterName, levelDelta: null, ct);

        return visits
            .GroupBy(v => (v.ZoneName, v.AreaLevel))
            .Select(g =>
            {
                var totalXp = g.Sum(v => Math.Max(0, v.ExitXp!.Value - v.EntryXp));
                var totalSeconds = g.Sum(v => (v.ExitedAt!.Value - v.EnteredAt).TotalSeconds);
                var deaths = g.Sum(v => v.Deaths);
                return new ZoneXpSummary(g.Key.ZoneName, g.Key.AreaLevel, g.Count(), totalXp, totalSeconds, deaths);
            })
            .Where(z => z.TotalXpGained > 0)
            .OrderByDescending(z => z.XpPerHour)
            .Take(limit)
            .ToList();
    }

    public async Task AddZoneMapModsAsync(int zoneVisitId, IReadOnlyList<GameMapMod> mods, CancellationToken ct = default)
    {
        if (mods.Count == 0) return;

        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        foreach (var normalized in MapStatCatalog.NormalizeAll(mods))
        {
            db.ZoneMapMods.Add(new ZoneMapModEntity
            {
                ZoneVisitId = zoneVisitId,
                ModName = normalized.ModName,
                ModGroup = normalized.ModGroup,
                StatId = normalized.StatId,
                Value = normalized.Value
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task AddZoneCurrencyDeltasAsync(int zoneVisitId, IReadOnlyList<GameInventoryDelta> deltas, CancellationToken ct = default)
    {
        if (deltas.Count == 0) return;

        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var existing = await db.ZoneCurrencyDeltas
            .Where(d => d.ZoneVisitId == zoneVisitId)
            .ToListAsync(ct);
        db.ZoneCurrencyDeltas.RemoveRange(existing);

        foreach (var delta in deltas)
        {
            db.ZoneCurrencyDeltas.Add(new ZoneCurrencyDeltaEntity
            {
                ZoneVisitId = zoneVisitId,
                ItemId = delta.ItemId,
                DisplayName = delta.DisplayName,
                QuantityDelta = delta.QuantityDelta
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task AddUnknownInventoryItemsAsync(IReadOnlyList<UnknownInventoryItemHit> hits, CancellationToken ct = default)
    {
        if (hits.Count == 0) return;

        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        foreach (var group in hits
                     .Where(h => !string.IsNullOrWhiteSpace(h.ItemId))
                     .GroupBy(h => new
                     {
                         h.CharacterName,
                         h.League,
                         ZoneName = h.ZoneName ?? "",
                         h.ItemId
                     })
                     .Select(g => new
                     {
                         g.Key.CharacterName,
                         g.Key.League,
                         g.Key.ZoneName,
                         g.Key.ItemId,
                         DisplayName = g.Last().DisplayName,
                         AreaLevel = g.Last().AreaLevel,
                         StackSize = g.Sum(h => Math.Max(0, h.StackSize)),
                         LastQuantityDelta = g.LastOrDefault(h => h.QuantityDelta.HasValue)?.QuantityDelta,
                         TotalQuantityDelta = g.Sum(h => h.QuantityDelta ?? 0),
                         FirstSeenAt = g.Min(h => h.ObservedAt),
                         LastSeenAt = g.Max(h => h.ObservedAt),
                         Count = g.Count()
                     }))
        {
            var existing = await db.UnknownInventoryItems
                .FirstOrDefaultAsync(x =>
                    x.CharacterName == group.CharacterName &&
                    x.League == group.League &&
                    x.ZoneName == group.ZoneName &&
                    x.ItemId == group.ItemId, ct);

            if (existing is null)
            {
                db.UnknownInventoryItems.Add(new UnknownInventoryItemEntity
                {
                    CharacterName = group.CharacterName,
                    League = group.League,
                    ZoneName = group.ZoneName,
                    AreaLevel = group.AreaLevel,
                    ItemId = group.ItemId,
                    DisplayName = group.DisplayName,
                    StackSize = group.StackSize,
                    LastQuantityDelta = group.LastQuantityDelta,
                    TotalQuantityDelta = group.TotalQuantityDelta,
                    ObservationCount = group.Count,
                    FirstSeenAt = group.FirstSeenAt,
                    LastSeenAt = group.LastSeenAt
                });
            }
            else
            {
                existing.DisplayName = group.DisplayName;
                existing.AreaLevel = group.AreaLevel;
                existing.StackSize = group.StackSize;
                if (group.LastQuantityDelta.HasValue)
                    existing.LastQuantityDelta = group.LastQuantityDelta;
                existing.TotalQuantityDelta += group.TotalQuantityDelta;
                existing.ObservationCount += group.Count;
                if (group.FirstSeenAt < existing.FirstSeenAt)
                    existing.FirstSeenAt = group.FirstSeenAt;
                if (group.LastSeenAt > existing.LastSeenAt)
                    existing.LastSeenAt = group.LastSeenAt;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ModEffectiveness>> GetModEffectivenessAsync(string characterName, int limit = 20, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var completedVisits = await LoadCompletedVisitsAsync(db, characterName, levelDelta: null, ct);

        var visitIds = completedVisits.Select(v => v.Id).ToHashSet();

        var allMods = await db.ZoneMapMods
            .AsNoTracking()
            .Where(m => visitIds.Contains(m.ZoneVisitId))
            .ToListAsync(ct);

        if (allMods.Count == 0) return [];

        var visitLookup = completedVisits.ToDictionary(v => v.Id);

        var normalizedMods = allMods
            .GroupBy(m => m.ZoneVisitId)
            .SelectMany(g => MapStatCatalog.NormalizeAll(g.Select(m => new GameMapMod(m.ModName, m.ModGroup, m.StatId, m.Value)))
                .Select(mod => (ZoneVisitId: g.Key, Mod: mod)))
            .ToList();

        return normalizedMods
            .GroupBy(m => m.Mod.ModName)
            .Select(g =>
            {
                var modVisitIds = g.Select(m => m.ZoneVisitId).Distinct().ToList();
                var modVisits = modVisitIds
                    .Where(visitLookup.ContainsKey)
                    .Select(id => visitLookup[id])
                    .ToList();

                if (modVisits.Count == 0) return null;

                var xpRates = modVisits
                    .Select(v =>
                    {
                        var xpGained = Math.Max(0, v.ExitXp!.Value - v.EntryXp);
                        var seconds = (v.ExitedAt!.Value - v.EnteredAt).TotalSeconds;
                        return seconds > 0 ? xpGained / (seconds / 3600.0) : 0;
                    })
                    .Where(r => r > 0)
                    .ToList();

                if (xpRates.Count == 0) return null;

                return new ModEffectiveness(
                    g.Key,
                    modVisits.Count,
                    xpRates.Average(),
                    modVisits.Sum(v => v.Deaths));
            })
            .Where(m => m is not null)
            .OrderByDescending(m => m!.AvgXpPerHour)
            .Take(limit)
            .ToList()!;
    }

    private const int MinVisitsForTier = 3;

    public static Tier AssignTier(int rank, int total)
    {
        if (total == 0) return Tier.D;
        var pct = (double)rank / total;
        return pct switch
        {
            <= 0.05 => Tier.SPlus,
            <= 0.10 => Tier.S,
            <= 0.30 => Tier.A,
            <= 0.60 => Tier.B,
            <= 0.85 => Tier.C,
            _ => Tier.D
        };
    }

    private async Task<List<ZoneVisitEntity>> LoadCompletedVisitsAsync(SiftDbContext db, string characterName, int? levelDelta, CancellationToken ct)
    {
        var query = CharacterVisitsQuery(db, characterName)
            .Where(v => v.ExitXp.HasValue && v.ExitedAt.HasValue);

        if (levelDelta.HasValue)
            query = query.Where(v => v.PlayerLevel > 0 && (v.AreaLevel - v.PlayerLevel) == levelDelta.Value);

        var visits = await query.ToListAsync(ct);
        return visits
            .Where(v => !ZoneClassifier.IsTownOrHideout(v.ZoneName))
            .ToList();
    }

    private static IQueryable<ZoneVisitEntity> CharacterVisitsQuery(SiftDbContext db, string characterName)
    {
        return db.ZoneVisits
            .AsNoTracking()
            .Join(
                db.XpSessions.AsNoTracking().Where(s => s.CharacterName == characterName),
                visit => visit.SessionId,
                session => session.Id,
                (visit, _) => visit);
    }

    private static double CalcXpPerHour(IEnumerable<ZoneVisitEntity> visits)
    {
        var totalXp = visits.Sum(v => Math.Max(0, v.ExitXp!.Value - v.EntryXp));
        var totalSeconds = visits.Sum(v => (v.ExitedAt!.Value - v.EnteredAt).TotalSeconds);
        return totalSeconds > 0 ? totalXp / (totalSeconds / 3600.0) : 0;
    }

    /// <summary>
    /// Calculates XP/hr normalized by dividing out the level penalty per visit.
    /// Visits without PlayerLevel data (legacy, PlayerLevel=0) use raw XP.
    /// </summary>
    private static double CalcNormalizedXpPerHour(IEnumerable<ZoneVisitEntity> visits)
    {
        double totalNormXp = 0;
        double totalSeconds = 0;
        foreach (var v in visits)
        {
            var rawXp = (double)Math.Max(0, v.ExitXp!.Value - v.EntryXp);
            var seconds = (v.ExitedAt!.Value - v.EnteredAt).TotalSeconds;
            if (seconds <= 0) continue;

            if (v.PlayerLevel > 0)
            {
                var multiplier = GetXpPenaltyMultiplier(v.PlayerLevel, v.AreaLevel);
                totalNormXp += rawXp / multiplier;
            }
            else
            {
                totalNormXp += rawXp; // legacy data — no normalization possible
            }
            totalSeconds += seconds;
        }
        return totalSeconds > 0 ? totalNormXp / (totalSeconds / 3600.0) : 0;
    }

    public async Task<IReadOnlyList<MapTierEntry>> GetMapTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var visits = await LoadCompletedVisitsAsync(db, characterName, levelDelta, ct);

        var groups = visits
            .GroupBy(v => v.ZoneName)
            .Where(g => g.Count() >= MinVisitsForTier)
            .Select(g => (ZoneName: g.Key, Count: g.Count(), XpPerHour: CalcXpPerHour(g), NormXpPerHour: CalcNormalizedXpPerHour(g), Deaths: g.Sum(v => v.Deaths)))
            .OrderByDescending(g => g.NormXpPerHour)
            .ToList();

        return groups.Select((g, i) => new MapTierEntry(
            g.ZoneName, g.Count, g.XpPerHour, g.NormXpPerHour, g.Deaths, AssignTier(i, groups.Count)
        )).ToList();
    }

    public async Task<IReadOnlyList<LevelTierEntry>> GetLevelTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var visits = await LoadCompletedVisitsAsync(db, characterName, levelDelta, ct);

        var groups = visits
            .GroupBy(v => v.AreaLevel)
            .Where(g => g.Count() >= MinVisitsForTier)
            .Select(g => (Level: g.Key, Count: g.Count(), XpPerHour: CalcXpPerHour(g), NormXpPerHour: CalcNormalizedXpPerHour(g), Deaths: g.Sum(v => v.Deaths)))
            .OrderByDescending(g => g.NormXpPerHour)
            .ToList();

        return groups.Select((g, i) => new LevelTierEntry(
            g.Level, g.Count, g.XpPerHour, g.NormXpPerHour, g.Deaths, AssignTier(i, groups.Count)
        )).ToList();
    }

    public async Task<IReadOnlyList<ModTierEntry>> GetModTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var visits = await LoadCompletedVisitsAsync(db, characterName, levelDelta, ct);
        if (visits.Count == 0) return [];

        var visitIds = visits.Select(v => v.Id).ToHashSet();
        var allMods = await db.ZoneMapMods
            .AsNoTracking()
            .Where(m => visitIds.Contains(m.ZoneVisitId))
            .ToListAsync(ct);

        if (allMods.Count == 0) return [];

        var visitLookup = visits.ToDictionary(v => v.Id);
        var globalNormXpPerHour = CalcNormalizedXpPerHour(visits);
        if (globalNormXpPerHour <= 0) return [];

        var groups = allMods
            .GroupBy(m => m.ZoneVisitId)
            .SelectMany(g => MapStatCatalog.NormalizeAll(g.Select(m => new GameMapMod(m.ModName, m.ModGroup, m.StatId, m.Value)))
                .Select(mod => (ZoneVisitId: g.Key, Mod: mod)))
            .Where(m => m.Mod.ModGroup != "ContentFlag")
            .Where(m => m.Mod.ModGroup != "AtlasPassive")
            .GroupBy(m => m.Mod.ModName)
            .Where(g => g.Select(m => m.ZoneVisitId).Distinct().Count() >= MinVisitsForTier)
            .Select(g =>
            {
                var modVisits = g.Select(m => m.ZoneVisitId).Distinct()
                    .Where(visitLookup.ContainsKey)
                    .Select(id => visitLookup[id])
                    .ToList();

                var modRawXpPerHour = CalcXpPerHour(modVisits);
                var modNormXpPerHour = CalcNormalizedXpPerHour(modVisits);
                var delta = (modNormXpPerHour - globalNormXpPerHour) / globalNormXpPerHour * 100.0;
                var deaths = modVisits.Sum(v => v.Deaths);
                return (ModName: g.Key, Count: modVisits.Count, XpPerHour: modRawXpPerHour, NormXpPerHour: modNormXpPerHour, Delta: delta, Deaths: deaths);
            })
            .OrderByDescending(g => g.Delta)
            .ToList();

        return groups.Select((g, i) => new ModTierEntry(
            g.ModName, g.Count, g.XpPerHour, g.NormXpPerHour, g.Delta, g.Deaths, AssignTier(i, groups.Count),
            ModXpClassification.Classify(g.ModName)
        )).ToList();
    }

    public async Task<IReadOnlyList<int>> GetAvailableDeltasAsync(string characterName, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var deltas = (await CharacterVisitsQuery(db, characterName)
            .Where(v => v.ExitXp.HasValue && v.ExitedAt.HasValue && v.PlayerLevel > 0)
            .ToListAsync(ct))
            .Where(v => !ZoneClassifier.IsTownOrHideout(v.ZoneName))
            .Select(v => v.AreaLevel - v.PlayerLevel)
            .Distinct()
            .OrderDescending()
            .ToList();

        return deltas;
    }

    public async Task<Dictionary<string, IReadOnlyList<ZoneVisitMods>>> GetZoneVisitModsAsync(string characterName, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var visits = await CharacterVisitsQuery(db, characterName)
            .ToListAsync(ct);

        var mapVisits = visits
            .Where(v => !ZoneClassifier.IsTownOrHideout(v.ZoneName))
            .ToList();

        var visitIds = mapVisits.Select(v => v.Id).ToHashSet();

        var allMods = await db.ZoneMapMods
            .AsNoTracking()
            .Where(m => visitIds.Contains(m.ZoneVisitId))
            .ToListAsync(ct);

        var modsByVisit = allMods.ToLookup(m => m.ZoneVisitId);

        var result = new Dictionary<string, IReadOnlyList<ZoneVisitMods>>();
        foreach (var group in mapVisits.GroupBy(v => v.ZoneName))
        {
            var visitMods = group
                .OrderByDescending(v => v.EnteredAt)
                .Select(v =>
                {
                    var mods = MapStatCatalog.NormalizeAll(modsByVisit[v.Id]
                            .Select(m => new GameMapMod(m.ModName, m.ModGroup, m.StatId, m.Value)))
                        .ToList();
                    var xpGained = v.ExitXp.HasValue ? Math.Max(0, v.ExitXp.Value - v.EntryXp) : 0;
                    return new ZoneVisitMods(v.EnteredAt, xpGained, mods);
                })
                .Where(vm => vm.Mods.Count > 0)
                .ToList();

            if (visitMods.Count > 0)
                result[group.Key] = visitMods;
        }
        return result;
    }

    public async Task<IReadOnlyList<MapRunSummary>> GetMapRunsAsync(string characterName, int limit = 50, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var visits = await CharacterVisitsQuery(db, characterName)
            .ToListAsync(ct);

        var mapVisits = visits
            .Where(v => !ZoneClassifier.IsTownOrHideout(v.ZoneName) && v.ExitXp.HasValue && v.ExitedAt.HasValue)
            .ToList();

        // Group by InstanceId (same map instance across re-entries)
        // For legacy data (InstanceId=0), fall back to individual visits
        var groups = mapVisits
            .GroupBy(v => v.InstanceId != 0 ? v.InstanceId : -v.Id) // negative Id as unique key for legacy
            .ToList();

        var allVisitIds = mapVisits.Select(v => v.Id).ToHashSet();
        var allMods = await db.ZoneMapMods
            .AsNoTracking()
            .Where(m => allVisitIds.Contains(m.ZoneVisitId))
            .ToListAsync(ct);
        var modsByVisit = allMods.ToLookup(m => m.ZoneVisitId);
        var allCurrencyDeltas = await db.ZoneCurrencyDeltas
            .AsNoTracking()
            .Where(d => allVisitIds.Contains(d.ZoneVisitId))
            .ToListAsync(ct);
        var deltasByVisit = allCurrencyDeltas.ToLookup(d => d.ZoneVisitId);

        var runs = groups.Select(g =>
        {
            var first = g.OrderBy(v => v.EnteredAt).First();
            var totalXp = g.Sum(v => Math.Max(0, v.ExitXp!.Value - v.EntryXp));
            var totalSeconds = g.Sum(v => (v.ExitedAt!.Value - v.EnteredAt).TotalSeconds);
            var deaths = g.Sum(v => v.Deaths);
            var completedVisits = g.Where(v => v.Completed).ToList();
            var completedAt = completedVisits
                .Where(v => v.CompletedAt.HasValue)
                .Select(v => v.CompletedAt!.Value)
                .OrderBy(t => t)
                .FirstOrDefault();
            // Take mods from the first entry (they're the same for all re-entries to the same instance)
            var mods = MapStatCatalog.NormalizeAll(modsByVisit[first.Id]
                    .Select(m => new GameMapMod(m.ModName, m.ModGroup, m.StatId, m.Value)))
                .ToList();
            var currencyDeltas = g
                .SelectMany(v => deltasByVisit[v.Id])
                .GroupBy(d => d.ItemId, StringComparer.Ordinal)
                .Select(d => new GameInventoryDelta(
                    d.Key,
                    CurrencyItemCatalog.ResolveName(d.Key),
                    d.Sum(x => x.QuantityDelta)))
                .Where(d => d.QuantityDelta != 0)
                .OrderByDescending(d => d.QuantityDelta)
                .ThenBy(d => d.DisplayName, StringComparer.Ordinal)
                .ToList();

            return new MapRunSummary(
                first.ZoneName, first.AreaLevel, first.InstanceId,
                g.Count(), totalXp, totalSeconds, deaths,
                first.EnteredAt, mods, first.PlayerLevel,
                completedVisits.Count > 0, completedAt == default ? null : completedAt, currencyDeltas);
        })
        .Where(r => r.TotalXpGained > 0 || r.Mods.Count > 0 || r.CurrencyDeltas is { Count: > 0 })
        .OrderByDescending(r => r.FirstEnteredAt)
        .Take(limit)
        .ToList();

        return runs;
    }

    public async Task<IReadOnlyList<SessionLootSummary>> GetSessionLootAsync(string characterName, int limit = 30, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var sessions = (await db.XpSessions
            .AsNoTracking()
            .Where(s => s.CharacterName == characterName)
            .OrderByDescending(s => s.Id)
            .Take(limit)
            .ToListAsync(ct))
            .OrderByDescending(s => s.StartedAt)
            .ToList();

        var sessionIds = sessions.Select(s => s.Id).ToArray();
        if (sessionIds.Length == 0)
            return [];

        var visits = await db.ZoneVisits
            .AsNoTracking()
            .Where(v => sessionIds.Contains(v.SessionId))
            .ToListAsync(ct);

        var mapVisits = visits
            .Where(v => !ZoneClassifier.IsTownOrHideout(v.ZoneName))
            .ToList();

        var visitIds = mapVisits.Select(v => v.Id).ToHashSet();
        var allCurrencyDeltas = visitIds.Count == 0
            ? new List<ZoneCurrencyDeltaEntity>()
            : await db.ZoneCurrencyDeltas
                .AsNoTracking()
                .Where(d => visitIds.Contains(d.ZoneVisitId))
                .ToListAsync(ct);

        var visitSession = mapVisits.ToDictionary(v => v.Id, v => v.SessionId);
        var deltasBySession = allCurrencyDeltas
            .Where(d => visitSession.ContainsKey(d.ZoneVisitId))
            .GroupBy(d => visitSession[d.ZoneVisitId])
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<GameInventoryDelta>)g
                    .GroupBy(d => d.ItemId, StringComparer.Ordinal)
                    .Select(d => new GameInventoryDelta(
                        d.Key,
                        CurrencyItemCatalog.ResolveName(d.Key),
                        d.Sum(x => x.QuantityDelta)))
                    .Where(d => d.QuantityDelta != 0)
                    .OrderByDescending(d => d.QuantityDelta)
                    .ThenBy(d => d.DisplayName, StringComparer.Ordinal)
                    .ToList());

        var mapCountBySession = mapVisits
            .GroupBy(v => v.SessionId)
            .ToDictionary(
                g => g.Key,
                g => g.GroupBy(v => v.InstanceId != 0 ? v.InstanceId : -v.Id).Count());

        var snapshots = await db.XpSnapshots
            .AsNoTracking()
            .Where(x => sessionIds.Contains(x.SessionId))
            .Select(x => new { x.SessionId, x.Timestamp })
            .ToListAsync(ct);

        var lastActivityMap = snapshots
            .Select(x => (x.SessionId, x.Timestamp))
            .Concat(visits.Where(v => v.ExitedAt.HasValue)
                .Select(v => (v.SessionId, Timestamp: v.ExitedAt!.Value)))
            .GroupBy(x => x.SessionId)
            .ToDictionary(g => g.Key, g => g.Max(x => x.Timestamp));

        return sessions
            .Select(s =>
            {
                var deltas = deltasBySession.GetValueOrDefault(s.Id) ?? Array.Empty<GameInventoryDelta>();
                var maps = mapCountBySession.GetValueOrDefault(s.Id);
                var endedAt = s.EndedAt ??
                              (lastActivityMap.TryGetValue(s.Id, out var lastActivity) && lastActivity > s.StartedAt
                                  ? lastActivity
                                  : null);

                return new SessionLootSummary(s.Id, s.CharacterName, s.League, s.StartedAt, endedAt, maps, deltas, s.Label);
            })
            .Where(s => s.Maps > 0 || s.Deltas.Count > 0)
            .ToList();
    }

    public async Task<IReadOnlyList<UnknownInventoryItemObservation>> GetUnknownInventoryItemsAsync(string? characterName = null, int limit = 100, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var query = db.UnknownInventoryItems.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(characterName))
            query = query.Where(x => x.CharacterName == characterName);

        return (await query.ToListAsync(ct))
            .OrderByDescending(x => x.LastSeenAt)
            .ThenBy(x => x.ItemId, StringComparer.Ordinal)
            .Take(limit)
            .Select(x => new UnknownInventoryItemObservation(
                x.Id,
                x.CharacterName,
                x.League,
                string.IsNullOrWhiteSpace(x.ZoneName) ? null : x.ZoneName,
                x.AreaLevel,
                x.ItemId,
                x.DisplayName,
                x.StackSize,
                x.LastQuantityDelta,
                x.TotalQuantityDelta,
                x.ObservationCount,
                x.FirstSeenAt,
                x.LastSeenAt))
            .ToList();
    }

    public async Task ClearUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await EnsureTablesAsync(db, ct);

        var query = db.UnknownInventoryItems.AsQueryable();
        if (!string.IsNullOrWhiteSpace(characterName))
            query = query.Where(x => x.CharacterName == characterName);

        var rows = await query.ToListAsync(ct);
        if (rows.Count == 0) return;

        db.UnknownInventoryItems.RemoveRange(rows);
        await db.SaveChangesAsync(ct);
    }

    private static string? NormalizeSessionLabel(string? label)
    {
        var normalized = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        return normalized is { Length: > 120 } ? normalized[..120] : normalized;
    }

    private async Task EnsureTablesAsync(SiftDbContext db, CancellationToken ct)
    {
        if (_tableEnsured) return;

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "XpSessions" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "CharacterName" TEXT NOT NULL,
                "League" TEXT NOT NULL,
                "Label" TEXT NULL,
                "StartLevel" INTEGER NOT NULL,
                "EndLevel" INTEGER NOT NULL,
                "StartXp" INTEGER NOT NULL,
                "EndXp" INTEGER NOT NULL,
                "Deaths" INTEGER NOT NULL DEFAULT 0,
                "StartedAt" TEXT NOT NULL,
                "EndedAt" TEXT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_XpSessions_CharacterName"
            ON "XpSessions" ("CharacterName")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_XpSessions_CharacterName_Id"
            ON "XpSessions" ("CharacterName", "Id")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "XpSnapshots" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "SessionId" INTEGER NOT NULL,
                "Experience" INTEGER NOT NULL,
                "Level" INTEGER NOT NULL,
                "Zone" TEXT NULL,
                "Timestamp" TEXT NOT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_XpSnapshots_SessionId"
            ON "XpSnapshots" ("SessionId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_XpSnapshots_SessionId_Id"
            ON "XpSnapshots" ("SessionId", "Id")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "LevelUps" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "SessionId" INTEGER NOT NULL,
                "Level" INTEGER NOT NULL,
                "Experience" INTEGER NOT NULL,
                "Timestamp" TEXT NOT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "ZoneVisits" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "SessionId" INTEGER NOT NULL,
                "ZoneName" TEXT NOT NULL,
                "AreaLevel" INTEGER NOT NULL DEFAULT 0,
                "EntryXp" INTEGER NOT NULL,
                "ExitXp" INTEGER NULL,
                "Deaths" INTEGER NOT NULL DEFAULT 0,
                "Completed" INTEGER NOT NULL DEFAULT 0,
                "CompletedAt" TEXT NULL,
                "EnteredAt" TEXT NOT NULL,
                "ExitedAt" TEXT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneVisits_SessionId"
            ON "ZoneVisits" ("SessionId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneVisits_ZoneName"
            ON "ZoneVisits" ("ZoneName")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "ZoneMapMods" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ZoneVisitId" INTEGER NOT NULL,
                "ModName" TEXT NOT NULL,
                "ModGroup" TEXT NOT NULL,
                "StatId" INTEGER NOT NULL DEFAULT 0,
                "Value" INTEGER NOT NULL DEFAULT 0
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "ZoneCurrencyDeltas" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ZoneVisitId" INTEGER NOT NULL,
                "ItemId" TEXT NOT NULL,
                "DisplayName" TEXT NOT NULL,
                "QuantityDelta" INTEGER NOT NULL
            )
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "UnknownInventoryItems" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "CharacterName" TEXT NOT NULL,
                "League" TEXT NOT NULL,
                "ZoneName" TEXT NOT NULL DEFAULT '',
                "AreaLevel" INTEGER NOT NULL DEFAULT 0,
                "ItemId" TEXT NOT NULL,
                "DisplayName" TEXT NOT NULL,
                "StackSize" INTEGER NOT NULL DEFAULT 0,
                "LastQuantityDelta" INTEGER NULL,
                "TotalQuantityDelta" INTEGER NOT NULL DEFAULT 0,
                "ObservationCount" INTEGER NOT NULL DEFAULT 0,
                "FirstSeenAt" TEXT NOT NULL,
                "LastSeenAt" TEXT NOT NULL
            )
            """, ct);

        // Migrate existing tables that lack new columns
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "XpSessions" ADD COLUMN "Label" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "ZoneVisits" ADD COLUMN "InstanceId" INTEGER NOT NULL DEFAULT 0""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "ZoneVisits" ADD COLUMN "PlayerLevel" INTEGER NOT NULL DEFAULT 0""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "ZoneVisits" ADD COLUMN "Completed" INTEGER NOT NULL DEFAULT 0""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "ZoneVisits" ADD COLUMN "CompletedAt" TEXT NULL""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "ZoneMapMods" ADD COLUMN "StatId" INTEGER NOT NULL DEFAULT 0""", ct); } catch { }
        try { await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "ZoneMapMods" ADD COLUMN "Value" INTEGER NOT NULL DEFAULT 0""", ct); } catch { }

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneVisits_SessionId_Id"
            ON "ZoneVisits" ("SessionId", "Id")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneVisits_SessionId_ExitedAt"
            ON "ZoneVisits" ("SessionId", "ExitedAt")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneVisits_InstanceId"
            ON "ZoneVisits" ("InstanceId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneMapMods_ZoneVisitId"
            ON "ZoneMapMods" ("ZoneVisitId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneMapMods_ModName"
            ON "ZoneMapMods" ("ModName")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneCurrencyDeltas_ZoneVisitId"
            ON "ZoneCurrencyDeltas" ("ZoneVisitId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_ZoneCurrencyDeltas_ItemId"
            ON "ZoneCurrencyDeltas" ("ItemId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_UnknownInventoryItems_CharacterName"
            ON "UnknownInventoryItems" ("CharacterName")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_UnknownInventoryItems_ItemId"
            ON "UnknownInventoryItems" ("ItemId")
            """, ct);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_UnknownInventoryItems_Key"
            ON "UnknownInventoryItems" ("CharacterName", "League", "ZoneName", "ItemId")
            """, ct);

        _tableEnsured = true;
    }
}
