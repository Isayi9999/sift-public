using Microsoft.Extensions.Logging;
using Sift.Core.Interfaces;
using Sift.Core.Models;

namespace Sift.Core.Services;

public class XpTrackingService : IXpTrackingService, IDisposable
{


    private readonly ICharacterApiClient _characterApi;
    private readonly IXpTrackingRepository _repository;
    private readonly IGameLogWatcher _logWatcher;
    private readonly IGameMemoryReader _memoryReader;
    private readonly ILogger<XpTrackingService> _logger;

    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;

    private int _sessionId;
    private int _deaths;
    private string? _activeLeague;
    private string? _currentSessionLabel;
    private long _previousXp;
    private int _previousLevel;
    private long _sessionStartXp;
    private DateTimeOffset _sessionStartTime;
    private DateTimeOffset _lastSnapshotWriteTime;
    private int _reconnectBackoffMs = 1000;
    private bool _awaitingFirstReading;
    private volatile bool _pendingMapModRead;
    private string? _currentZone;
    private int _currentZoneLevel;
    private long _currentInstanceId;     // effective grouping ID used in DB
    private bool _currentInstanceIdIsMemoryRaw;
    private long _lastRawInstanceId;     // raw pointer from memory, for dedup only
    private int _currentZoneVisitId;
    private long _currentZoneEntryXp;
    private int _currentZoneDeaths;
    private DateTimeOffset _currentZoneEnteredAt;
    private IReadOnlyList<GameInventoryItem>? _currentZoneEntryInventory;
    private IReadOnlyList<GameInventoryItem>? _lastInventorySnapshot;
    private DateTimeOffset _lastInventorySnapshotAt;
    private DateTimeOffset _lastInventoryKeepAliveAt;
    private int _inventoryKeepAliveQueued;
    private bool _currentMapCompletionRecorded;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _inventorySnapshotLock = new(1, 1);
    private readonly List<(DateTimeOffset Time, long Xp)> _recentSnapshots = [];
    private readonly List<ActivityEvent> _events = [];
    private readonly HashSet<long> _completedMapInstances = [];
    private readonly Dictionary<long, MapCompletionBaseline> _mapCompletionBaselines = [];
    private readonly Dictionary<string, DateTimeOffset> _unknownInventorySnapshotSeen = new(StringComparer.Ordinal);
    private DateTimeOffset _lastDeathDetectedTime;

    // Track previous map zone so re-entries (Map → Town → same Map) merge into one run
    private string? _lastMapZone;
    private long _lastMapInstanceId;
    private bool _lastMapInstanceIdIsMemoryRaw;
    private DateTimeOffset _lastMapLeftAt;

    private int _modRetryCount;
    private int _staleXpCount;
    private long _lastPolledXp;
    private bool _areaDataAfterReconnect;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan XpWindowDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan IdleThreshold = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SnapshotWriteInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LastMapExpiry = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan InventoryKeepAliveInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ExitInventorySnapshotRetryInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ExitInventorySnapshotRetryWindow = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DuplicateDeathWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan UnknownInventoryTelemetryThrottle = TimeSpan.FromMinutes(2);
    private const int MaxModRetries = 30;
    private const int MinModsForValidMap = 3;
    private const int StaleXpThreshold = 60; // force cache invalidation after 60 identical XP readings (~60s)

    private static readonly HashSet<string> ObjectiveBearingSideContentMods = new(StringComparer.Ordinal)
    {
        "AdditionalAbyss",
        "AbyssCount",
        "RitualAltars",
        "BreachPresence",
        "DeliriumMirror",
        "AdditionalSummoningCircle",
        "AdditionalUnchainedBeast",
    };

    private readonly record struct MapCompletionBaseline(long RawInstanceId, int ObjectiveCount, int ObjectiveCapacity);

    public bool IsTracking => _pollCts is not null && !_pollCts.IsCancellationRequested;
    public bool IsGameConnected => _memoryReader.IsConnected;
    public string? ActiveCharacter { get; private set; }
    public string? CurrentZone => _currentZone;
    public int CurrentAreaLevel => _currentZoneLevel;
    public bool CurrentMapCompleted { get; private set; }
    public IReadOnlyList<GameMapMod>? CurrentMapMods { get; private set; }
    public int CurrentLevelDelta => _currentZoneLevel > 0 && _previousLevel > 0 ? _currentZoneLevel - _previousLevel : 0;
    public XpSessionState? CurrentSession { get; private set; }
    public string? CurrentSessionLabel => _currentSessionLabel;
    public IReadOnlyList<ActivityEvent> Events
    {
        get { lock (_lock) { return _events.ToList(); } }
    }

    public event Action<XpSessionState>? SessionUpdated;
    public event Action<ActivityEvent>? ActivityOccurred;

    public XpTrackingService(
        ICharacterApiClient characterApi,
        IXpTrackingRepository repository,
        IGameLogWatcher logWatcher,
        IGameMemoryReader memoryReader,
        ILogger<XpTrackingService> logger)
    {
        _characterApi = characterApi;
        _repository = repository;
        _logWatcher = logWatcher;
        _memoryReader = memoryReader;
        _logger = logger;
    }

    public async Task StartTrackingAsync(string characterName, string? sessionLabel = null, CancellationToken ct = default)
    {
        StopTracking();

        ActiveCharacter = characterName;
        _currentSessionLabel = NormalizeSessionLabel(sessionLabel);
        _deaths = 0;
        _lastDeathDetectedTime = default;
        _currentZone = null;
        _currentInstanceId = 0;
        _currentInstanceIdIsMemoryRaw = false;
        _lastRawInstanceId = 0;
        _currentZoneVisitId = 0;
        _currentZoneEntryXp = 0;
        _currentZoneDeaths = 0;
        _currentMapCompletionRecorded = false;
        _currentZoneEntryInventory = null;
        _lastInventorySnapshot = null;
        _lastInventorySnapshotAt = default;
        _mapCompletionBaselines.Clear();
        CurrentMapCompleted = false;
        _lastMapZone = null;
        _lastMapInstanceId = 0;
        _lastMapInstanceIdIsMemoryRaw = false;
        _lastMapLeftAt = default;
        _areaDataAfterReconnect = false;
        _modRetryCount = 0;

        string league;
        long startXp;
        int startLevel;

        try
        {
            var character = await _characterApi.GetCharacterAsync(characterName, ct);
            league = character.League;
            _activeLeague = league;
            startXp = character.Experience;
            startLevel = character.Level;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "API call failed during StartTracking, falling back to memory reader");

            var connected = await _memoryReader.TryConnectAsync();
            if (connected)
            {
                var reading = _memoryReader.ReadXpData();
                if (reading is not null)
                {
                    startXp = reading.Experience;
                    startLevel = reading.Level;
                }
                else
                {
                    startXp = 0;
                    startLevel = 1;
                }
            }
            else
            {
                startXp = 0;
                startLevel = 1;
            }
            league = "Unknown";
            _activeLeague = league;
        }

        _previousXp = startXp;
        _previousLevel = startLevel;
        _sessionStartXp = startXp;

        var now = DateTimeOffset.UtcNow;
        _sessionStartTime = now;
        _lastSnapshotWriteTime = now;
        _reconnectBackoffMs = 1000;

        lock (_lock)
        {
            _recentSnapshots.Clear();
            _events.Clear();
            _completedMapInstances.Clear();
            _unknownInventorySnapshotSeen.Clear();
            _recentSnapshots.Add((now, startXp));
        }

        _sessionId = await _repository.CreateSessionAsync(
            characterName, league, startLevel, startXp, now, _currentSessionLabel, ct);

        await _repository.AddSnapshotAsync(_sessionId, startXp, startLevel, null, now, ct);

        var sessionState = BuildSessionState(startXp, startLevel, now);
        CurrentSession = sessionState;

        var startEvent = new ActivityEvent.SessionStart(now, characterName, _currentSessionLabel);
        lock (_lock) { _events.Add(startEvent); }

        SessionUpdated?.Invoke(sessionState);
        ActivityOccurred?.Invoke(startEvent);

        // API XP is known to be stale — always rebase from first memory read
        _awaitingFirstReading = true;

        _pollCts = new CancellationTokenSource();
        _pollTask = PollLoopAsync(_pollCts.Token);

        _logWatcher.ZoneChanged += OnZoneChanged;
        _logWatcher.PlayerSlain += OnPlayerSlain;

        if (!_logWatcher.IsWatching)
        {
            var logPath = GameLogWatcher.DetectLogPath();
            if (logPath is not null)
                _logWatcher.Start(logPath);
            else
                _logger.LogWarning("Could not find PoE2 Client.txt — zone change detection disabled");
        }

        if (!_memoryReader.IsConnected)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    if (await _memoryReader.TryConnectAsync())
                        QueueInventorySnapshotWarmup();
                }
                catch (Exception ex2) { _logger.LogDebug(ex2, "Initial memory connect failed"); }
            });
        }
        else
        {
            QueueInventorySnapshotWarmup();
        }

        _logger.LogInformation("XP tracking started for {Character} (Level {Level}, XP {Xp})",
            characterName, startLevel, startXp);
    }

    public async Task StartNewSessionAsync(string? sessionLabel = null, CancellationToken ct = default)
    {
        if (!IsTracking || string.IsNullOrWhiteSpace(ActiveCharacter))
            return;

        var characterName = ActiveCharacter;
        var league = _activeLeague ?? "Unknown";
        var startXp = _previousXp;
        var startLevel = _previousLevel > 0 ? _previousLevel : 1;

        try
        {
            if (_memoryReader.IsConnected && _memoryReader.ReadXpData() is { Experience: > 0 } reading)
            {
                startXp = reading.Experience;
                startLevel = reading.Level;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not refresh XP baseline before starting a new manual session");
        }

        StopTracking();
        await StartSessionFromBaselineAsync(characterName, league, startLevel, startXp, sessionLabel, ct);
    }

    private async Task StartSessionFromBaselineAsync(
        string characterName,
        string league,
        int startLevel,
        long startXp,
        string? sessionLabel,
        CancellationToken ct)
    {
        ActiveCharacter = characterName;
        _activeLeague = league;
        _currentSessionLabel = NormalizeSessionLabel(sessionLabel);
        _deaths = 0;
        _lastDeathDetectedTime = default;
        _currentZone = null;
        _currentZoneLevel = 0;
        _currentInstanceId = 0;
        _currentInstanceIdIsMemoryRaw = false;
        _lastRawInstanceId = 0;
        _currentZoneVisitId = 0;
        _currentZoneEntryXp = 0;
        _currentZoneDeaths = 0;
        _currentZoneEnteredAt = default;
        _currentMapCompletionRecorded = false;
        _currentZoneEntryInventory = null;
        _lastInventorySnapshot = null;
        _lastInventorySnapshotAt = default;
        _lastInventoryKeepAliveAt = default;
        _mapCompletionBaselines.Clear();
        CurrentMapCompleted = false;
        CurrentMapMods = null;
        _lastMapZone = null;
        _lastMapInstanceId = 0;
        _lastMapInstanceIdIsMemoryRaw = false;
        _lastMapLeftAt = default;
        _areaDataAfterReconnect = false;
        _pendingMapModRead = false;
        _modRetryCount = 0;
        _staleXpCount = 0;
        _lastPolledXp = 0;
        _awaitingFirstReading = false;

        _previousXp = startXp;
        _previousLevel = startLevel;
        _sessionStartXp = startXp;

        var now = DateTimeOffset.UtcNow;
        _sessionStartTime = now;
        _lastSnapshotWriteTime = now;
        _reconnectBackoffMs = 1000;

        lock (_lock)
        {
            _recentSnapshots.Clear();
            _events.Clear();
            _completedMapInstances.Clear();
            _unknownInventorySnapshotSeen.Clear();
            _recentSnapshots.Add((now, startXp));
        }

        _sessionId = await _repository.CreateSessionAsync(
            characterName, league, startLevel, startXp, now, _currentSessionLabel, ct);
        await _repository.AddSnapshotAsync(_sessionId, startXp, startLevel, null, now, ct);

        var sessionState = BuildSessionState(startXp, startLevel, now);
        CurrentSession = sessionState;

        var startEvent = new ActivityEvent.SessionStart(now, characterName, _currentSessionLabel);
        lock (_lock) { _events.Add(startEvent); }

        SessionUpdated?.Invoke(sessionState);
        ActivityOccurred?.Invoke(startEvent);

        _pollCts = new CancellationTokenSource();
        _pollTask = PollLoopAsync(_pollCts.Token);

        _logWatcher.ZoneChanged += OnZoneChanged;
        _logWatcher.PlayerSlain += OnPlayerSlain;

        if (!_logWatcher.IsWatching)
        {
            var logPath = GameLogWatcher.DetectLogPath();
            if (logPath is not null)
                _logWatcher.Start(logPath);
            else
                _logger.LogWarning("Could not find PoE2 Client.txt - zone change detection disabled");
        }

        if (!_memoryReader.IsConnected)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    if (await _memoryReader.TryConnectAsync())
                        QueueInventorySnapshotWarmup();
                }
                catch (Exception ex2) { _logger.LogDebug(ex2, "Initial memory connect failed"); }
            });
        }
        else
        {
            QueueInventorySnapshotWarmup();
        }

        _logger.LogInformation("XP tracking started for {Character} (Level {Level}, XP {Xp})",
            characterName, startLevel, startXp);
    }

    public async Task SetCurrentSessionLabelAsync(string? sessionLabel, CancellationToken ct = default)
    {
        if (_sessionId <= 0)
            return;

        await RenameSessionAsync(_sessionId, sessionLabel, ct);
    }

    public async Task RenameSessionAsync(int sessionId, string? sessionLabel, CancellationToken ct = default)
    {
        var normalized = NormalizeSessionLabel(sessionLabel);

        await _repository.UpdateSessionLabelAsync(sessionId, normalized, ct);

        if (sessionId != _sessionId)
            return;

        if (CurrentSession is not null)
        {
            _currentSessionLabel = normalized;
            CurrentSession = CurrentSession with { SessionLabel = normalized };
            SessionUpdated?.Invoke(CurrentSession);
        }
    }

    private static string? NormalizeSessionLabel(string? label)
    {
        var normalized = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        return normalized is { Length: > 120 } ? normalized[..120] : normalized;
    }

    public void StopTracking()
    {
        if (_pollCts is null) return;

        _logWatcher.ZoneChanged -= OnZoneChanged;
        _logWatcher.PlayerSlain -= OnPlayerSlain;
        if (_logWatcher.IsWatching)
            _logWatcher.Stop();
        _pollCts.Cancel();

        if (CurrentSession is not null)
        {
            var now = DateTimeOffset.UtcNow;

            int stopVisitId;
            int stopDeaths;
            string? stopZone;
            int stopAreaLevel;
            IReadOnlyList<GameInventoryItem>? stopEntryInventory;
            lock (_lock)
            {
                stopVisitId = _currentZoneVisitId;
                stopDeaths = _currentZoneDeaths;
                stopZone = _currentZone;
                stopAreaLevel = _currentZoneLevel;
                stopEntryInventory = _currentZoneEntryInventory;
            }

            if (stopVisitId > 0)
            {
                var captureCurrencyDelta = stopZone is not null && !ZoneClassifier.IsTownOrHideout(stopZone);
                _ = CloseZoneVisitAsync(stopVisitId, _previousXp, stopDeaths, now, stopEntryInventory, captureCurrencyDelta, stopZone, stopAreaLevel);
            }

            _ = _repository.CloseSessionAsync(
                _sessionId, _previousLevel, _previousXp, _deaths, now)
                .ContinueWith(t =>
                {
                    if (t.IsFaulted)
                        _logger.LogError(t.Exception, "Failed to close XP session {SessionId} in database", _sessionId);
                }, TaskScheduler.Default);

            var endEvent = new ActivityEvent.SessionEnd(
                now,
                CurrentSession.XpGainedThisSession,
                now - CurrentSession.SessionStart);
            lock (_lock) { _events.Add(endEvent); }
            ActivityOccurred?.Invoke(endEvent);

            _logger.LogInformation("XP tracking stopped for {Character}. Gained {Xp} XP, {Deaths} deaths",
                ActiveCharacter, CurrentSession.XpGainedThisSession, _deaths);
        }

        _pollCts.Dispose();
        _pollCts = null;
        _pollTask = null;
        ActiveCharacter = null;
        _activeLeague = null;
        _currentSessionLabel = null;
        CurrentSession = null;
    }

    private void OnZoneChanged(ZoneChangeEvent zone) =>
        OnZoneChanged(zone, instanceIdIsMemoryRaw: false);

    private void OnZoneChanged(ZoneChangeEvent zone, bool instanceIdIsMemoryRaw)
    {
        if (!IsTracking || _pollCts is null) return;

        // Deduplicate by instance ID (unique pointer per map instance) or zone name fallback.
        // A completed same-name map can be followed by another generated map of the same
        // kind, so keep that signal instead of treating it as a duplicate.
        lock (_lock)
        {
            if (zone.InstanceId != 0 && _currentInstanceId == zone.InstanceId)
                return;
            if (zone.InstanceId == 0 &&
                string.Equals(_currentZone, zone.AreaName, StringComparison.Ordinal) &&
                !_currentMapCompletionRecorded)
                return;
        }

        _logger.LogInformation("Zone change → {Area} (level {Level}, instance {Instance:X})", zone.AreaName, zone.AreaLevel, zone.InstanceId);

        _memoryReader.InvalidatePlayerCache();

        int closeVisitId;
        int closeDeaths;
        long closeExitXp;
        string? previousZone;
        long xpGainedInPrevious;
        long entryXp;
        long effectiveInstanceId;
        bool effectiveInstanceIdIsMemoryRaw;
        bool previousZoneWasTownOrHideout;
        int previousZoneLevel;
        IReadOnlyList<GameInventoryItem>? closeEntryInventory;
        var isReEntry = false;
        ActivityEvent.Death? instanceResetDeathEvent = null;

        lock (_lock)
        {
            previousZone = _currentZone;
            previousZoneLevel = _currentZoneLevel;
            previousZoneWasTownOrHideout = previousZone is not null && ZoneClassifier.IsTownOrHideout(previousZone);
            closeEntryInventory = _currentZoneEntryInventory;
            xpGainedInPrevious = 0;
            closeVisitId = 0;
            closeDeaths = 0;
            closeExitXp = 0;

            if (ShouldInferDeathFromSameZoneInstanceResetLocked(zone, previousZone, previousZoneWasTownOrHideout))
                instanceResetDeathEvent = TryRecordDeathLocked(zone.Timestamp, previousZone, 0, countForCurrentZone: true);

            if (previousZone is not null && _currentZoneVisitId > 0)
            {
                xpGainedInPrevious = Math.Max(0, _previousXp - _currentZoneEntryXp);
                closeVisitId = _currentZoneVisitId;
                closeDeaths = _currentZoneDeaths;
                closeExitXp = _previousXp;
            }

            // When leaving a map zone, remember it so re-entries merge into one run
            if (previousZone is not null && !ZoneClassifier.IsTownOrHideout(previousZone) && _currentInstanceId != 0)
            {
                _lastMapZone = previousZone;
                _lastMapInstanceId = _currentInstanceId;
                _lastMapInstanceIdIsMemoryRaw = _currentInstanceIdIsMemoryRaw;
                _lastMapLeftAt = zone.Timestamp;
            }

            // Re-entering the same map after a town visit? Reuse the old instance ID for grouping
            effectiveInstanceId = zone.InstanceId;
            effectiveInstanceIdIsMemoryRaw = instanceIdIsMemoryRaw;
            if (!ZoneClassifier.IsTownOrHideout(zone.AreaName))
            {
                var expired = _lastMapLeftAt != default && (zone.Timestamp - _lastMapLeftAt) > LastMapExpiry;
                var sameClientSafeInstance =
                    zone.InstanceId != 0 &&
                    zone.InstanceId == _lastMapInstanceId &&
                    !_lastMapInstanceIdIsMemoryRaw &&
                    !instanceIdIsMemoryRaw;
                var lastMapWasCompleted = _lastMapInstanceId != 0 && _completedMapInstances.Contains(_lastMapInstanceId);
                if (!expired &&
                    previousZoneWasTownOrHideout &&
                    _lastMapZone is not null &&
                    string.Equals(_lastMapZone, zone.AreaName, StringComparison.OrdinalIgnoreCase) &&
                    _lastMapInstanceId != 0 &&
                    (!lastMapWasCompleted || sameClientSafeInstance))
                {
                    effectiveInstanceId = _lastMapInstanceId;
                    effectiveInstanceIdIsMemoryRaw = _lastMapInstanceIdIsMemoryRaw;
                    isReEntry = true;
                    _logger.LogInformation("Re-entry to {Zone} detected — reusing instance {Instance:X} for grouping", zone.AreaName, _lastMapInstanceId);
                }
                else
                {
                    // Entering a different map or expired — clear last map tracking
                    _lastMapZone = null;
                    _lastMapInstanceId = 0;
                    _lastMapInstanceIdIsMemoryRaw = false;
                }
            }

            _currentZone = zone.AreaName;
            _currentZoneLevel = zone.AreaLevel;
            _currentInstanceId = effectiveInstanceId;
            _currentInstanceIdIsMemoryRaw = effectiveInstanceId != 0 && effectiveInstanceIdIsMemoryRaw;
            CurrentMapCompleted = effectiveInstanceId != 0 && _completedMapInstances.Contains(effectiveInstanceId);
            _currentMapCompletionRecorded = CurrentMapCompleted;
            entryXp = _previousXp;
            _currentZoneEntryXp = entryXp;
            _currentZoneEnteredAt = zone.Timestamp;
            _currentZoneDeaths = 0;
            _currentZoneVisitId = 0;
            _currentZoneEntryInventory = GetFreshInventorySnapshotFallback(zone.Timestamp);
        }

        if (closeVisitId > 0)
        {
            var captureCurrencyDelta = previousZone is not null && !ZoneClassifier.IsTownOrHideout(previousZone);
            _ = CloseZoneVisitAsync(closeVisitId, closeExitXp, closeDeaths, zone.Timestamp, closeEntryInventory, captureCurrencyDelta, previousZone, previousZoneLevel);
        }

        if (instanceResetDeathEvent is not null)
        {
            ActivityOccurred?.Invoke(instanceResetDeathEvent);
            PublishCurrentSessionState(zone.Timestamp);
            _logger.LogInformation(
                "Death inferred from same-area instance reset in {Zone}: previous instance was replaced by {Instance:X}",
                previousZone ?? "unknown",
                zone.InstanceId);
        }

        // Set pending flag BEFORE the async call so the poll loop retry is armed immediately
        if (!ZoneClassifier.IsTownOrHideout(zone.AreaName) && !isReEntry)
        {
            _pendingMapModRead = true;
            _modRetryCount = 0;
            CurrentMapMods = null;
        }
        else if (ZoneClassifier.IsTownOrHideout(zone.AreaName))
        {
            _pendingMapModRead = false;
            CurrentMapMods = null;
        }
        // else: re-entry — keep existing CurrentMapMods and don't re-read mods

        // effectiveInstanceId was set inside the lock above — safe to use directly
        _ = OpenZoneVisitAsync(zone, entryXp, effectiveInstanceId);
        if (!ZoneClassifier.IsTownOrHideout(zone.AreaName))
            QueueEntryInventorySnapshot(effectiveInstanceId, zone.AreaName, zone.Timestamp);

        var zoneEvent = new ActivityEvent.ZoneChange(zone.Timestamp, zone.AreaName, previousZone, xpGainedInPrevious);
        lock (_lock) { _events.Add(zoneEvent); }
        ActivityOccurred?.Invoke(zoneEvent);
    }

    private bool ShouldInferDeathFromSameZoneInstanceResetLocked(
        ZoneChangeEvent zone,
        string? previousZone,
        bool previousZoneWasTownOrHideout)
    {
        return previousZone is not null &&
            !previousZoneWasTownOrHideout &&
            !ZoneClassifier.IsTownOrHideout(zone.AreaName) &&
            string.Equals(previousZone, zone.AreaName, StringComparison.OrdinalIgnoreCase) &&
            _currentInstanceId != 0 &&
            zone.InstanceId != 0 &&
            zone.InstanceId != _currentInstanceId &&
            !_currentMapCompletionRecorded;
    }

    private ActivityEvent.Death? TryRecordDeathLocked(
        DateTimeOffset now,
        string? zone,
        long xpLost,
        bool countForCurrentZone)
    {
        if (_lastDeathDetectedTime != default && now - _lastDeathDetectedTime <= DuplicateDeathWindow)
            return null;

        _lastDeathDetectedTime = now;
        _deaths++;

        if (countForCurrentZone)
            _currentZoneDeaths++;

        var deathEvent = new ActivityEvent.Death(now, zone, xpLost);
        _events.Add(deathEvent);
        return deathEvent;
    }

    private void PublishCurrentSessionState(DateTimeOffset now)
    {
        if (ActiveCharacter is null)
            return;

        var sessionState = BuildSessionState(_previousXp, _previousLevel, now);
        CurrentSession = sessionState;
        SessionUpdated?.Invoke(sessionState);
    }

    private bool ShouldIgnoreXpReading(GameXpReading reading, string? zone)
    {
        if (zone is null || !ZoneClassifier.IsTownOrHideout(zone))
            return false;

        if (!_awaitingFirstReading && reading.Experience == _previousXp && reading.Level == _previousLevel)
            return false;

        _logger.LogDebug(
            "Ignoring XP/level read in town or hideout {Zone}: Level={Level}, XP={Xp}; previous Level={PreviousLevel}, XP={PreviousXp}",
            zone,
            reading.Level,
            reading.Experience,
            _previousLevel,
            _previousXp);
        return true;
    }

    private bool ShouldIgnoreLevelReading(GameXpReading reading)
    {
        if (reading.Level < _previousLevel)
        {
            _logger.LogWarning(
                "Ignoring lower level memory read: Level={Level}, XP={Xp}; previous Level={PreviousLevel}, XP={PreviousXp}",
                reading.Level,
                reading.Experience,
                _previousLevel,
                _previousXp);
            _memoryReader.InvalidatePlayerCache();
            return true;
        }

        if (reading.Level <= _previousLevel)
            return false;

        if (reading.Level > _previousLevel + 1)
        {
            _logger.LogWarning(
                "Ignoring implausible level jump: Level={Level}, XP={Xp}; previous Level={PreviousLevel}, XP={PreviousXp}",
                reading.Level,
                reading.Experience,
                _previousLevel,
                _previousXp);
            _memoryReader.InvalidatePlayerCache();
            return true;
        }

        var requiredXp = Poe2XpTable.GetXpForLevel(reading.Level);
        if (requiredXp > 0 && reading.Experience < requiredXp)
        {
            _logger.LogWarning(
                "Ignoring level-up read with insufficient XP: Level={Level}, XP={Xp}, required XP={RequiredXp}",
                reading.Level,
                reading.Experience,
                requiredXp);
            _memoryReader.InvalidatePlayerCache();
            return true;
        }

        return false;
    }

    private async Task CloseZoneVisitAsync(
        int visitId,
        long exitXp,
        int deaths,
        DateTimeOffset exitedAt,
        IReadOnlyList<GameInventoryItem>? entryInventory,
        bool captureCurrencyDelta,
        string? zoneName,
        int areaLevel)
    {
        try
        {
            await _repository.CloseZoneVisitAsync(visitId, exitXp, deaths, exitedAt);

            if (captureCurrencyDelta)
            {
                var exitInventory = await TryReadExitCurrencyInventorySnapshotAsync(exitedAt);
                if (exitInventory is null)
                {
                    _logger.LogDebug("No exit inventory snapshot for zone visit {VisitId}", visitId);
                    return;
                }

                if (entryInventory is null && exitInventory.Count == 0)
                {
                    _logger.LogDebug("No entry inventory snapshot and empty exit inventory for zone visit {VisitId}", visitId);
                    return;
                }

                var deltas = InventorySnapshotDiffer.Diff(entryInventory ?? [], exitInventory);
                if (deltas.Count > 0)
                {
                    await _repository.AddZoneCurrencyDeltasAsync(visitId, deltas);
                    await RecordUnknownInventoryDeltasAsync(deltas, zoneName, areaLevel, exitedAt);
                    _logger.LogInformation("Stored {Count} currency deltas for zone visit {VisitId}", deltas.Count, visitId);

                    var currencyEvent = new ActivityEvent.CurrencyDelta(DateTimeOffset.UtcNow, visitId);
                    lock (_lock) { _events.Add(currencyEvent); }
                    ActivityOccurred?.Invoke(currencyEvent);
                }
                else
                {
                    _logger.LogDebug("No currency delta for zone visit {VisitId}", visitId);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to close zone visit {Id}", visitId);
        }
    }

    private async Task OpenZoneVisitAsync(ZoneChangeEvent zone, long entryXp, long effectiveInstanceId)
    {
        try
        {
            var visitId = await _repository.OpenZoneVisitAsync(
                _sessionId, zone.AreaName, zone.AreaLevel, _previousLevel, entryXp, effectiveInstanceId, zone.Timestamp);
            lock (_lock) { _currentZoneVisitId = visitId; }

            // Don't read mods here — the memory may still point to the previous area.
            // The poll loop retry (1s later) handles it once the game memory has settled.
            if (ZoneClassifier.IsTownOrHideout(zone.AreaName))
            {
                CurrentMapMods = null;
                _pendingMapModRead = false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to open zone visit for {Zone}", zone.AreaName);
        }
    }

    private void QueueEntryInventorySnapshot(long instanceId, string zoneName, DateTimeOffset enteredAt)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                for (var attempt = 0; attempt < 60; attempt++)
                {
                    await Task.Delay(attempt == 0 ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(1));

                    lock (_lock)
                    {
                        if (!string.Equals(_currentZone, zoneName, StringComparison.Ordinal) ||
                            _currentZoneEnteredAt != enteredAt ||
                            (instanceId != 0 && _currentInstanceId != instanceId))
                            return;
                        if (_currentZoneEntryInventory is not null)
                            return;
                    }

                    var snapshot = await TryReadCurrencyInventorySnapshotAsync(TimeSpan.FromSeconds(2));
                    if (snapshot is null)
                        continue;

                    lock (_lock)
                    {
                        if (string.Equals(_currentZone, zoneName, StringComparison.Ordinal) &&
                            _currentZoneEnteredAt == enteredAt &&
                            (instanceId == 0 || _currentInstanceId == instanceId))
                        {
                            _currentZoneEntryInventory = snapshot;
                            _logger.LogInformation("Captured entry inventory for {Zone}: {Count} currency stacks", zoneName, snapshot.Count);
                        }
                    }

                    return;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Entry inventory snapshot failed for {Zone}", zoneName);
            }
        });
    }

    private IReadOnlyList<GameInventoryItem>? GetFreshInventorySnapshotFallback(DateTimeOffset now)
    {
        if (_lastInventorySnapshot is null || _lastInventorySnapshotAt == default)
            return null;

        return now - _lastInventorySnapshotAt <= TimeSpan.FromSeconds(30)
            ? _lastInventorySnapshot
            : null;
    }

    private IReadOnlyList<GameInventoryItem>? GetInventorySnapshotAtOrAfter(DateTimeOffset timestamp)
    {
        lock (_lock)
        {
            return _lastInventorySnapshot is not null && _lastInventorySnapshotAt >= timestamp
                ? _lastInventorySnapshot
                : null;
        }
    }

    private void QueueInventorySnapshotWarmup()
    {
        _ = Task.Run(async () =>
        {
            try { await TryReadCurrencyInventorySnapshotAsync(TimeSpan.Zero); }
            catch (Exception ex) { _logger.LogDebug(ex, "Inventory snapshot warmup failed"); }
        });
    }

    private void QueueInventoryKeepAlive()
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _lastInventoryKeepAliveAt < InventoryKeepAliveInterval)
            return;

        _lastInventoryKeepAliveAt = now;
        if (System.Threading.Interlocked.Exchange(ref _inventoryKeepAliveQueued, 1) == 1)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                await TryReadCurrencyInventorySnapshotAsync(TimeSpan.Zero);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Inventory keepalive snapshot failed");
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _inventoryKeepAliveQueued, 0);
            }
        });
    }

    private async Task<IReadOnlyList<GameInventoryItem>?> TryReadCurrencyInventorySnapshotAsync(TimeSpan waitForReader)
    {
        if (!_memoryReader.IsConnected)
            return null;

        if (!await _inventorySnapshotLock.WaitAsync(waitForReader))
            return null;

        try
        {
            var items = await Task.Run(TryReadCurrencyInventorySnapshotCore);
            if (items is not null)
                await RecordUnknownInventoryItemsAsync(items, DateTimeOffset.UtcNow);
            return items;
        }
        finally
        {
            _inventorySnapshotLock.Release();
        }
    }

    private async Task<IReadOnlyList<GameInventoryItem>?> TryReadExitCurrencyInventorySnapshotAsync(DateTimeOffset exitedAt)
    {
        var deadline = DateTimeOffset.UtcNow + ExitInventorySnapshotRetryWindow;

        while (DateTimeOffset.UtcNow <= deadline)
        {
            var snapshot = await TryReadCurrencyInventorySnapshotAsync(TimeSpan.FromSeconds(10));
            if (snapshot is not null)
                return snapshot;

            var existingSnapshot = GetInventorySnapshotAtOrAfter(exitedAt);
            if (existingSnapshot is not null)
                return existingSnapshot;

            await Task.Delay(ExitInventorySnapshotRetryInterval);
        }

        return GetInventorySnapshotAtOrAfter(exitedAt);
    }

    private IReadOnlyList<GameInventoryItem>? TryReadCurrencyInventorySnapshotCore()
    {
        if (!_memoryReader.IsConnected)
            return null;

        try
        {
            var readStartedAt = DateTimeOffset.UtcNow;
            var items = _memoryReader.ReadInventoryItems();
            if (items is null)
                return null;

            lock (_lock)
            {
                _lastInventorySnapshot = items;
                _lastInventorySnapshotAt = readStartedAt;
            }

            return items;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Inventory snapshot read failed");
            return null;
        }
    }

    private async Task RecordUnknownInventoryItemsAsync(IReadOnlyList<GameInventoryItem> items, DateTimeOffset observedAt)
    {
        var unknown = items
            .Where(item => !item.IsMapped || !CurrencyItemCatalog.IsMappedInventoryItemId(item.ItemId))
            .GroupBy(item => item.ItemId, StringComparer.Ordinal)
            .Select(g => new
            {
                ItemId = g.Key,
                DisplayName = g.Last().DisplayName,
                StackSize = g.Sum(item => item.StackSize)
            })
            .ToList();

        if (unknown.Count == 0)
            return;

        string? character;
        string league;
        string? zone;
        int areaLevel;
        lock (_lock)
        {
            character = ActiveCharacter;
            league = _activeLeague ?? "Unknown";
            zone = _currentZone;
            areaLevel = _currentZoneLevel;
        }

        if (string.IsNullOrWhiteSpace(character))
            return;

        var hits = new List<UnknownInventoryItemHit>();
        foreach (var item in unknown)
        {
            if (!ShouldRecordUnknownInventorySnapshot(character, league, zone, item.ItemId, observedAt))
                continue;

            hits.Add(new UnknownInventoryItemHit(
                character,
                league,
                zone,
                areaLevel,
                item.ItemId,
                item.DisplayName,
                item.StackSize,
                null,
                observedAt));
        }

        if (hits.Count == 0)
            return;

        await _repository.AddUnknownInventoryItemsAsync(hits);
        _logger.LogWarning("Recorded {Count} unknown stackable inventory item IDs", hits.Count);
    }

    private bool ShouldRecordUnknownInventorySnapshot(string character, string league, string? zone, string itemId, DateTimeOffset now)
    {
        var key = $"{character}\u001f{league}\u001f{zone ?? ""}\u001f{itemId}";
        lock (_lock)
        {
            if (_unknownInventorySnapshotSeen.TryGetValue(key, out var lastSeen) &&
                now - lastSeen < UnknownInventoryTelemetryThrottle)
                return false;

            _unknownInventorySnapshotSeen[key] = now;
            return true;
        }
    }

    private async Task RecordUnknownInventoryDeltasAsync(
        IReadOnlyList<GameInventoryDelta> deltas,
        string? zoneName,
        int areaLevel,
        DateTimeOffset observedAt)
    {
        var unknown = deltas
            .Where(delta => !CurrencyItemCatalog.IsMappedInventoryItemId(delta.ItemId))
            .ToList();

        if (unknown.Count == 0)
            return;

        string? character;
        string league;
        lock (_lock)
        {
            character = ActiveCharacter;
            league = _activeLeague ?? "Unknown";
        }

        if (string.IsNullOrWhiteSpace(character))
            return;

        var hits = unknown
            .Select(delta => new UnknownInventoryItemHit(
                character,
                league,
                zoneName,
                areaLevel,
                delta.ItemId,
                delta.DisplayName,
                Math.Max(0, delta.QuantityDelta),
                delta.QuantityDelta,
                observedAt))
            .ToList();

        await _repository.AddUnknownInventoryItemsAsync(hits);
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(PollInterval, ct);

                if (!_memoryReader.IsConnected)
                {
                    var connected = await _memoryReader.TryConnectAsync();
                    if (connected)
                    {
                        _reconnectBackoffMs = 1000;
                        _awaitingFirstReading = true;
                        _pendingMapModRead = true;
                        _areaDataAfterReconnect = true;
                        QueueInventorySnapshotWarmup();
                        _logger.LogInformation("Reconnected to PoE2 process");
                    }
                    else
                    {
                        await Task.Delay(_reconnectBackoffMs, ct);
                        _reconnectBackoffMs = Math.Min(_reconnectBackoffMs * 2, 30_000);
                        continue;
                    }
                }

                await PollOnceAsync(ct);
                QueueInventoryKeepAlive();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "XP poll failed, will retry");
            }
        }
    }

    internal async Task PollOnceAsync(CancellationToken ct)
    {
        if (ActiveCharacter is null) return;

        var reading = _memoryReader.ReadXpData();

        if (reading is null)
        {
            _logger.LogDebug("Memory read returned null — game may be loading");
            return;
        }

        if (reading.Experience == 0 && _previousXp > 0)
        {
            _logger.LogDebug("Memory read returned XP=0 when previous was {PreviousXp} — treating as invalid", _previousXp);
            return;
        }

        // Detect stale memory reads: if the same XP value is returned for too many polls,
        // force-invalidate the player cache so the reader re-resolves the player entity.
        // Poll area data from memory — detect zone changes by AreaInstance pointer
        // _lastRawInstanceId tracks the raw pointer for dedup; _currentInstanceId is the effective grouping ID
        var areaData = _memoryReader.ReadAreaData();
        if (areaData is not null)
        {
            string? currentZoneName;
            long effectiveId;
            lock (_lock)
            {
                effectiveId = _currentInstanceId;
                currentZoneName = _currentZone;
            }

            var needsInstanceBackfill = effectiveId == 0 && currentZoneName is not null;
            var processReconnectSameZone =
                _areaDataAfterReconnect &&
                effectiveId != 0 &&
                currentZoneName is not null &&
                string.Equals(currentZoneName, areaData.ZoneName, StringComparison.OrdinalIgnoreCase);
            var shouldProcessAreaData =
                _lastRawInstanceId != areaData.InstanceId ||
                (_lastRawInstanceId == 0 && effectiveId == 0) ||
                needsInstanceBackfill;

            if (shouldProcessAreaData)
            {
                _lastRawInstanceId = areaData.InstanceId;

            if (effectiveId == 0 && currentZoneName is not null)
            {
                // Log watcher already set the zone (effectiveId=0). Wait for memory to confirm.
                if (string.Equals(currentZoneName, areaData.ZoneName, StringComparison.OrdinalIgnoreCase))
                {
                    // Memory confirms the log-detected zone — backfill the effective ID
                    int visitId;
                    lock (_lock)
                    {
                        _currentInstanceId = areaData.InstanceId;
                        _currentInstanceIdIsMemoryRaw = true;
                        CurrentMapCompleted = _completedMapInstances.Contains(areaData.InstanceId);
                        _currentMapCompletionRecorded = CurrentMapCompleted;
                        visitId = _currentZoneVisitId;
                    }
                    if (visitId > 0)
                    {
                        _ = _repository.UpdateZoneVisitInstanceIdAsync(visitId, areaData.InstanceId)
                            .ContinueWith(t =>
                            {
                                if (t.IsFaulted) _logger.LogError(t.Exception, "Failed to backfill InstanceId for visit {Id}", visitId);
                            }, TaskScheduler.Default);
                    }
                }
                // else: memory is reading stale data from the previous zone during transition — ignore
            }
                else if (currentZoneName is not null &&
                         string.Equals(currentZoneName, areaData.ZoneName, StringComparison.OrdinalIgnoreCase))
                {
                    bool currentMapCompleted;
                    bool currentInstanceIdIsMemoryRaw;
                    lock (_lock)
                    {
                        currentMapCompleted = CurrentMapCompleted;
                        currentInstanceIdIsMemoryRaw = _currentInstanceIdIsMemoryRaw;
                    }

                    if (currentMapCompleted &&
                        !processReconnectSameZone &&
                        currentInstanceIdIsMemoryRaw)
                    {
                        // Same map type opened after completing the previous one: the display
                        // name is identical, but the raw AreaInstance pointer identifies a new run.
                        var zoneEvent = new ZoneChangeEvent(areaData.ZoneName, areaData.MonsterLevel, DateTimeOffset.UtcNow, areaData.InstanceId);
                        OnZoneChanged(zoneEvent, instanceIdIsMemoryRaw: true);
                }
                else
                {
                    // Same zone name but different raw pointer — respawn or map reload.
                    // Don't touch _currentInstanceId (the effective grouping ID stays unchanged).
                    _logger.LogInformation("Instance pointer changed in same zone {Zone} (respawn/reload) — continuing existing visit", areaData.ZoneName);
                }
            }
            else
            {
                // First zone detection (currentZoneName is null) or genuinely different zone
                    var zoneEvent = new ZoneChangeEvent(areaData.ZoneName, areaData.MonsterLevel, DateTimeOffset.UtcNow, areaData.InstanceId);
                    OnZoneChanged(zoneEvent, instanceIdIsMemoryRaw: true);
                }

                _areaDataAfterReconnect = false;
            }
        }

        var now = DateTimeOffset.UtcNow;
        var xpDelta = reading.Experience - _previousXp;
        var rebasedSessionThisPoll = false;

        await PollMapCompletionAsync(now, ct);

        string? snapshotZone;
        lock (_lock) { snapshotZone = _currentZone; }

        if (ShouldIgnoreXpReading(reading, snapshotZone))
        {
            PublishCurrentSessionState(now);
            return;
        }

        if (_awaitingFirstReading)
        {
            _logger.LogInformation("First valid reading after connect/reconnect: Level={Level}, XP={Xp}", reading.Level, reading.Experience);
            _previousXp = reading.Experience;
            _previousLevel = reading.Level;
            _sessionStartXp = reading.Experience;
            _awaitingFirstReading = false;

            lock (_lock)
            {
                _recentSnapshots.Clear();
                _recentSnapshots.Add((now, reading.Experience));
            }
        }

        if (ShouldIgnoreLevelReading(reading))
        {
            PublishCurrentSessionState(now);
            return;
        }

        xpDelta = reading.Experience - _previousXp;

        if (reading.Experience == _lastPolledXp)
        {
            _staleXpCount++;
            if (_staleXpCount == StaleXpThreshold)
            {
                _logger.LogWarning("XP value {Xp} unchanged for {Count} consecutive polls - forcing player cache invalidation", reading.Experience, _staleXpCount);
                _memoryReader.InvalidatePlayerCache();
            }
        }
        else
        {
            _staleXpCount = 0;
        }
        _lastPolledXp = reading.Experience;

        _logger.LogDebug("Poll result: Level={Level}, XP={Xp}, Delta={Delta}",
            reading.Level, reading.Experience, xpDelta);

        var shouldWriteSnapshot = xpDelta != 0 || (now - _lastSnapshotWriteTime) >= SnapshotWriteInterval;
        if (shouldWriteSnapshot)
        {
            await _repository.AddSnapshotAsync(_sessionId, reading.Experience, reading.Level, snapshotZone, now, ct);
            _lastSnapshotWriteTime = now;
        }

        if (xpDelta < 0)
        {
            string? deathZone;
            var shouldCountDeath = false;
            ActivityEvent.Death? deathEvent = null;
            lock (_lock)
            {
                deathZone = _currentZone;
                shouldCountDeath =
                    reading.Level == _previousLevel &&
                    !string.IsNullOrWhiteSpace(deathZone) &&
                    !ZoneClassifier.IsTownOrHideout(deathZone);

                if (shouldCountDeath)
                    deathEvent = TryRecordDeathLocked(now, deathZone, Math.Abs(xpDelta), countForCurrentZone: true);
            }

            if (deathEvent is not null)
            {
                ActivityOccurred?.Invoke(deathEvent);
                _logger.LogInformation("Death detected via XP loss in {Zone}: lost {XpLost} XP", deathZone ?? "unknown", Math.Abs(xpDelta));
            }
            else if (!shouldCountDeath)
            {
                _logger.LogDebug(
                    "Ignoring XP loss of {XpLost} in {Zone} at level {Level} (previous level {PreviousLevel})",
                    Math.Abs(xpDelta), deathZone ?? "unknown", reading.Level, _previousLevel);
                _sessionStartXp = reading.Experience;
                _sessionStartTime = now;
                rebasedSessionThisPoll = true;
            }
            else
            {
                _logger.LogDebug("XP loss of {XpLost} matches a recently detected death, skipping duplicate count", Math.Abs(xpDelta));
            }
        }

        if (reading.Level > _previousLevel)
        {
            var levelEvent = new ActivityEvent.LevelUp(now, reading.Level);
            lock (_lock) { _events.Add(levelEvent); }
            ActivityOccurred?.Invoke(levelEvent);
            await _repository.AddLevelUpAsync(_sessionId, reading.Level, reading.Experience, now, ct);
            _logger.LogInformation("Level up: {Level}", reading.Level);
        }

        lock (_lock)
        {
            if (rebasedSessionThisPoll)
                _recentSnapshots.Clear();

            _recentSnapshots.Add((now, reading.Experience));
            PruneOldSnapshots(now);
        }

        _previousXp = reading.Experience;
        _previousLevel = reading.Level;

        // Retry map mod read if initial read returned empty (game was still loading)
        if (_pendingMapModRead && _memoryReader.IsConnected)
        {
            _modRetryCount++;
            if (_modRetryCount > MaxModRetries)
            {
                _logger.LogWarning("Map mod retry limit ({Max}) reached — giving up for this zone", MaxModRetries);
                _pendingMapModRead = false;
            }
            else
            {
                string? zone;
                int visitId;
                lock (_lock)
                {
                    zone = _currentZone;
                    visitId = _currentZoneVisitId;
                }

                if (zone is not null && !ZoneClassifier.IsTownOrHideout(zone))
                {
                    try
                    {
                        var mods = _memoryReader.ReadMapMods();
                        if (mods is { Count: >= MinModsForValidMap })
                        {
                            CurrentMapMods = mods;
                            if (visitId > 0)
                            {
                                await _repository.AddZoneMapModsAsync(visitId, mods);
                                _pendingMapModRead = false;
                                _logger.LogInformation("Map mod retry succeeded: {Count} mods for {Zone} (attempt {N})", mods.Count, zone, _modRetryCount);
                            }
                            else
                            {
                                _logger.LogDebug("Map mod retry found {Count} mods but visitId=0, will retry to persist", mods.Count);
                            }
                        }
                        else if (mods is { Count: > 0 })
                        {
                            _logger.LogDebug("Map mod retry rejected stale read: {Count} mods (need {Min}) for {Zone} (attempt {N})", mods.Count, MinModsForValidMap, zone, _modRetryCount);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Map mod retry failed for {Zone}, will retry", zone);
                    }
                }
                else
                {
                    _pendingMapModRead = false;
                }
            }
        }

        var sessionState = BuildSessionState(reading.Experience, reading.Level, now);
        CurrentSession = sessionState;
        SessionUpdated?.Invoke(sessionState);
    }

    private async Task PollMapCompletionAsync(DateTimeOffset now, CancellationToken ct)
    {
        string? zone;
        int visitId;
        long effectiveInstanceId;
        long rawInstanceId;
        bool alreadyRecorded;
        IReadOnlyList<GameMapMod>? currentMapMods;
        lock (_lock)
        {
            zone = _currentZone;
            visitId = _currentZoneVisitId;
            effectiveInstanceId = _currentInstanceId;
            rawInstanceId = _lastRawInstanceId;
            alreadyRecorded = _currentMapCompletionRecorded;
            currentMapMods = CurrentMapMods;
        }

        if (zone is null || ZoneClassifier.IsTownOrHideout(zone) || alreadyRecorded || effectiveInstanceId == 0)
            return;

        GameMapCompletionReading? completion;
        try
        {
            completion = _memoryReader.ReadMapCompletion();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Map completion read failed for {Zone}", zone);
            return;
        }

        if (completion is null || completion.InstanceId != rawInstanceId || !IsValidMapObjectiveVector(completion))
            return;

        MapCompletionBaseline baseline;
        lock (_lock)
        {
            if (!_mapCompletionBaselines.TryGetValue(effectiveInstanceId, out baseline))
            {
                if (!IsValidMapObjectiveBaseline(completion))
                    return;

                baseline = new MapCompletionBaseline(completion.InstanceId, completion.ObjectiveCount, completion.ObjectiveCapacity);
                _mapCompletionBaselines[effectiveInstanceId] = baseline;
                _logger.LogDebug("Captured map completion baseline for {Zone}: objectives {Count}/{Capacity}",
                    zone, baseline.ObjectiveCount, baseline.ObjectiveCapacity);
                return;
            }

            if (baseline.RawInstanceId != completion.InstanceId ||
                baseline.ObjectiveCapacity != completion.ObjectiveCapacity)
            {
                if (!IsValidMapObjectiveBaseline(completion))
                    return;

                baseline = new MapCompletionBaseline(completion.InstanceId, completion.ObjectiveCount, completion.ObjectiveCapacity);
                _mapCompletionBaselines[effectiveInstanceId] = baseline;
                _logger.LogDebug("Reset map completion baseline for {Zone}: objectives {Count}/{Capacity}, raw instance {Instance:X}",
                    zone, baseline.ObjectiveCount, baseline.ObjectiveCapacity, baseline.RawInstanceId);
                return;
            }
        }

        if (!IsMainMapObjectiveCompleted(completion, baseline))
            return;

        if (HasObjectiveBearingSideContent(currentMapMods))
        {
            _logger.LogDebug("Ignoring map objective-vector shrink for {Zone}: map has side-content objectives", zone);
            return;
        }

        lock (_lock)
        {
            if (_currentMapCompletionRecorded)
                return;

            zone = _currentZone;
            visitId = _currentZoneVisitId;
            effectiveInstanceId = _currentInstanceId;
            if (zone is null || ZoneClassifier.IsTownOrHideout(zone) || visitId <= 0 || effectiveInstanceId == 0)
            {
                CurrentMapCompleted = true;
                return;
            }

            CurrentMapCompleted = true;
        }

        await _repository.MarkZoneVisitCompletedAsync(visitId, now, ct);

        lock (_lock)
        {
            if (effectiveInstanceId != 0)
                _completedMapInstances.Add(effectiveInstanceId);
            if (_currentInstanceId == effectiveInstanceId)
                _currentMapCompletionRecorded = true;
        }

        var completedEvent = new ActivityEvent.MapCompleted(now, zone);
        lock (_lock) { _events.Add(completedEvent); }
        ActivityOccurred?.Invoke(completedEvent);
        _logger.LogInformation("Map completed: {Zone} (objectives {Count}/{Capacity}, baseline {BaselineCount}/{BaselineCapacity})",
            zone,
            completion.ObjectiveCount,
            completion.ObjectiveCapacity,
            baseline.ObjectiveCount,
            baseline.ObjectiveCapacity);
    }

    private static bool IsValidMapObjectiveVector(GameMapCompletionReading completion) =>
        completion.ObjectiveCapacity >= 2 &&
        completion.ObjectiveCount >= 0 &&
        completion.ObjectiveCount <= completion.ObjectiveCapacity;

    private static bool IsValidMapObjectiveBaseline(GameMapCompletionReading completion) =>
        IsValidMapObjectiveVector(completion) &&
        completion.ObjectiveCount > 0;

    private static bool IsMainMapObjectiveCompleted(
        GameMapCompletionReading completion,
        MapCompletionBaseline baseline) =>
        IsValidMapObjectiveVector(completion) &&
        baseline.ObjectiveCount > 0 &&
        completion.ObjectiveCount < baseline.ObjectiveCount;

    private static bool HasObjectiveBearingSideContent(IReadOnlyList<GameMapMod>? mods) =>
        mods is not null &&
        mods.Any(mod => mod.Value != 0 && ObjectiveBearingSideContentMods.Contains(mod.ModName));

    private void OnPlayerSlain(string characterName)
    {
        if (!IsTracking || ActiveCharacter is null) return;
        if (!string.Equals(characterName, ActiveCharacter, StringComparison.OrdinalIgnoreCase)) return;

        var now = DateTimeOffset.UtcNow;
        string? deathZone;
        ActivityEvent.Death? deathEvent;
        lock (_lock)
        {
            deathZone = _currentZone;
            deathEvent = TryRecordDeathLocked(now, deathZone, 0, countForCurrentZone: true);
        }

        if (deathEvent is null)
        {
            _logger.LogDebug("Ignoring duplicate slain log event for {Character}", ActiveCharacter);
            return;
        }

        ActivityOccurred?.Invoke(deathEvent);
        PublishCurrentSessionState(now);
        _logger.LogWarning("Character {Character} has been slain in {Zone}", ActiveCharacter, deathZone ?? "unknown");
    }

    private void PruneOldSnapshots(DateTimeOffset now)
    {
        var cutoff = now - XpWindowDuration;
        _recentSnapshots.RemoveAll(s => s.Time < cutoff);
    }

    private (double Total, double MappingOnly) CalculateXpPerHour(DateTimeOffset now)
    {
        if (_recentSnapshots.Count < 2) return (0, 0);

        long totalXp = 0;
        double totalSeconds = 0;   // all non-AFK time (includes idle in town)
        double activeSeconds = 0;  // only intervals where XP was gained

        for (var i = 1; i < _recentSnapshots.Count; i++)
        {
            var gap = _recentSnapshots[i].Time - _recentSnapshots[i - 1].Time;
            if (gap > IdleThreshold) continue; // exclude AFK gaps

            var delta = _recentSnapshots[i].Xp - _recentSnapshots[i - 1].Xp;
            totalSeconds += gap.TotalSeconds;
            if (delta > 0)
            {
                totalXp += delta;
                activeSeconds += gap.TotalSeconds;
            }
        }

        if (totalSeconds <= 0 || totalXp <= 0) return (0, 0);

        var total = totalXp / (totalSeconds / 3600.0);
        var mappingOnly = activeSeconds > 0 ? totalXp / (activeSeconds / 3600.0) : 0;
        return (total, mappingOnly);
    }

    private XpSessionState BuildSessionState(long currentXp, int level, DateTimeOffset now)
    {
        var xpGained = currentXp - _sessionStartXp;
        double xpPerHour, mappingXpPerHour;
        lock (_lock)
        {
            var rates = CalculateXpPerHour(now);
            xpPerHour = rates.Total;
            mappingXpPerHour = rates.MappingOnly;
        }
        var percent = Poe2XpTable.GetPercentToNextLevel(level, currentXp);
        var xpToNext = Poe2XpTable.GetXpToNextLevel(level);

        TimeSpan? eta = null;
        if (xpPerHour > 0 && xpToNext > 0)
        {
            var xpRemaining = Poe2XpTable.GetXpForLevel(level + 1) - currentXp;
            if (xpRemaining > 0)
                eta = TimeSpan.FromHours(xpRemaining / xpPerHour);
        }

        return new XpSessionState
        {
            CharacterName = ActiveCharacter!,
            SessionLabel = _currentSessionLabel,
            Level = level,
            SessionStartXp = _sessionStartXp,
            CurrentXp = currentXp,
            XpGainedThisSession = xpGained,
            XpPerHour = xpPerHour,
            MappingXpPerHour = mappingXpPerHour,
            SessionStart = _sessionStartTime,
            Elapsed = now - _sessionStartTime,
            Deaths = _deaths,
            PercentToNextLevel = percent,
            EstimatedTimeToLevel = eta
        };
    }

    public async Task<IReadOnlyList<ZoneXpSummary>> GetZoneStatsAsync(CancellationToken ct = default)
    {
        if (!IsTracking || ActiveCharacter is null)
            return [];

        var dbStats = await _repository.GetAllTimeZoneStatsAsync(ActiveCharacter, 50, ct);

        // Merge in the current in-progress zone visit (not yet in DB because ExitXp is null)
        string? liveZone;
        int liveLevel;
        long liveXp;
        int liveDeaths;
        DateTimeOffset liveEnteredAt;
        lock (_lock)
        {
            liveZone = _currentZone;
            liveLevel = _currentZoneLevel;
            liveXp = Math.Max(0, _previousXp - _currentZoneEntryXp);
            liveDeaths = _currentZoneDeaths;
            liveEnteredAt = _currentZoneEnteredAt;
        }

        if (liveZone is null || ZoneClassifier.IsTownOrHideout(liveZone))
            return dbStats;

        var liveSeconds = (DateTimeOffset.UtcNow - liveEnteredAt).TotalSeconds;

        // Find existing DB entry for this zone+level and merge, or add as new
        var result = dbStats.ToList();
        var existing = result.FindIndex(z =>
            string.Equals(z.ZoneName, liveZone, StringComparison.Ordinal) && z.AreaLevel == liveLevel);

        if (existing >= 0)
        {
            var e = result[existing];
            result[existing] = new ZoneXpSummary(
                e.ZoneName, e.AreaLevel, e.VisitCount + 1,
                e.TotalXpGained + liveXp, e.TotalSeconds + liveSeconds,
                e.Deaths + liveDeaths);
        }
        else if (liveXp > 0 || liveSeconds > 10)
        {
            result.Add(new ZoneXpSummary(liveZone, liveLevel, 1, liveXp, liveSeconds, liveDeaths));
        }

        return result.OrderByDescending(z => z.XpPerHour).ToList();
    }

    public async Task<IReadOnlyList<SessionSummary>> GetSessionHistoryAsync(string characterName, CancellationToken ct = default)
    {
        return await _repository.GetSessionHistoryAsync(characterName, 20, ct);
    }

    public async Task<IReadOnlyList<ZoneXpSummary>> GetAllTimeZoneStatsAsync(string characterName, CancellationToken ct = default)
    {
        return await _repository.GetAllTimeZoneStatsAsync(characterName, 15, ct);
    }

    public async Task<IReadOnlyList<ModEffectiveness>> GetModEffectivenessAsync(string characterName, CancellationToken ct = default)
    {
        return await _repository.GetModEffectivenessAsync(characterName, 20, ct);
    }

    public async Task<Dictionary<string, IReadOnlyList<ZoneVisitMods>>> GetZoneModsAsync(CancellationToken ct = default)
    {
        if (!IsTracking || ActiveCharacter is null)
            return new();

        var dbMods = await _repository.GetZoneVisitModsAsync(ActiveCharacter, ct);

        // Add live mods for the current zone visit (not yet in DB)
        string? currentZone;
        DateTimeOffset enteredAt;
        long liveXp;
        lock (_lock)
        {
            currentZone = _currentZone;
            enteredAt = _currentZoneEnteredAt;
            liveXp = Math.Max(0, _previousXp - _currentZoneEntryXp);
        }

        if (currentZone is not null && CurrentMapMods is { Count: > 0 } liveMods)
        {
            var liveEntry = new ZoneVisitMods(enteredAt, liveXp, liveMods);
            if (dbMods.TryGetValue(currentZone, out var existing))
            {
                // Prepend live visit (most recent first); remove stale DB entry for same timestamp
                var merged = new List<ZoneVisitMods> { liveEntry };
                merged.AddRange(existing.Where(v => v.EnteredAt != enteredAt));
                dbMods[currentZone] = merged;
            }
            else
            {
                dbMods[currentZone] = [liveEntry];
            }
        }

        return dbMods;
    }

    public async Task<IReadOnlyList<MapRunSummary>> GetMapRunsAsync(CancellationToken ct = default)
    {
        if (!IsTracking || ActiveCharacter is null)
            return [];

        var runs = (await _repository.GetMapRunsAsync(ActiveCharacter, 50, ct)).ToList();

        // Merge current live visit
        string? liveZone;
        int liveLevel;
        long liveInstanceId;
        long liveXp;
        int liveDeaths;
        DateTimeOffset liveEnteredAt;
        int livePlayerLevel;
        bool liveCompleted;
        lock (_lock)
        {
            liveZone = _currentZone;
            liveLevel = _currentZoneLevel;
            liveInstanceId = _currentInstanceId;
            liveXp = Math.Max(0, _previousXp - _currentZoneEntryXp);
            liveDeaths = _currentZoneDeaths;
            liveEnteredAt = _currentZoneEnteredAt;
            livePlayerLevel = _previousLevel;
            liveCompleted = CurrentMapCompleted;
        }

        if (liveZone is not null && !ZoneClassifier.IsTownOrHideout(liveZone))
        {
            var liveMods = CurrentMapMods ?? (IReadOnlyList<GameMapMod>)[];
            var liveSeconds = (DateTimeOffset.UtcNow - liveEnteredAt).TotalSeconds;

            // Find existing run for this instance (re-entry from hideout)
            var existing = liveInstanceId != 0
                ? runs.FindIndex(r => r.InstanceId == liveInstanceId)
                : -1;

            if (existing >= 0)
            {
                var e = runs[existing];
                runs[existing] = new MapRunSummary(
                    e.ZoneName, e.AreaLevel, e.InstanceId,
                    e.Entries + 1, e.TotalXpGained + liveXp, e.TotalSeconds + liveSeconds,
                    e.Deaths + liveDeaths, e.FirstEnteredAt,
                    e.Mods.Count > 0 ? e.Mods : liveMods, e.PlayerLevel > 0 ? e.PlayerLevel : livePlayerLevel,
                    e.Completed || liveCompleted, e.CompletedAt, e.CurrencyDeltas);
            }
            else
            {
                runs.Insert(0, new MapRunSummary(
                    liveZone, liveLevel, liveInstanceId,
                    1, liveXp, liveSeconds, liveDeaths,
                    liveEnteredAt, liveMods, livePlayerLevel, liveCompleted));
            }
        }

        return runs;
    }

    public async Task DeleteMapRunAsync(MapRunSummary run, CancellationToken ct = default)
    {
        if (ActiveCharacter is null) return;
        await _repository.DeleteZoneVisitsByInstanceAsync(ActiveCharacter, run.InstanceId, run.FirstEnteredAt, ct);
    }

    public Task<IReadOnlyList<SessionLootSummary>> GetSessionLootAsync(string characterName, CancellationToken ct = default)
        => _repository.GetSessionLootAsync(characterName, 30, ct);

    public async Task<IReadOnlyList<UnknownInventoryItemObservation>> GetUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default)
    {
        var items = await _repository.GetUnknownInventoryItemsAsync(characterName, 100, ct);
        return items
            .Where(item => !CurrencyItemCatalog.IsMappedInventoryItemId(item.ItemId))
            .ToList();
    }

    public Task ClearUnknownInventoryItemsAsync(string? characterName = null, CancellationToken ct = default)
        => _repository.ClearUnknownInventoryItemsAsync(characterName, ct);

    public Task<IReadOnlyList<MapTierEntry>> GetMapTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
        => _repository.GetMapTierListAsync(characterName, levelDelta, ct);

    public Task<IReadOnlyList<LevelTierEntry>> GetLevelTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
        => _repository.GetLevelTierListAsync(characterName, levelDelta, ct);

    public Task<IReadOnlyList<ModTierEntry>> GetModTierListAsync(string characterName, int? levelDelta = null, CancellationToken ct = default)
        => _repository.GetModTierListAsync(characterName, levelDelta, ct);

    public Task<IReadOnlyList<int>> GetAvailableDeltasAsync(string characterName, CancellationToken ct = default)
        => _repository.GetAvailableDeltasAsync(characterName, ct);

    public void Dispose()
    {
        StopTracking();
        _inventorySnapshotLock.Dispose();
    }
}
