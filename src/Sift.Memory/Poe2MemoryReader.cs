using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;
using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;

namespace Sift.Memory;

[SupportedOSPlatform("windows")]
public sealed class Poe2MemoryReader : IGameMemoryReader
{
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint MEM_COMMIT = 0x1000;
    private const uint PAGE_NOACCESS = 0x01;
    private const uint PAGE_GUARD = 0x100;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(
        SafeProcessHandle hProcess, nint lpBaseAddress, byte[] lpBuffer, int nSize, out nint lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int VirtualQueryEx(
        SafeProcessHandle hProcess, nint lpAddress, out MemoryBasicInformation64 lpBuffer, uint dwLength);

    private record ResolvedAddresses(
        SafeProcessHandle Handle,
        nint ModuleBase,
        int ModuleSize,
        nint GameStatePtr,
        int ProcessId);

    private readonly ILogger<Poe2MemoryReader> _logger;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private ResolvedAddresses? _resolved;
    private nint _cachedPlayerComponent;
    private nint _cachedAreaInstance;
    private nint _cachedPlayerInventory;
    private int _cachedAreaInstanceDataOffset = Poe2Offsets.InGameState_AreaInstanceData;
    private int _cachedWorldAreaRefOffset = Poe2Offsets.AreaInstance_WorldAreaRef;
    private int _cachedEntityListOffset = Poe2Offsets.AreaInstance_EntityList;
    private int _cachedPlayerXpOffset = Poe2Offsets.Player_Xp;
    private int _cachedPlayerLevelOffset = Poe2Offsets.Player_Level;
    private int _cachedMapModStatsOffset = Poe2Offsets.AreaInstance_MapModStats;
    private long _lastInventoryDiscoveryFailureTicks;
    private int _inventoryDiscoveryActive;
    private List<MemoryBasicInformation64>? _inventoryDiscoveryRegions;
    private int _inventoryDiscoveryRegionIndex;
    private ulong _inventoryDiscoveryRegionPosition;
    private bool _inventoryDiscoveryExhausted;
    private int _inventoryDiscoveryProcessId;
    private static readonly TimeSpan InventoryDiscoveryFailureCooldown = TimeSpan.FromSeconds(10);
    private const int InventoryDiscoveryMaxScanMilliseconds = 5_000;
    private static readonly HashSet<string> RejectedZoneStringHints = new(StringComparer.OrdinalIgnoreCase)
    {
        "Neck",
        "Ring",
        "Belt",
        "Gloves",
        "Boots",
        "Helmet",
        "Body Armour",
        "Weapon",
        "Offhand",
        "Flask",
    };

    public bool IsConnected => _resolved is not null && !_resolved.Handle.IsInvalid && !_resolved.Handle.IsClosed;

    public Poe2MemoryReader(ILogger<Poe2MemoryReader> logger)
    {
        _logger = logger;
    }

    public async Task<bool> TryConnectAsync()
    {
        if (!await _connectLock.WaitAsync(0))
            return IsConnected;

        try
        {
            var oldResolved = Interlocked.Exchange(ref _resolved, null);
            Interlocked.Exchange(ref _cachedPlayerComponent, nint.Zero);
            Interlocked.Exchange(ref _cachedAreaInstance, nint.Zero);
            Interlocked.Exchange(ref _cachedPlayerInventory, nint.Zero);
            Interlocked.Exchange(ref _lastInventoryDiscoveryFailureTicks, 0);
            ResetInventoryDiscoveryState();

            if (oldResolved is not null)
                oldResolved.Handle.Dispose();

            var process = FindPoe2Process();
            if (process is null)
            {
                _logger.LogDebug("PoE2 process not found");
                return false;
            }

            nint moduleBase;
            int moduleSize;
            int processId = process.Id;

            try
            {
                var mainModule = process.MainModule;
                if (mainModule is null)
                {
                    _logger.LogWarning("Could not access PoE2 main module — run Sift as administrator?");
                    return false;
                }
                moduleBase = mainModule.BaseAddress;
                moduleSize = mainModule.ModuleMemorySize;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not access PoE2 main module — run Sift as administrator?");
                return false;
            }
            finally
            {
                process.Dispose();
            }

            var handle = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, processId);
            if (handle.IsInvalid)
            {
                _logger.LogWarning("OpenProcess failed for PoE2 (pid {Pid}) — run Sift as administrator?", processId);
                return false;
            }

            const int maxModuleSize = 512 * 1024 * 1024;
            if (moduleSize <= 0 || moduleSize > maxModuleSize)
            {
                _logger.LogError("PoE2 module size {Size} exceeds safety cap, aborting connect", moduleSize);
                handle.Dispose();
                return false;
            }

            return await Task.Run(() =>
            {
                var moduleBytes = new byte[moduleSize];
                if (!ReadProcessMemory(handle, moduleBase, moduleBytes, moduleSize, out _))
                {
                    _logger.LogError("Failed to read PoE2 module memory");
                    handle.Dispose();
                    return false;
                }

                var patternOffset = ScanForPattern(moduleBytes, Poe2Offsets.GameStatePattern, Poe2Offsets.GameStatePatternMask);
                if (patternOffset is null)
                {
                    _logger.LogError("PoE2 memory pattern not found — game may have been patched. Check for Sift updates.");
                    handle.Dispose();
                    return false;
                }

                var matchAddr = (long)moduleBase + patternOffset.Value;
                var rip32 = BitConverter.ToInt32(moduleBytes, patternOffset.Value + Poe2Offsets.GameStatePatternRipOffset);
                var gameStatePtr = (nint)CalculateRipRelativeAddress(matchAddr, Poe2Offsets.GameStatePatternRipOffset, rip32);

                // Validate we can read the game state chain
                var gameStateObj = ReadPointer(handle, gameStatePtr);
                if (gameStateObj == nint.Zero)
                {
                    _logger.LogWarning("Game state pointer is null — game may still be loading");
                    handle.Dispose();
                    return false;
                }

                // Verify InGameState is accessible (inline buffer, index 4)
                var inGameStateAddr = ReadPointer(handle,
                    gameStateObj + Poe2Offsets.GameState_StatesBuffer + Poe2Offsets.InGameStateIndex * Poe2Offsets.GameStateBufferEntrySize);

                if (inGameStateAddr == nint.Zero)
                {
                    _logger.LogDebug("InGameState pointer is null — game may be on login screen");
                    handle.Dispose();
                    return false;
                }

                var newResolved = new ResolvedAddresses(handle, moduleBase, moduleSize, gameStatePtr, processId);
                Interlocked.Exchange(ref _resolved, newResolved);
                _logger.LogInformation("Connected to PoE2 (pid {Pid}), game state at 0x{Addr:X}", processId, (long)gameStatePtr);
                return true;
            });
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public GameXpReading? ReadXpData()
    {
        var resolved = _resolved;
        if (resolved is null)
            return null;

        if (resolved.Handle.IsInvalid || resolved.Handle.IsClosed)
        {
            MarkStale();
            return null;
        }

        var gameStateObj = ReadPointer(resolved.Handle, resolved.GameStatePtr);
        if (gameStateObj == nint.Zero) return null;

        var inGameState = ReadInGameState(resolved.Handle, gameStateObj);
        if (inGameState == nint.Zero) return null;

        var areaInstance = ResolveAreaInstance(resolved.Handle, inGameState);
        if (areaInstance == nint.Zero) return null;

        var playerComponent = Volatile.Read(ref _cachedPlayerComponent);
        var cachedArea = Volatile.Read(ref _cachedAreaInstance);

        // If the areaInstance pointer changed (zone transition), the cached player component
        // points to the old zone's entity and will return stale XP. Force re-resolve.
        if (playerComponent != nint.Zero && cachedArea == areaInstance)
        {
            var cachedReading = ReadPlayerXpLevel(resolved.Handle, playerComponent);
            if (cachedReading is not null)
                return cachedReading;

            Interlocked.Exchange(ref _cachedPlayerComponent, nint.Zero);
        }

        playerComponent = FindPlayerComponent(resolved.Handle, areaInstance);
        if (playerComponent == nint.Zero) return null;

        Interlocked.Exchange(ref _cachedPlayerComponent, playerComponent);
        Interlocked.Exchange(ref _cachedAreaInstance, areaInstance);
        return ReadPlayerXpLevel(resolved.Handle, playerComponent);
    }

    public GameAreaData? ReadAreaData()
    {
        var resolved = _resolved;
        if (resolved is null)
            return null;

        if (resolved.Handle.IsInvalid || resolved.Handle.IsClosed)
        {
            MarkStale();
            return null;
        }

        var gameStateObj = ReadPointer(resolved.Handle, resolved.GameStatePtr);
        if (gameStateObj == nint.Zero) return null;

        var inGameState = ReadInGameState(resolved.Handle, gameStateObj);
        if (inGameState == nint.Zero) return null;

        var areaInstance = ResolveAreaInstance(resolved.Handle, inGameState);
        if (areaInstance == nint.Zero) return null;

        var zoneName = ReadZoneName(resolved.Handle, areaInstance);
        if (zoneName is null) return null;

        var monsterLevel = ReadInt32(resolved.Handle, areaInstance + Poe2Offsets.AreaInstance_MonsterLevel);
        var baseLevel = ReadInt32(resolved.Handle, areaInstance + Poe2Offsets.AreaInstance_BaseAreaLevel);

        if (monsterLevel <= 0 || monsterLevel > 100 || baseLevel <= 0 || baseLevel > 100)
            return null;

        return new GameAreaData(zoneName, monsterLevel, baseLevel, (long)areaInstance);
    }

    public GameMapCompletionReading? ReadMapCompletion()
    {
        var resolved = _resolved;
        if (resolved is null)
            return null;

        if (resolved.Handle.IsInvalid || resolved.Handle.IsClosed)
        {
            MarkStale();
            return null;
        }

        var gameStateObj = ReadPointer(resolved.Handle, resolved.GameStatePtr);
        if (gameStateObj == nint.Zero) return null;

        var inGameState = ReadInGameState(resolved.Handle, gameStateObj);
        if (inGameState == nint.Zero) return null;

        var areaInstance = ResolveAreaInstance(resolved.Handle, inGameState);
        if (areaInstance == nint.Zero) return null;

        var vectorAddr = areaInstance + Poe2Offsets.AreaInstance_MapCompletionVector;
        var begin = ReadPointer(resolved.Handle, vectorAddr + Poe2Offsets.StdVector_Begin);
        var end = ReadPointer(resolved.Handle, vectorAddr + Poe2Offsets.StdVector_End);
        var capacity = ReadPointer(resolved.Handle, vectorAddr + Poe2Offsets.StdVector_Capacity);

        if (begin == nint.Zero || end == nint.Zero || capacity == nint.Zero)
            return null;

        var liveBytes = (long)end - (long)begin;
        var capacityBytes = (long)capacity - (long)begin;
        if (liveBytes < 0 || capacityBytes < liveBytes || capacityBytes > 0x4000)
            return null;
        if (liveBytes % Poe2Offsets.MapCompletionVectorEntry_Size != 0 ||
            capacityBytes % Poe2Offsets.MapCompletionVectorEntry_Size != 0)
            return null;

        var objectiveCount = (int)(liveBytes / Poe2Offsets.MapCompletionVectorEntry_Size);
        var objectiveCapacity = (int)(capacityBytes / Poe2Offsets.MapCompletionVectorEntry_Size);
        if (objectiveCount <= 0 || objectiveCapacity <= 0)
            return null;

        return new GameMapCompletionReading((long)areaInstance, objectiveCount, objectiveCapacity);
    }

    private nint ReadInGameState(SafeProcessHandle handle, nint gameStateObj) =>
        ReadPointer(handle,
            gameStateObj + Poe2Offsets.GameState_StatesBuffer + Poe2Offsets.InGameStateIndex * Poe2Offsets.GameStateBufferEntrySize);

    private nint ResolveAreaInstance(SafeProcessHandle handle, nint inGameState)
    {
        var cachedOffset = Volatile.Read(ref _cachedAreaInstanceDataOffset);
        var areaInstance = ReadAreaInstanceAtOffset(handle, inGameState, cachedOffset);
        if (LooksLikeAreaInstance(handle, areaInstance))
            return areaInstance;

        if (cachedOffset != Poe2Offsets.InGameState_AreaInstanceData)
        {
            areaInstance = ReadAreaInstanceAtOffset(handle, inGameState, Poe2Offsets.InGameState_AreaInstanceData);
            if (LooksLikeAreaInstance(handle, areaInstance))
            {
                Interlocked.Exchange(ref _cachedAreaInstanceDataOffset, Poe2Offsets.InGameState_AreaInstanceData);
                return areaInstance;
            }
        }

        var discovered = DiscoverAreaInstanceDataOffset(handle, inGameState);
        if (discovered is null)
            return nint.Zero;

        Interlocked.Exchange(ref _cachedAreaInstanceDataOffset, discovered.Value.Offset);
        if (discovered.Value.Offset != Poe2Offsets.InGameState_AreaInstanceData)
        {
            _logger.LogInformation("Discovered AreaInstance at InGameState+0x{Offset:X}",
                discovered.Value.Offset);
        }

        return discovered.Value.AreaInstance;
    }

    private nint ReadAreaInstanceAtOffset(SafeProcessHandle handle, nint inGameState, int offset)
    {
        var areaInstance = ReadPointer(handle, inGameState + offset);
        return IsPlausiblePointer(areaInstance) ? areaInstance : nint.Zero;
    }

    private (int Offset, nint AreaInstance)? DiscoverAreaInstanceDataOffset(SafeProcessHandle handle, nint inGameState)
    {
        for (var offset = 0x200; offset <= 0x500; offset += nint.Size)
        {
            var areaInstance = ReadAreaInstanceAtOffset(handle, inGameState, offset);
            if (areaInstance == nint.Zero)
                continue;

            if (LooksLikeAreaInstance(handle, areaInstance))
                return (offset, areaInstance);
        }

        return null;
    }

    private bool LooksLikeAreaInstance(SafeProcessHandle handle, nint areaInstance)
    {
        if (!IsPlausiblePointer(areaInstance))
            return false;

        var monsterLevel = ReadInt32(handle, areaInstance + Poe2Offsets.AreaInstance_MonsterLevel);
        var baseLevel = ReadInt32(handle, areaInstance + Poe2Offsets.AreaInstance_BaseAreaLevel);
        if (monsterLevel is > 0 and <= 100 && baseLevel is >= 0 and <= 100)
            return true;

        var worldAreaOffset = Volatile.Read(ref _cachedWorldAreaRefOffset);
        if (TryReadZoneNameAtWorldAreaRefOffset(handle, areaInstance, worldAreaOffset, strict: true) is not null)
            return true;

        if (worldAreaOffset != Poe2Offsets.AreaInstance_WorldAreaRef &&
            TryReadZoneNameAtWorldAreaRefOffset(handle, areaInstance, Poe2Offsets.AreaInstance_WorldAreaRef, strict: true) is not null)
        {
            return true;
        }

        var entityListOffset = Volatile.Read(ref _cachedEntityListOffset);
        if (FindPlayerComponentAtEntityListOffset(handle, areaInstance, entityListOffset) != nint.Zero)
            return true;

        return entityListOffset != Poe2Offsets.AreaInstance_EntityList &&
               FindPlayerComponentAtEntityListOffset(handle, areaInstance, Poe2Offsets.AreaInstance_EntityList) != nint.Zero;
    }

    private string? ReadZoneName(SafeProcessHandle handle, nint areaInstance)
    {
        var cachedOffset = Volatile.Read(ref _cachedWorldAreaRefOffset);
        var zoneName = TryReadZoneNameAtWorldAreaRefOffset(handle, areaInstance, cachedOffset, strict: false);
        if (zoneName is not null)
            return zoneName;

        if (cachedOffset != Poe2Offsets.AreaInstance_WorldAreaRef)
        {
            zoneName = TryReadZoneNameAtWorldAreaRefOffset(handle, areaInstance, Poe2Offsets.AreaInstance_WorldAreaRef, strict: false);
            if (zoneName is not null)
            {
                Interlocked.Exchange(ref _cachedWorldAreaRefOffset, Poe2Offsets.AreaInstance_WorldAreaRef);
                return zoneName;
            }
        }

        var discovered = DiscoverWorldAreaRefOffset(handle, areaInstance);
        if (discovered is null)
            return null;

        Interlocked.Exchange(ref _cachedWorldAreaRefOffset, discovered.Value.Offset);
        if (discovered.Value.Offset != Poe2Offsets.AreaInstance_WorldAreaRef)
        {
            _logger.LogInformation("Discovered zone name at AreaInstance+0x{Offset:X}",
                discovered.Value.Offset);
        }

        return discovered.Value.ZoneName;
    }

    private (int Offset, string ZoneName)? DiscoverWorldAreaRefOffset(SafeProcessHandle handle, nint areaInstance)
    {
        for (var offset = 0x00; offset <= 0x200; offset += nint.Size)
        {
            var zoneName = TryReadZoneNameAtWorldAreaRefOffset(handle, areaInstance, offset, strict: true);
            if (zoneName is not null)
                return (offset, zoneName);
        }

        return null;
    }

    private string? TryReadZoneNameAtWorldAreaRefOffset(
        SafeProcessHandle handle,
        nint areaInstance,
        int worldAreaRefOffset,
        bool strict)
    {
        var worldAreaRef = ReadPointer(handle, areaInstance + worldAreaRefOffset);
        if (!IsPlausiblePointer(worldAreaRef))
            return null;

        var nameStructPtr = ReadPointer(handle, worldAreaRef);
        if (!IsPlausiblePointer(nameStructPtr))
            return null;

        foreach (var strAddr in new[] { nameStructPtr, nameStructPtr + 0x06 })
        {
            var zoneName = ReadUnicodeString(handle, strAddr, 128);
            if (IsLikelyZoneName(zoneName, strict))
                return zoneName;
        }

        return null;
    }

    private static bool IsLikelyZoneName(string? zoneName, bool strict)
    {
        if (string.IsNullOrWhiteSpace(zoneName))
            return false;

        var trimmed = zoneName.Trim();
        if (trimmed.Length is < 2 or > 100)
            return false;

        foreach (var c in trimmed)
        {
            if (c is < ' ' or > '~')
                return false;
        }

        if (trimmed.Contains('/') || trimmed.Contains('\\') || trimmed.Contains('.'))
            return false;

        if (RejectedZoneStringHints.Contains(trimmed))
            return false;

        if (trimmed.Any(c => !char.IsLetterOrDigit(c) && c is not ' ' and not '\'' and not '-' and not '_'))
            return false;

        if (!strict)
            return true;

        if (!string.Equals(ZoneClassifier.ToDisplayName(trimmed), trimmed, StringComparison.OrdinalIgnoreCase))
            return true;

        if (trimmed.StartsWith("Map", StringComparison.Ordinal) ||
            trimmed.StartsWith("Hideout", StringComparison.Ordinal))
        {
            return true;
        }

        return trimmed.Length >= 4 && trimmed.Any(char.IsLetter);
    }

    private string? ReadLegacyZoneName(SafeProcessHandle handle, nint areaInstance)
    {
        // AreaInstance+0xA0 → ptr (WorldAreaRef) → ptr+0x00 → ptr (UTF-16 string)
        var worldAreaRef = ReadPointer(handle, areaInstance + Poe2Offsets.AreaInstance_WorldAreaRef);
        if (worldAreaRef == nint.Zero) return null;

        var nameStructPtr = ReadPointer(handle, worldAreaRef);
        if (nameStructPtr == nint.Zero) return null;

        // Read UTF-16 string directly at nameStructPtr (offset was +6 pre-patch, now +0)
        var strAddr = nameStructPtr;
        var buf = new byte[512];
        if (!ReadProcessMemory(handle, strAddr, buf, buf.Length, out _))
            return null;

        var str = Encoding.Unicode.GetString(buf);
        var nullIdx = str.IndexOf('\0');
        if (nullIdx <= 0) return null;

        var result = str[..nullIdx];
        // Validate it looks like a zone name (ASCII printable, reasonable length)
        if (result.Length < 2 || result.Length > 100) return null;
        foreach (var c in result)
        {
            if (c < 0x20 || c > 0x7E) return null;
        }

        return result;
    }

    // Known stat ID → human-readable name mapping (discovered empirically via tooltip comparison)
    private static readonly Dictionary<int, (string Name, string Group, ModXpRelevance Xp)> KnownMapStats = new()
    {
        // XP-direct mods: affect monster count, rarity, or XP multiplier
        [1028] = ("PackSize", "MapMod", ModXpRelevance.XpDirect),
        [1030] = ("RareMonsters", "MapMod", ModXpRelevance.XpDirect),
        [1029] = ("MagicMonsters", "MapMod", ModXpRelevance.XpDirect),
        [1359] = ("ExperienceGained", "MapMod", ModXpRelevance.XpDirect),
        [19750] = ("AdditionalMonsterPacks", "MapMod", ModXpRelevance.XpDirect),
        [19752] = ("FaridunMonsterPacks", "MapMod", ModXpRelevance.XpDirect),
        [19754] = ("BeastMonsterPacks", "MapMod", ModXpRelevance.XpDirect),
        [19757] = ("TranscendedMonsterPacks", "MapMod", ModXpRelevance.XpDirect),
        [21717] = ("CleansedMonsterPacks", "MapMod", ModXpRelevance.XpDirect),
        [24498] = ("AdditionalAbyssPit", "AtlasPassive", ModXpRelevance.XpDirect),
        [8697] = ("MonsterPacks", "AtlasPassive", ModXpRelevance.XpDirect),
        [8355] = ("DuplicateRareMonsters", "AtlasPassive", ModXpRelevance.XpDirect),
        [1932] = ("ContentCounter1932", "Internal", ModXpRelevance.Neutral),
        [24170] = ("ContentCounter24170", "Internal", ModXpRelevance.Neutral),
        [16586] = ("AbyssRareMonsters", "MapMod", ModXpRelevance.XpDirect),
        [2294] = ("AbyssRareMonsterSource", "MapMod", ModXpRelevance.Neutral),
        [2404] = ("AdditionalStrongbox", "ContentFlag", ModXpRelevance.XpDirect),
        [19661] = ("TabletContentFlag19661", "Internal", ModXpRelevance.Neutral),
        [2428] = ("BaselineStat2428", "Internal", ModXpRelevance.Neutral),
        [12797] = ("BaselineStat12797", "Internal", ModXpRelevance.Neutral),
        [12880] = ("DeliriumBossSplinterAmount", "AtlasPassive", ModXpRelevance.Neutral),
        [20265] = ("DeliriumMirrorDifficultyScalingDoubled", "AtlasPassive", ModXpRelevance.Danger),
        [20709] = ("SimulacrumSplinters", "AtlasPassive", ModXpRelevance.XpDirect),
        [20711] = ("DeliriumFracturingMirrors", "AtlasPassive", ModXpRelevance.XpDirect),
        [21703] = ("RogueExileChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21724] = ("StrongboxChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [12700] = ("StrongboxOpenableTwiceChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21725] = ("StrongboxMagicMonsterPacksChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21726] = ("StrongboxRareMonsterPacksChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [4905] = ("MagicPackSize", "AtlasPassive", ModXpRelevance.XpDirect),
        [21652] = ("ShrineChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21645] = ("ShrineMagicPacksChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21648] = ("EnlighteningShrineChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21649] = ("EnlighteningShrineEffect", "AtlasPassive", ModXpRelevance.XpDirect),
        [21683] = ("EssenceChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21685] = ("EssenceMinionMagicChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [5593] = ("TempleMonsterExperience", "MapMod", ModXpRelevance.XpDirect),

        // Neutral map mods: loot/drops, no XP impact
        [1043] = ("Quantity", "MapMod", ModXpRelevance.Neutral),
        [1239] = ("Rarity", "MapMod", ModXpRelevance.Neutral),
        [8222] = ("WaystonesFound", "MapMod", ModXpRelevance.Neutral),
        [16476] = ("WaystoneRarity", "MapMod", ModXpRelevance.Neutral),
        [22527] = ("GoldFound", "MapMod", ModXpRelevance.Neutral),
        [22477] = ("AdditionalRareChests", "MapMod", ModXpRelevance.Neutral),
        [12745] = ("MapBossItemRarity", "AtlasPassive", ModXpRelevance.Neutral),
        [4749] = ("MapBossItemQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [12830] = ("AbyssBossChance", "AtlasPassive", ModXpRelevance.Neutral),
        [15585] = ("CoalescedCorruptionSpawnChance", "MapMod", ModXpRelevance.Neutral),
        [12692] = ("CorruptionMergeRadius", "MapMod", ModXpRelevance.Neutral),
        [21737] = ("WaystonePrefixModifierEffect", "MapMod", ModXpRelevance.Neutral),
        [21738] = ("WaystoneSuffixModifierEffect", "MapMod", ModXpRelevance.Neutral),
        [19766] = ("MagicChestAmount", "AtlasPassive", ModXpRelevance.Neutral),
        [19767] = ("RareChestAmount", "AtlasPassive", ModXpRelevance.Neutral),
        [22321] = ("MonsterLevelOfArea", "MapMod", ModXpRelevance.XpDirect),
        [12796] = ("AbyssDepthsChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24448] = ("AbyssDesecratedCurrencyChance", "AtlasPassive", ModXpRelevance.Neutral),
        [13515] = ("ExpeditionExplosiveRadius", "AtlasPassive", ModXpRelevance.Neutral),
        [13632] = ("ExpeditionLogbookQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [13763] = ("ExpeditionRemnantAdditionalPrefix", "AtlasPassive", ModXpRelevance.Neutral),
        [13801] = ("ExpeditionChestMarkers", "AtlasPassive", ModXpRelevance.Neutral),
        [13764] = ("ExpeditionExplosivePlacementRange", "AtlasPassive", ModXpRelevance.Neutral),
        [13793] = ("ExpeditionRunicMonsterMarkers", "AtlasPassive", ModXpRelevance.XpDirect),
        [13797] = ("ExpeditionArtifactQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [13798] = ("ExpeditionExoticCoinageQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [24212] = ("SummoningCircleChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [24214] = ("AdditionalSummoningCircle", "ContentFlag", ModXpRelevance.XpDirect),
        [12755] = ("StrongboxRareChance", "AtlasPassive", ModXpRelevance.Neutral),
        [12995] = ("StrongboxUniqueChance", "AtlasPassive", ModXpRelevance.Neutral),
        [14630] = ("BreachSplinterQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [17277] = ("BreachClaspedHandsDoubleSplinterChance", "AtlasPassive", ModXpRelevance.Neutral),
        [14622] = ("ResearcherStrongboxChance", "AtlasPassive", ModXpRelevance.Neutral),
        [14623] = ("CartographerStrongboxChance", "AtlasPassive", ModXpRelevance.Neutral),
        [14624] = ("OrnateStrongboxChance", "AtlasPassive", ModXpRelevance.Neutral),
        [15172] = ("CorruptedInfusion", "AtlasPassive", ModXpRelevance.Neutral),
        [19984] = ("UnstableEnergiesModifierEffect", "AtlasPassive", ModXpRelevance.Neutral),
        [10125] = ("WaystoneModifierEffect", "AtlasPassive", ModXpRelevance.Neutral),
        [20220] = ("WaystoneModifierEffectPerTablet", "AtlasPassive", ModXpRelevance.Neutral),
        [15984] = ("ShrineBuffDuration", "AtlasPassive", ModXpRelevance.Neutral),
        [16002] = ("ShrineBuffEffect", "AtlasPassive", ModXpRelevance.Neutral),
        [21644] = ("ShrineAdditionalEffectChance", "AtlasPassive", ModXpRelevance.Neutral),
        [5469] = ("ShrineRandomAdditionalEffect", "MapMod", ModXpRelevance.Neutral),
        [21646] = ("SeekingShrineChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21647] = ("SeekingShrineEffect", "AtlasPassive", ModXpRelevance.Neutral),
        [21684] = ("PerfectEssenceChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21686] = ("EssenceDoubleCorruptChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21687] = ("EssenceModifierReplacementChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21710] = ("RogueExileCorruptedItemsChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21711] = ("RogueExileMaxSocketsChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21706] = ("RogueExileNoUniqueJewellery", "AtlasPassive", ModXpRelevance.Neutral),
        [21707] = ("RogueExileUniqueWeaponChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21745] = ("AzmeriSpiritChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21746] = ("AzmeriSpiritAreaOfEffect", "AtlasPassive", ModXpRelevance.Neutral),
        [21748] = ("PossessedMonsterItemRarity", "AtlasPassive", ModXpRelevance.Neutral),
        [21750] = ("PossessedMonsterSpiritReleaseChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21667] = ("DeliriumMirror", "ContentFlag", ModXpRelevance.XpDirect),
        [21754] = ("DeliriumMirror", "ContentFlag", ModXpRelevance.XpDirect),
        [21784] = ("PrimalSpiritChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21785] = ("WildSpiritChance", "AtlasPassive", ModXpRelevance.Neutral),
        [21814] = ("RandomExtraContentChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [21815] = ("EcologicalShiftMonsterPacks", "AtlasPassive", ModXpRelevance.XpDirect),
        [22049] = ("SacredSpiritAdditionalPossession", "AtlasPassive", ModXpRelevance.Neutral),
        [22061] = ("AzmeriSpiritEmpowerSpeed", "AtlasPassive", ModXpRelevance.Neutral),
        [24824] = ("RareCorruptedWaystoneChance", "AtlasPassive", ModXpRelevance.Neutral),
        [19768] = ("TempleInternal19768", "Internal", ModXpRelevance.Neutral),
        [24604] = ("TempleRareMonsterEffectiveness", "MapMod", ModXpRelevance.Neutral),
        [24605] = ("TempleHumanoidMonsterEffectiveness", "MapMod", ModXpRelevance.Neutral),
        [24607] = ("TempleUniqueMonsterEffectiveness", "MapMod", ModXpRelevance.Neutral),
        [24608] = ("TempleMonsterItemRarity", "MapMod", ModXpRelevance.Neutral),
        [24609] = ("TempleConstructMonsterEffectiveness", "MapMod", ModXpRelevance.Neutral),
        [24677] = ("TempleChestItemRarity", "MapMod", ModXpRelevance.Neutral),
        [24704] = ("TempleNormalMonsterEffectiveness", "MapMod", ModXpRelevance.Neutral),
        [24861] = ("TempleModifierEffectInternal24861", "Internal", ModXpRelevance.Neutral),
        [24862] = ("TempleModifierEffectInternal24862", "Internal", ModXpRelevance.Neutral),
        [24863] = ("TempleModifierEffectInternal24863", "Internal", ModXpRelevance.Neutral),
        [24874] = ("AdditionalUnchainedBeast", "ContentFlag", ModXpRelevance.XpDirect),

        // Danger mods: make map harder, can slow clear / cause deaths
        [1001] = ("MonsterAdditionalProjectiles", "MonsterMod", ModXpRelevance.Danger),
        [994] = ("MonsterLife", "MonsterMod", ModXpRelevance.Danger),
        [995] = ("MonsterDamage", "MonsterMod", ModXpRelevance.Danger),
        [5485] = ("BreachMonsterDamageTaken", "AtlasPassive", ModXpRelevance.Danger),
        [15155] = ("MonstersMoreLife", "MapMod", ModXpRelevance.Danger),
        [15156] = ("MonstersLessLife", "MapMod", ModXpRelevance.Neutral),
        [15157] = ("MonstersLessDamage", "MapMod", ModXpRelevance.Neutral),
        [15158] = ("MonstersMoreDamage", "MapMod", ModXpRelevance.Danger),
        [1014] = ("MaxPlayerResistances", "MonsterMod", ModXpRelevance.Danger),
        [5111] = ("MonsterElementalResistances", "MonsterMod", ModXpRelevance.Danger),
        [5436] = ("MonsterSpeed", "MonsterMod", ModXpRelevance.Danger),
        [19738] = ("ExtraFireDamage", "MonsterMod", ModXpRelevance.Danger),
        [19739] = ("ExtraColdDamage", "MonsterMod", ModXpRelevance.Danger),
        [19740] = ("ExtraLightningDamage", "MonsterMod", ModXpRelevance.Danger),
        [19741] = ("ExtraChaosDamage", "MonsterMod", ModXpRelevance.Danger),
        [19746] = ("MonsterPoisonOnHit", "MonsterMod", ModXpRelevance.Danger),
        [20105] = ("MonstersArmoured", "MonsterMod", ModXpRelevance.Danger),
        [20106] = ("MonstersEvasive", "MonsterMod", ModXpRelevance.Danger),
        [24480] = ("MonsterEffectiveness", "MapMod", ModXpRelevance.XpDirect),
        [14572] = ("CooldownRecoveryRate", "MonsterMod", ModXpRelevance.Danger),
        [4747] = ("ChargesStealing", "MonsterMod", ModXpRelevance.Danger),
        [5067] = ("FlaskCharges", "MonsterMod", ModXpRelevance.Danger),
        [5069] = ("MonsterCurseEffectReduction", "MonsterMod", ModXpRelevance.Danger),
        [14568] = ("MonsterExtraEnergyShield", "MonsterMod", ModXpRelevance.Danger),
        [3138] = ("MonsterCritChance", "MonsterMod", ModXpRelevance.Danger),
        [3139] = ("MonsterCritDamage", "MonsterMod", ModXpRelevance.Danger),
        [5080] = ("MonsterAccuracy", "MonsterMod", ModXpRelevance.Danger),
        [19742] = ("MonsterFreezeBuildup", "MonsterMod", ModXpRelevance.Danger),
        [19743] = ("MonsterFlammability", "MonsterMod", ModXpRelevance.Danger),
        [19744] = ("MonsterShockChance", "MonsterMod", ModXpRelevance.Danger),
        [19745] = ("MonsterStunBuildup", "MonsterMod", ModXpRelevance.Danger),
        [19747] = ("MonsterBleedingOnHit", "MonsterMod", ModXpRelevance.Danger),
        [3790] = ("MonsterReducedCritDamage", "MonsterMod", ModXpRelevance.Danger),
        [5088] = ("PlayerLessRecovery", "MonsterMod", ModXpRelevance.Danger),
        [7905] = ("MonsterElementalPenetration", "MonsterMod", ModXpRelevance.Danger),
        [20107] = ("MonsterBreakArmour", "MonsterMod", ModXpRelevance.Danger),
        [19748] = ("MonsterStunThreshold", "MonsterMod", ModXpRelevance.Danger),
        [19749] = ("MonsterAilmentThreshold", "MonsterMod", ModXpRelevance.Danger),

        // Content presence flags (boolean, value=1)
        [2405] = ("AdditionalRandomModifier", "ContentFlag", ModXpRelevance.Neutral),
        [4750] = ("AdditionalShrine", "ContentFlag", ModXpRelevance.Neutral),
        [7252] = ("ContentFlag3", "ContentFlag", ModXpRelevance.Neutral),
        [20665] = ("ContentFlag5", "ContentFlag", ModXpRelevance.Neutral),
        [1976] = ("ShockedGround", "ContentFlag", ModXpRelevance.Danger),
        [2704] = ("CurseEnfeeble", "ContentFlag", ModXpRelevance.Danger),
        [6260] = ("TabletSourceFlag6260", "Internal", ModXpRelevance.Neutral),
        [8227] = ("AbyssDifficultyRewardPerPit", "MapMod", ModXpRelevance.Neutral),
        [23638] = ("AbyssPitsAlwaysHaveRewards", "MapMod", ModXpRelevance.Neutral),
        [23034] = ("NaturalRareMonstersExtraAbyssalModifier", "MapMod", ModXpRelevance.Danger),
        [22615] = ("TabletSourceFlag22615", "Internal", ModXpRelevance.Neutral),
        [22616] = ("CurseTemporalChains", "ContentFlag", ModXpRelevance.Danger),
        [22617] = ("Irradiated", "ContentFlag", ModXpRelevance.XpDirect),
        [21755] = ("CorruptionAmalgamationsStrongVarieties", "MapMod", ModXpRelevance.Danger),
        [21775] = ("CorruptionAmalgamationsScaleWithCoalesces", "MapMod", ModXpRelevance.Danger),
        [21776] = ("CorruptionCoalescenceDifficultyPerMerge", "ContentFlag", ModXpRelevance.Neutral),
        [21777] = ("CorruptionCoalescenceRewardPerMerge", "ContentFlag", ModXpRelevance.Neutral),
        [21778] = ("CorruptionCoalescenceItemRarityPerMerge", "ContentFlag", ModXpRelevance.Neutral),
        [20197] = ("MountingGreed", "MapMod", ModXpRelevance.Neutral),
        [2469] = ("AreaCorrupted", "ContentFlag", ModXpRelevance.XpDirect),
        [4889] = ("StrongboxesCorruptedRare", "ContentFlag", ModXpRelevance.Neutral),
        [9838] = ("BaselineStat9838", "Internal", ModXpRelevance.Neutral),

        // Ground-effect companion stats. These describe how the ground effect is laid out;
        // the actual danger flag is the effect stat itself, e.g. ShockedGround.
        [1044] = ("GroundEffectPatches", "GroundEffect", ModXpRelevance.Neutral),
        [1046] = ("GroundEffectRadius", "GroundEffect", ModXpRelevance.Neutral),
        [5851] = ("ChilledGround", "GroundEffect", ModXpRelevance.Danger),
        [9579] = ("GroundLightningArtVariation", "GroundEffect", ModXpRelevance.Neutral),

        // Breach mods (identified from Razed Fields tooltip cross-reference 2026-03-09)
        [5258] = ("BreachMonsterDensity", "AtlasPassive", ModXpRelevance.XpDirect),
        [12480] = ("BreachClaspedHands", "AtlasPassive", ModXpRelevance.XpDirect),
        [12861] = ("BreachAdditionalRareMonsters", "AtlasPassive", ModXpRelevance.XpDirect),
        [12862] = ("BreachMagicMonsters", "AtlasPassive", ModXpRelevance.XpDirect),
        [24169] = ("BreachPresence", "ContentFlag", ModXpRelevance.XpDirect),

        // Ritual mods (identified from Razed Fields tooltip cross-reference 2026-03-09)
        [15174] = ("RitualAltars", "ContentFlag", ModXpRelevance.XpDirect),
        [16680] = ("RitualMonsterSpawningSpeed", "AtlasPassive", ModXpRelevance.Neutral),
        [16682] = ("RitualSplinterStackSize", "AtlasPassive", ModXpRelevance.Neutral),
        [16684] = ("RitualDeferredRewardsReappearSooner", "AtlasPassive", ModXpRelevance.Neutral),
        [16688] = ("ExpeditionDetonationChainTravelSpeed", "AtlasPassive", ModXpRelevance.Neutral),
        [20666] = ("ExpeditionLogbookImplicitModifiers", "AtlasPassive", ModXpRelevance.Neutral),
        [20655] = ("RitualMonstersMagicChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [20656] = ("RitualMonstersRareChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [13207] = ("RitualRareMonsterModifier", "AtlasPassive", ModXpRelevance.Neutral),
        [13209] = ("RitualIncreasedTribute", "AtlasPassive", ModXpRelevance.Neutral),
        [13210] = ("RitualAdditionalRerolls", "AtlasPassive", ModXpRelevance.Neutral),
        [13270] = ("RitualAltarsAlwaysFour", "AtlasPassive", ModXpRelevance.Neutral),
        [12932] = ("AfflictionWaveAcceleration", "AtlasPassive", ModXpRelevance.Neutral),
        [13269] = ("RitualReducedRerollCost", "AtlasPassive", ModXpRelevance.Neutral),
        [12883] = ("BreachOpenCloseSpeed", "AtlasPassive", ModXpRelevance.Neutral),
        [14629] = ("BreachChestSplinterQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [16685] = ("RitualReducedDeferCost", "AtlasPassive", ModXpRelevance.Neutral),
        [20266] = ("PowerfulBossAdditionalStrongbox", "AtlasPassive", ModXpRelevance.Neutral),
        [20260] = ("RitualWildwoodPacks", "AtlasPassive", ModXpRelevance.XpDirect),
        [20261] = ("RitualContainsWildwoodWisp", "AtlasPassive", ModXpRelevance.Neutral),
        [20262] = ("RitualRevivedMonsterToughness", "AtlasPassive", ModXpRelevance.Neutral),
        [20270] = ("MapBossExperience", "AtlasPassive", ModXpRelevance.XpDirect),
        [20452] = ("ExpeditionChestDespawnSeconds", "AtlasPassive", ModXpRelevance.Neutral),
        [20453] = ("ExpeditionRareMonsters", "AtlasPassive", ModXpRelevance.XpDirect),
        [20454] = ("ExpeditionRemnantEffect", "AtlasPassive", ModXpRelevance.Neutral),
        [20457] = ("PowerfulBossCorruptionChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20267] = ("PowerfulBossAdditionalShrine", "AtlasPassive", ModXpRelevance.Neutral),
        [20268] = ("PowerfulBossAdditionalEssence", "AtlasPassive", ModXpRelevance.Neutral),
        [20269] = ("PowerfulBossAreaIrradiated", "AtlasPassive", ModXpRelevance.Neutral),
        [20653] = ("RitualAdditionalDaemon", "AtlasPassive", ModXpRelevance.Neutral),
        [20657] = ("RitualOmenChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20658] = ("RitualNoReviveTributePenalty", "AtlasPassive", ModXpRelevance.Neutral),
        [20659] = ("RitualDaemonDamage", "AtlasPassive", ModXpRelevance.Neutral),
        [20686] = ("RitualRevivedMonsterDamage", "AtlasPassive", ModXpRelevance.Neutral),
        [22095] = ("PowerfulBossAdditionalAzmeriSpirit", "AtlasPassive", ModXpRelevance.Neutral),
        [23065] = ("PowerfulBossSourceFlag", "AtlasPassive", ModXpRelevance.Neutral),

        // Abyss atlas passive/source stats. These are not map tooltip rolls, but they
        // appear in the same area stat vector when the Abyss atlas tree is allocated.
        [24441] = ("AbyssEssenceInfluenceChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24442] = ("AbyssRogueExileInfluenceChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24443] = ("AbyssalModifierChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24444] = ("AbyssLichbornModifierChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24445] = ("AbyssAmanamuMonsterChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24446] = ("AbyssUlamanMonsterChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24447] = ("AbyssKurgalMonsterChance", "AtlasPassive", ModXpRelevance.Neutral),
        [16727] = ("AbyssPitMagicMonsterChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [16729] = ("AbyssCrackMagicMonsterChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [24481] = ("BaselineStat24481", "Internal", ModXpRelevance.Neutral),
        [24483] = ("AbyssMonsterEffectiveness", "AtlasPassive", ModXpRelevance.Neutral),
        [24484] = ("AbyssOverrunNearbyMapChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24489] = ("AbyssPitsSpreadApart", "AtlasPassive", ModXpRelevance.Neutral),
        [12911] = ("AbyssMonsterSpawnAmount", "AtlasPassive", ModXpRelevance.XpDirect),

        // Generic atlas passive/source stats.
        [20217] = ("MapModEffectPerMod", "AtlasPassive", ModXpRelevance.Neutral),
        [20222] = ("TabletEffect", "AtlasPassive", ModXpRelevance.Neutral),
        [20223] = ("DoubleTabletEffectChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20224] = ("LocalKnowledgeDesertBaryaUltimatumChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20225] = ("LocalKnowledgeMountainGoldChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20226] = ("LocalKnowledgeGrassSocketCurrencyChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20227] = ("LocalKnowledgeForestJewelChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20228] = ("LocalKnowledgeSwampWaterBasicCurrencyChance", "AtlasPassive", ModXpRelevance.Neutral),
        [20236] = ("BaselineStat20236", "Internal", ModXpRelevance.Neutral),
        [20255] = ("BreachClaspedHands", "AtlasPassive", ModXpRelevance.Neutral),
        [20256] = ("BreachClaspedHandsGuardedMagicPackChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [20257] = ("ExpeditionRemnantAdditionalSuffix", "AtlasPassive", ModXpRelevance.Neutral),
        [20258] = ("ExtremeArchaeology", "AtlasPassive", ModXpRelevance.Neutral),
        [20259] = ("BreachHandsInflictWakingNightmare", "AtlasPassive", ModXpRelevance.Danger),
        [20254] = ("MapBossDifficulty", "AtlasPassive", ModXpRelevance.Neutral),
        [20292] = ("PrecursorTabletQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [21736] = ("MapBossAdditionalModifier", "AtlasPassive", ModXpRelevance.Danger),
        [22315] = ("MapBossWaystoneQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [22930] = ("ExpeditionLogbookLevel", "AtlasPassive", ModXpRelevance.Neutral),
        [20732] = ("DeliriumBossLife", "AtlasPassive", ModXpRelevance.Danger),

        // Baseline/internal area stats seen in a clean level 1 map with no atlas
        // passives, no waystone mods, and no tablets. Keep hidden from map chips;
        // capture diffs can still use them if a later allocation changes a value.
        [2474] = ("BaselineStat2474", "Internal", ModXpRelevance.Neutral),
        [9397] = ("BaselineStat9397", "Internal", ModXpRelevance.Neutral),
        [15182] = ("BaselineStat15182", "Internal", ModXpRelevance.Neutral),
        [17701] = ("BaselineStat17701", "Internal", ModXpRelevance.Neutral),
        [19473] = ("BaselineStat19473", "Internal", ModXpRelevance.Neutral),
        [19474] = ("BaselineStat19474", "Internal", ModXpRelevance.Neutral),
        [20190] = ("TabletInternal20190", "Internal", ModXpRelevance.Neutral),
        [20189] = ("CleansedInternal20189", "Internal", ModXpRelevance.Neutral),
        [20191] = ("CleansedInternal20191", "Internal", ModXpRelevance.Neutral),
        [20192] = ("CleansedInternal20192", "Internal", ModXpRelevance.Neutral),
        [20013] = ("TabletInternal20013", "Internal", ModXpRelevance.Neutral),
        [20232] = ("TabletContentFlag20232", "Internal", ModXpRelevance.Neutral),
        [20775] = ("BaselineStat20775", "Internal", ModXpRelevance.Neutral),
        [20193] = ("TabletInternal20193", "Internal", ModXpRelevance.Neutral),
        [21064] = ("TabletInternal21064", "Internal", ModXpRelevance.Neutral),
        [22937] = ("TabletSourceFlag22937", "Internal", ModXpRelevance.Neutral),
        [23551] = ("TabletInternal23551", "Internal", ModXpRelevance.Neutral),
        [23552] = ("TabletSourceFlag23552", "Internal", ModXpRelevance.Neutral),
        [23553] = ("TabletSourceFlag23553", "Internal", ModXpRelevance.Neutral),
        [24561] = ("PowerfulMapBoss", "ContentFlag", ModXpRelevance.XpDirect),
        [24615] = ("AbyssBossChanceKeystone", "Internal", ModXpRelevance.Neutral),
        [24673] = ("WaystoneModsApplyToAbyssDepths", "AtlasPassive", ModXpRelevance.Neutral),
        [12868] = ("DeliriumUniqueBossChance", "AtlasPassive", ModXpRelevance.XpDirect),
        [12805] = ("DeliriumSplinterStackSize", "AtlasPassive", ModXpRelevance.Neutral),
        [11675] = ("DeliriumFogNeverDissipates", "ContentFlag", ModXpRelevance.XpDirect),
        [12925] = ("DeliriumDifficulty", "MapMod", ModXpRelevance.XpDirect),
        [20710] = ("DeliriumMirrorTimerPauseSeconds", "AtlasPassive", ModXpRelevance.XpDirect),
        [24714] = ("DeliriumMagicMonsterAdditionalModifierChance", "AtlasPassive", ModXpRelevance.Danger),
        [24715] = ("DeliriumMagicMonsterRarity", "AtlasPassive", ModXpRelevance.Neutral),
        [24716] = ("DeliriumCurrencyStolenByBoss", "AtlasPassive", ModXpRelevance.Neutral),
        [24717] = ("DeliriumStolenCurrencyDuplicateChance", "AtlasPassive", ModXpRelevance.Neutral),
        [24718] = ("DeliriumRareMonsterDemons", "AtlasPassive", ModXpRelevance.Neutral),
        [24719] = ("DeliriumDemonRareMonsterQuantity", "AtlasPassive", ModXpRelevance.Neutral),
        [24720] = ("DeliriumDemonRareMonsterExperience", "AtlasPassive", ModXpRelevance.XpDirect),

        // Internal/scaled companion stats. These do not correspond to separate
        // visible tooltip lines; 10122 mirrors the visible rarity value * 100.
        [3456] = ("InternalStat3456", "Internal", ModXpRelevance.Neutral),
        [10122] = ("ScaledRarityInternal", "Internal", ModXpRelevance.Neutral),

        // Seen in-game but not yet positively identified
        [19756] = ("Stat_19756", "Unknown", ModXpRelevance.Neutral),
    };

    public IReadOnlyList<GameMapMod>? ReadMapMods()
    {
        var resolved = _resolved;
        if (resolved is null)
            return null;

        if (resolved.Handle.IsInvalid || resolved.Handle.IsClosed)
        {
            MarkStale();
            return null;
        }

        var gameStateObj = ReadPointer(resolved.Handle, resolved.GameStatePtr);
        if (gameStateObj == nint.Zero) return null;

        var inGameState = ReadInGameState(resolved.Handle, gameStateObj);
        if (inGameState == nint.Zero) return null;

        var areaInstance = ResolveAreaInstance(resolved.Handle, inGameState);
        if (areaInstance == nint.Zero) return null;

        // Read map mod stats vector. The AreaInstance offset can move between PoE2 patches,
        // so fall back to scanning for a vector of {int32 StatId, int32 Value} pairs.
        var statsAddr = areaInstance + Volatile.Read(ref _cachedMapModStatsOffset);
        var begin = ReadPointer(resolved.Handle, statsAddr + Poe2Offsets.StdVector_Begin);
        var end = ReadPointer(resolved.Handle, statsAddr + Poe2Offsets.StdVector_End);

        if (begin == nint.Zero || end == nint.Zero)
            return DiscoverMapModStatsVector(resolved.Handle, areaInstance)?.Mods;

        var totalBytes = (long)end - (long)begin;
        if (totalBytes <= 0 || totalBytes > 200 * Poe2Offsets.MapModStatEntry_Size)
            return DiscoverMapModStatsVector(resolved.Handle, areaInstance)?.Mods;
        if (totalBytes % Poe2Offsets.MapModStatEntry_Size != 0)
            return DiscoverMapModStatsVector(resolved.Handle, areaInstance)?.Mods;

        var entryCount = (int)(totalBytes / Poe2Offsets.MapModStatEntry_Size);
        if (entryCount == 0) return DiscoverMapModStatsVector(resolved.Handle, areaInstance)?.Mods;

        var data = new byte[totalBytes];
        if (!ReadProcessMemory(resolved.Handle, begin, data, (int)totalBytes, out _))
            return DiscoverMapModStatsVector(resolved.Handle, areaInstance)?.Mods;

        var result = new List<GameMapMod>();
        var knownStatHits = 0;

        for (var i = 0; i < entryCount; i++)
        {
            var offset = i * Poe2Offsets.MapModStatEntry_Size;
            var statId = BitConverter.ToInt32(data, offset);
            var value = BitConverter.ToInt32(data, offset + 4);

            if (statId <= 0) continue;

            string modName, modGroup;
            var xpRelevance = ModXpRelevance.Neutral;
            if (KnownMapStats.TryGetValue(statId, out var known))
            {
                modName = known.Name;
                modGroup = known.Group;
                xpRelevance = known.Xp;
                knownStatHits++;
            }
            else
            {
                modName = $"Stat_{statId}";
                modGroup = "Unknown";
            }

            result.Add(new GameMapMod(modName, modGroup, statId, value, xpRelevance));
        }

        if (result.Count > 0 && knownStatHits >= 2)
            return MapStatCatalog.NormalizeAll(result).ToList();

        return DiscoverMapModStatsVector(resolved.Handle, areaInstance)?.Mods;
    }

    public IReadOnlyList<GameInventoryItem>? ReadInventoryItems()
    {
        var resolved = _resolved;
        if (resolved is null)
            return null;

        if (resolved.Handle.IsInvalid || resolved.Handle.IsClosed)
        {
            MarkStale();
            return null;
        }

        var inventory = Volatile.Read(ref _cachedPlayerInventory);
        if (inventory != nint.Zero)
        {
            var cachedItems = ReadCachedInventoryItems(resolved.Handle, inventory);
            if (cachedItems is not null)
                return cachedItems;
        }

        if (!PrepareInventoryDiscoveryAttempt())
            return null;

        if (Interlocked.Exchange(ref _inventoryDiscoveryActive, 1) == 1)
            return null;

        try
        {
            inventory = DiscoverPlayerInventory(resolved.Handle);
            if (inventory == nint.Zero)
                return null;

            Interlocked.Exchange(ref _lastInventoryDiscoveryFailureTicks, 0);
            ResetInventoryDiscoveryState();
        }
        finally
        {
            Interlocked.Exchange(ref _inventoryDiscoveryActive, 0);
        }

        Interlocked.Exchange(ref _cachedPlayerInventory, inventory);
        return TryReadInventoryItems(resolved.Handle, inventory);
    }

    public IReadOnlyList<GameInventoryItem>? ReadCachedInventoryItems()
    {
        var resolved = _resolved;
        if (resolved is null)
            return null;

        if (resolved.Handle.IsInvalid || resolved.Handle.IsClosed)
        {
            MarkStale();
            return null;
        }

        var inventory = Volatile.Read(ref _cachedPlayerInventory);
        return inventory == nint.Zero ? null : ReadCachedInventoryItems(resolved.Handle, inventory);
    }

    private IReadOnlyList<GameInventoryItem>? ReadCachedInventoryItems(SafeProcessHandle handle, nint inventory)
    {
        var items = TryReadInventoryItems(handle, inventory);
        if (items is not null)
            return items;

        Interlocked.Exchange(ref _cachedPlayerInventory, nint.Zero);
        Interlocked.Exchange(ref _lastInventoryDiscoveryFailureTicks, 0);
        ResetInventoryDiscoveryState();
        return null;
    }

    private bool IsInventoryDiscoveryCoolingDown()
    {
        var failureTicks = Volatile.Read(ref _lastInventoryDiscoveryFailureTicks);
        return failureTicks != 0 && DateTime.UtcNow.Ticks - failureTicks < InventoryDiscoveryFailureCooldown.Ticks;
    }

    private bool PrepareInventoryDiscoveryAttempt()
    {
        if (!_inventoryDiscoveryExhausted)
            return true;

        if (IsInventoryDiscoveryCoolingDown())
            return false;

        ResetInventoryDiscoveryState();
        return true;
    }

    private void ResetInventoryDiscoveryState()
    {
        _inventoryDiscoveryRegions = null;
        _inventoryDiscoveryRegionIndex = 0;
        _inventoryDiscoveryRegionPosition = 0;
        _inventoryDiscoveryExhausted = false;
        _inventoryDiscoveryProcessId = 0;
    }

    private sealed record MapModVectorRead(int Offset, List<GameMapMod> Mods, int KnownStatHits);

    private MapModVectorRead? DiscoverMapModStatsVector(SafeProcessHandle handle, nint areaInstance)
    {
        MapModVectorRead? best = null;

        for (var offset = 0x100; offset < 0xD00; offset += 8)
        {
            var read = TryReadMapModStatsVector(handle, areaInstance, offset);
            if (read is null || read.KnownStatHits < 3)
                continue;

            if (best is null ||
                read.KnownStatHits > best.KnownStatHits ||
                (read.KnownStatHits == best.KnownStatHits && read.Mods.Count > best.Mods.Count))
            {
                best = read;
            }
        }

        if (best is not null)
        {
            Interlocked.Exchange(ref _cachedMapModStatsOffset, best.Offset);
            if (best.Offset != Poe2Offsets.AreaInstance_MapModStats)
            {
                _logger.LogInformation("Discovered map mod stats vector at AreaInstance+0x{Offset:X} ({Count} mods, {Known} known stats)",
                    best.Offset, best.Mods.Count, best.KnownStatHits);
            }
        }

        return best;
    }

    private MapModVectorRead? TryReadMapModStatsVector(SafeProcessHandle handle, nint areaInstance, int areaInstanceOffset)
    {
        var statsAddr = areaInstance + areaInstanceOffset;
        var begin = ReadPointer(handle, statsAddr + Poe2Offsets.StdVector_Begin);
        var end = ReadPointer(handle, statsAddr + Poe2Offsets.StdVector_End);

        if (begin == nint.Zero || end == nint.Zero)
            return null;

        var totalBytes = (long)end - (long)begin;
        if (totalBytes <= 0 || totalBytes > 200 * Poe2Offsets.MapModStatEntry_Size)
            return null;
        if (totalBytes % Poe2Offsets.MapModStatEntry_Size != 0)
            return null;

        var entryCount = (int)(totalBytes / Poe2Offsets.MapModStatEntry_Size);
        if (entryCount == 0) return null;

        var data = new byte[totalBytes];
        if (!ReadProcessMemory(handle, begin, data, (int)totalBytes, out _))
            return null;

        var result = new List<GameMapMod>();
        var knownStatHits = 0;

        for (var i = 0; i < entryCount; i++)
        {
            var offset = i * Poe2Offsets.MapModStatEntry_Size;
            var statId = BitConverter.ToInt32(data, offset);
            var value = BitConverter.ToInt32(data, offset + 4);

            if (statId <= 0 || statId > 100_000) continue;
            if (value < -10_000 || value > 1_000_000) continue;

            string modName, modGroup;
            var xpRelevance = ModXpRelevance.Neutral;
            if (KnownMapStats.TryGetValue(statId, out var known))
            {
                modName = known.Name;
                modGroup = known.Group;
                xpRelevance = known.Xp;
                knownStatHits++;
            }
            else
            {
                modName = $"Stat_{statId}";
                modGroup = "Unknown";
            }

            result.Add(new GameMapMod(modName, modGroup, statId, value, xpRelevance));
        }

        return result.Count > 0 ? new MapModVectorRead(areaInstanceOffset, MapStatCatalog.NormalizeAll(result).ToList(), knownStatHits) : null;
    }

    private IReadOnlyList<GameInventoryItem>? TryReadInventoryItems(SafeProcessHandle handle, nint inventory)
    {
        var columns = ReadInt32(handle, inventory + 0x0C);
        var rows = ReadInt32(handle, inventory + 0x10);
        var itemCount = ReadInt32(handle, inventory + 0x50);
        if (columns != 12 || rows != 5 || itemCount < 0 || itemCount > 120)
            return null;

        var hashPtr = ReadPointer(handle, inventory + 0x48);
        var cellArrayPtr = ReadPointer(handle, inventory + 0x30);
        var cellArrayEnd = ReadPointer(handle, inventory + 0x38);
        var cellArrayCapacity = ReadPointer(handle, inventory + 0x40);
        var hasCellArray = IsLikelyInventoryCellArrayVector(cellArrayPtr, cellArrayEnd, cellArrayCapacity, columns, rows);
        var hasHashMap = IsLikelyHeapPointer(hashPtr);
        if (!hasCellArray && !hasHashMap)
            return null;

        var hashNodes = hasHashMap ? ReadInventoryHashMap(handle, hashPtr, columns, rows) : [];
        var arrayNodes = hasCellArray ? ReadInventoryCellArray(handle, cellArrayPtr, columns, rows) : [];
        var nodes = MergeInventoryNodes(arrayNodes, hashNodes);
        if (nodes.Count > itemCount + 10)
            return null;
        if (itemCount > 0 && nodes.Count == 0)
            return null;
        if (itemCount == 0)
            return nodes.Count == 0 ? [] : null;

        var items = new List<GameInventoryItem>();
        foreach (var node in nodes)
        {
            var stackSize = ReadStackSize(handle, node.Entity);
            if (stackSize is null)
                continue;

            var itemId = ReadPrimaryBaseId(handle, node.Entity);
            if (itemId is null || !CurrencyItemCatalog.IsCandidateInventoryItemId(itemId))
                continue;

            items.Add(new GameInventoryItem(
                itemId,
                CurrencyItemCatalog.ResolveName(itemId),
                stackSize.Value,
                CurrencyItemCatalog.IsMappedInventoryItemId(itemId)));
        }

        return items;
    }

    private static List<InventoryNode> MergeInventoryNodes(
        IReadOnlyList<InventoryNode> arrayNodes,
        IReadOnlyList<InventoryNode> hashNodes)
    {
        var nodes = new Dictionary<nint, InventoryNode>();
        foreach (var node in arrayNodes)
            nodes.TryAdd(node.Entity, node);
        foreach (var node in hashNodes)
            nodes.TryAdd(node.Entity, node);
        return nodes.Values.ToList();
    }

    private nint DiscoverPlayerInventory(SafeProcessHandle handle)
    {
        var rawCandidates = new List<RawInventoryCandidate>();
        var scanTimer = Stopwatch.StartNew();
        const int chunkSize = 4 * 1024 * 1024;
        const int maxScanMilliseconds = InventoryDiscoveryMaxScanMilliseconds;

        var processId = _resolved?.ProcessId ?? 0;
        if (_inventoryDiscoveryRegions is null || _inventoryDiscoveryProcessId != processId)
        {
            _inventoryDiscoveryRegions = EnumerateLikelyHeapRegions(handle);
            _inventoryDiscoveryRegionIndex = 0;
            _inventoryDiscoveryRegionPosition = 0;
            _inventoryDiscoveryExhausted = false;
            _inventoryDiscoveryProcessId = processId;
        }

        var regions = _inventoryDiscoveryRegions;
        while (rawCandidates.Count < 20_000 && scanTimer.ElapsedMilliseconds < maxScanMilliseconds)
        {
            if (_inventoryDiscoveryRegionIndex >= regions.Count)
            {
                _inventoryDiscoveryExhausted = true;
                Interlocked.Exchange(ref _lastInventoryDiscoveryFailureTicks, DateTime.UtcNow.Ticks);
                _logger.LogDebug(
                    "Player inventory discovery exhausted all regions after {Elapsed}ms ({CandidateCount} raw candidates)",
                    scanTimer.ElapsedMilliseconds,
                    rawCandidates.Count);
                return nint.Zero;
            }

            var mbi = regions[_inventoryDiscoveryRegionIndex];
            var regionStart = Math.Max(_inventoryDiscoveryRegionPosition, mbi.BaseAddress);
            var regionEnd = mbi.BaseAddress + mbi.RegionSize;
            var scanEnd = regionEnd;

            if (regionStart >= scanEnd)
            {
                _inventoryDiscoveryRegionIndex++;
                _inventoryDiscoveryRegionPosition = 0;
                continue;
            }

            var discovered = ScanInventoryAddressRangeForRawCandidates(
                handle,
                regionStart,
                scanEnd,
                chunkSize,
                rawCandidates,
                scanTimer,
                maxScanMilliseconds,
                out var nextPosition);
            if (discovered != nint.Zero)
                return discovered;

            if (nextPosition >= scanEnd)
            {
                _inventoryDiscoveryRegionIndex++;
                _inventoryDiscoveryRegionPosition = 0;
            }
            else
            {
                _inventoryDiscoveryRegionPosition = nextPosition;
                break;
            }
        }

        InventoryCandidate? bestStructuralCandidate = null;
        foreach (var raw in rawCandidates.Take(2_000))
        {
            var hashNodeCount = IsLikelyHeapPointer(raw.HashPtr)
                ? ReadInventoryHashMap(handle, raw.HashPtr, raw.Columns, raw.Rows).Count
                : 0;
            var arrayNodeCount = IsLikelyHeapPointer(raw.CellArrayPtr)
                ? ReadInventoryCellArray(handle, raw.CellArrayPtr, raw.Columns, raw.Rows).Count
                : 0;
            var nodeCount = Math.Max(hashNodeCount, arrayNodeCount);
            if (nodeCount > raw.ItemCount + 10 || (raw.ItemCount > 0 && nodeCount == 0))
                continue;

            var structuralCandidate = new InventoryCandidate(raw.Address, raw.ItemCount, nodeCount);
            if (bestStructuralCandidate is null
                || Math.Abs(structuralCandidate.ItemCount - structuralCandidate.NodeCount) < Math.Abs(bestStructuralCandidate.ItemCount - bestStructuralCandidate.NodeCount)
                || (Math.Abs(structuralCandidate.ItemCount - structuralCandidate.NodeCount) == Math.Abs(bestStructuralCandidate.ItemCount - bestStructuralCandidate.NodeCount)
                    && structuralCandidate.NodeCount > bestStructuralCandidate.NodeCount))
            {
                bestStructuralCandidate = structuralCandidate;
            }

            var discovered = TryValidateRawInventoryCandidate(handle, raw);
            if (discovered != nint.Zero)
                return discovered;
        }

        if (bestStructuralCandidate is not null)
            _logger.LogDebug(
                "Inventory structural candidates found, but none contained currency; best=0x{Address:X} nodes={NodeCount}",
                (long)bestStructuralCandidate.Address,
                bestStructuralCandidate.NodeCount);

        _logger.LogDebug(
            "Player inventory discovery budget expired after {Elapsed}ms ({CandidateCount} raw candidates, region={Region}/{RegionCount})",
            scanTimer.ElapsedMilliseconds,
            rawCandidates.Count,
            _inventoryDiscoveryRegionIndex,
            regions.Count);

        return nint.Zero;
    }

    private static List<MemoryBasicInformation64> EnumerateLikelyHeapRegions(SafeProcessHandle handle)
    {
        var preferredRegions = new List<MemoryBasicInformation64>();
        var fallbackRegions = new List<MemoryBasicInformation64>();

        for (long address = 0x10000; address < 0x00007FFFFFFF0000;)
        {
            if (VirtualQueryEx(handle, (nint)address, out var mbi, (uint)Marshal.SizeOf<MemoryBasicInformation64>()) == 0)
                break;

            var next = checked((long)mbi.BaseAddress + (long)Math.Max(0x1000UL, mbi.RegionSize));
            if (IsReadable(mbi) && IsPlausibleInventoryRegion(mbi))
            {
                if (IsWritable(mbi))
                    fallbackRegions.Add(mbi);

                if (IsLikelyHeapRegion(mbi))
                    preferredRegions.Add(mbi);
            }

            if (next <= address)
                break;

            address = next;
        }

        var regions = preferredRegions.Count > 0 ? preferredRegions : fallbackRegions;

        return regions
            .OrderByDescending(r => IsWritable(r))
            .ThenByDescending(r => IsLikelyInventoryRegion(r))
            .ThenByDescending(r => r.BaseAddress)
            .ThenBy(r => r.RegionSize)
            .ToList();
    }

    private static bool IsLikelyInventoryRegion(MemoryBasicInformation64 mbi) =>
        mbi.RegionSize is >= 0x20000 and <= 0x20000000;

    private nint ScanInventoryAddressRangeForRawCandidates(
        SafeProcessHandle handle,
        ulong rangeStart,
        ulong rangeEnd,
        int chunkSize,
        List<RawInventoryCandidate> candidates,
        Stopwatch scanTimer,
        int maxScanMilliseconds,
        out ulong nextPosition)
    {
        var position = rangeStart;
        nextPosition = position;

        while (position < rangeEnd && candidates.Count < 20_000 && scanTimer.ElapsedMilliseconds < maxScanMilliseconds)
        {
            var toRead = (int)Math.Min((ulong)chunkSize, rangeEnd - position);
            var buffer = new byte[toRead];

            if (ReadProcessMemory(handle, (nint)position, buffer, buffer.Length, out var bytesReadPtr))
            {
                var bytesRead = (int)bytesReadPtr.ToInt64();
                if (bytesRead > 0)
                {
                    if (bytesRead != buffer.Length)
                        Array.Resize(ref buffer, bytesRead);

                    for (var i = 0; i + 0xB0 < buffer.Length; i += 8)
                    {
                        var inventType = buffer[i];
                        var inventSlot = buffer[i + 1];
                        var isRequested = buffer[i + 4];
                        if (inventType != 0 || inventSlot != 0 || isRequested > 1)
                            continue;

                        var columns = BitConverter.ToInt32(buffer, i + 0x0C);
                        var rows = BitConverter.ToInt32(buffer, i + 0x10);
                        if (columns != 12 || rows != 5)
                            continue;

                        var itemCount = BitConverter.ToInt32(buffer, i + 0x50);
                        if (itemCount is < 0 or > 120)
                            continue;

                        var cellArrayPtr = (nint)BitConverter.ToInt64(buffer, i + 0x30);
                        var cellArrayEnd = (nint)BitConverter.ToInt64(buffer, i + 0x38);
                        var cellArrayCapacity = (nint)BitConverter.ToInt64(buffer, i + 0x40);
                        var hashPtr = (nint)BitConverter.ToInt64(buffer, i + 0x48);
                        var hasCellArray = IsLikelyInventoryCellArrayVector(cellArrayPtr, cellArrayEnd, cellArrayCapacity, columns, rows);
                        var hasHashMap = IsLikelyHeapPointer(hashPtr);
                        if (!hasCellArray && !hasHashMap)
                            continue;

                        var raw = new RawInventoryCandidate(
                            (nint)((long)position + i),
                            columns,
                            rows,
                            itemCount,
                            hashPtr,
                            cellArrayPtr);
                        candidates.Add(raw);

                        if (raw.ItemCount > 0)
                        {
                            var discovered = TryValidateRawInventoryCandidate(handle, raw);
                            if (discovered != nint.Zero)
                                return discovered;
                        }
                    }
                }
            }

            position += (ulong)toRead;
            nextPosition = position;
        }

        nextPosition = position;
        return nint.Zero;
    }

    private nint TryValidateRawInventoryCandidate(SafeProcessHandle handle, RawInventoryCandidate raw)
    {
        if (raw.ItemCount <= 0)
            return nint.Zero;

        var hashNodeCount = IsLikelyHeapPointer(raw.HashPtr)
            ? ReadInventoryHashMap(handle, raw.HashPtr, raw.Columns, raw.Rows).Count
            : 0;
        var arrayNodeCount = IsLikelyHeapPointer(raw.CellArrayPtr)
            ? ReadInventoryCellArray(handle, raw.CellArrayPtr, raw.Columns, raw.Rows).Count
            : 0;
        var nodeCount = Math.Max(hashNodeCount, arrayNodeCount);
        if (nodeCount > raw.ItemCount + 10 || (raw.ItemCount > 0 && nodeCount == 0))
            return nint.Zero;

        var items = TryReadInventoryItems(handle, raw.Address);
        if (items is null)
            return nint.Zero;

        _logger.LogInformation(
            "Discovered player inventory at 0x{Address:X} ({NodeCount} nodes, {CurrencyCount} currency stacks)",
            (long)raw.Address,
            nodeCount,
            items.Count);
        return raw.Address;
    }

    private List<InventoryNode> ReadInventoryHashMap(SafeProcessHandle handle, nint hashPtr, int columns, int rows)
    {
        var nodes = new List<InventoryNode>();
        var root = ReadPointer(handle, hashPtr + 0x08);
        if (!IsPlausiblePointer(root))
            return nodes;

        var stack = new Stack<nint>();
        var seen = new HashSet<nint>();
        stack.Push(root);

        while (stack.Count > 0 && nodes.Count < 140)
        {
            var node = stack.Pop();
            if (node == nint.Zero || !seen.Add(node))
                continue;

            var isNull = ReadByte(handle, node + 0x19);
            if (isNull != 0)
                continue;

            var previous = ReadPointer(handle, node + 0x00);
            var next = ReadPointer(handle, node + 0x10);
            var value = ReadPointer(handle, node + 0x28);

            if (IsPlausiblePointer(previous))
                stack.Push(previous);
            if (IsPlausiblePointer(next))
                stack.Push(next);

            var slot = TryReadInventorySlotItem(handle, value, columns, rows);
            if (slot is not null)
                nodes.Add(slot.Value);
        }

        return nodes;
    }

    private List<InventoryNode> ReadInventoryCellArray(SafeProcessHandle handle, nint cellArrayPtr, int columns, int rows)
    {
        var nodesBySlot = new Dictionary<nint, InventoryNode>();
        var cellCount = columns * rows;

        for (var index = 0; index < cellCount; index++)
        {
            var slotPtr = ReadPointer(handle, cellArrayPtr + (index * 8));
            if (!IsPlausiblePointer(slotPtr) || nodesBySlot.ContainsKey(slotPtr))
                continue;

            var slot = TryReadInventorySlotItem(handle, slotPtr, columns, rows);
            if (slot is not null)
                nodesBySlot[slotPtr] = slot.Value;
        }

        return nodesBySlot.Values.ToList();
    }

    private InventoryNode? TryReadInventorySlotItem(SafeProcessHandle handle, nint slotItemPtr, int columns, int rows)
    {
        if (!IsPlausiblePointer(slotItemPtr))
            return null;

        var entity = ReadPointer(handle, slotItemPtr);
        var xMin = ReadInt32(handle, slotItemPtr + 0x08);
        var yMin = ReadInt32(handle, slotItemPtr + 0x0C);
        var xMax = ReadInt32(handle, slotItemPtr + 0x10);
        var yMax = ReadInt32(handle, slotItemPtr + 0x14);

        if (!IsPlausiblePointer(entity))
            return null;
        if (xMin < 0 || yMin < 0 || xMax <= xMin || yMax <= yMin || xMax > columns || yMax > rows)
            return null;

        return new InventoryNode(entity);
    }

    private int? ReadStackSize(SafeProcessHandle handle, nint entityAddr)
    {
        var stackComponent = TryGetNamedComponent(handle, entityAddr, "Stack");
        if (stackComponent == nint.Zero)
            return null;

        var value = ReadInt32(handle, stackComponent + 0x18);
        return value is > 0 and < 10_000 ? value : null;
    }

    private string? ReadPrimaryBaseId(SafeProcessHandle handle, nint entityAddr)
    {
        var baseComponent = TryGetNamedComponent(handle, entityAddr, "Base");
        if (baseComponent == nint.Zero)
            return null;

        var ptr = ReadPointer(handle, baseComponent + 0x18);
        if (!IsPlausiblePointer(ptr))
            return null;

        foreach (var candidate in ReadCandidateTexts(handle, ptr))
        {
            if (!candidate.Contains("Art/", StringComparison.OrdinalIgnoreCase)
                && !candidate.Contains(".dds", StringComparison.OrdinalIgnoreCase)
                && CurrencyItemCatalog.IsCandidateInventoryItemId(candidate))
                return candidate;
        }

        return null;
    }

    private IEnumerable<string> ReadCandidateTexts(SafeProcessHandle handle, nint ptr)
    {
        foreach (var address in new[] { ptr, ptr + 0x06, ReadPointer(handle, ptr), ReadPointer(handle, ptr + 0x08) })
        {
            if (!IsPlausiblePointer(address))
                continue;

            var text = ReadAsciiString(handle, address, 180);
            if (!string.IsNullOrWhiteSpace(text))
                yield return text;

            var unicode = ReadUnicodeString(handle, address, 180);
            if (!string.IsNullOrWhiteSpace(unicode))
                yield return unicode;
        }
    }

    private GameXpReading? ReadPlayerXpLevel(SafeProcessHandle handle, nint playerComponent)
    {
        var xpOffset = Volatile.Read(ref _cachedPlayerXpOffset);
        var levelOffset = Volatile.Read(ref _cachedPlayerLevelOffset);
        var reading = TryReadPlayerXpLevel(handle, playerComponent, xpOffset, levelOffset);
        if (reading is not null)
            return reading;

        if (xpOffset != Poe2Offsets.Player_Xp || levelOffset != Poe2Offsets.Player_Level)
        {
            reading = TryReadPlayerXpLevel(handle, playerComponent, Poe2Offsets.Player_Xp, Poe2Offsets.Player_Level);
            if (reading is not null)
            {
                Interlocked.Exchange(ref _cachedPlayerXpOffset, Poe2Offsets.Player_Xp);
                Interlocked.Exchange(ref _cachedPlayerLevelOffset, Poe2Offsets.Player_Level);
                return reading;
            }
        }

        return DiscoverPlayerXpLevelOffsets(handle, playerComponent);
    }

    private GameXpReading? TryReadPlayerXpLevel(SafeProcessHandle handle, nint playerComponent, int xpOffset, int levelOffset)
    {
        var xpBytes = new byte[4];
        if (!ReadProcessMemory(handle, playerComponent + xpOffset, xpBytes, 4, out _))
            return null;

        var levelBytes = new byte[1];
        if (!ReadProcessMemory(handle, playerComponent + levelOffset, levelBytes, 1, out _))
            return null;

        var xp = (long)BitConverter.ToUInt32(xpBytes);
        var level = (int)levelBytes[0];

        return IsPlausiblePlayerXpLevel(xp, level)
            ? new GameXpReading(xp, level)
            : null;
    }

    private GameXpReading? DiscoverPlayerXpLevelOffsets(SafeProcessHandle handle, nint playerComponent)
    {
        (int XpOffset, int LevelOffset, GameXpReading Reading, int Score)? best = null;

        for (var levelOffset = 0x160; levelOffset <= 0x280; levelOffset++)
        {
            var level = ReadByte(handle, playerComponent + levelOffset);
            if (level is < 1 or > 100)
                continue;

            for (var xpOffset = 0x140; xpOffset <= 0x260; xpOffset += 4)
            {
                var xp = (long)ReadUInt32(handle, playerComponent + xpOffset);
                if (!IsXpInLevelRange(xp, level))
                    continue;

                var score =
                    Math.Abs(xpOffset - Poe2Offsets.Player_Xp) +
                    Math.Abs(levelOffset - Poe2Offsets.Player_Level);
                var reading = new GameXpReading(xp, level);

                if (best is null || score < best.Value.Score)
                    best = (xpOffset, levelOffset, reading, score);
            }
        }

        if (best is null)
            return null;

        Interlocked.Exchange(ref _cachedPlayerXpOffset, best.Value.XpOffset);
        Interlocked.Exchange(ref _cachedPlayerLevelOffset, best.Value.LevelOffset);

        if (best.Value.XpOffset != Poe2Offsets.Player_Xp ||
            best.Value.LevelOffset != Poe2Offsets.Player_Level)
        {
            _logger.LogInformation(
                "Discovered player XP/level at Player+0x{XpOffset:X}/0x{LevelOffset:X}",
                best.Value.XpOffset,
                best.Value.LevelOffset);
        }

        return best.Value.Reading;
    }

    private static bool IsPlausiblePlayerXpLevel(long xp, int level) =>
        xp > 0 && level is >= 1 and <= 100 && IsXpInLevelRange(xp, level);

    private static bool IsXpInLevelRange(long xp, int level)
    {
        if (xp <= 0 || level is < 1 or > 100)
            return false;

        var minXp = Poe2XpTable.GetXpForLevel(level);
        if (xp < minXp)
            return false;

        return level >= 100 || xp < Poe2XpTable.GetXpForLevel(level + 1);
    }

    private nint FindPlayerComponent(SafeProcessHandle handle, nint areaInstance)
    {
        var cachedOffset = Volatile.Read(ref _cachedEntityListOffset);
        var component = FindPlayerComponentAtEntityListOffset(handle, areaInstance, cachedOffset);
        if (component != nint.Zero)
            return component;

        if (cachedOffset != Poe2Offsets.AreaInstance_EntityList)
        {
            component = FindPlayerComponentAtEntityListOffset(handle, areaInstance, Poe2Offsets.AreaInstance_EntityList);
            if (component != nint.Zero)
            {
                Interlocked.Exchange(ref _cachedEntityListOffset, Poe2Offsets.AreaInstance_EntityList);
                return component;
            }
        }

        var discovered = DiscoverEntityListOffset(handle, areaInstance);
        if (discovered is null)
            return nint.Zero;

        Interlocked.Exchange(ref _cachedEntityListOffset, discovered.Value.Offset);
        if (discovered.Value.Offset != Poe2Offsets.AreaInstance_EntityList)
        {
            _logger.LogInformation("Discovered entity list at AreaInstance+0x{Offset:X}",
                discovered.Value.Offset);
        }

        return discovered.Value.PlayerComponent;
    }

    private nint FindPlayerComponentAtEntityListOffset(SafeProcessHandle handle, nint areaInstance, int entityListOffset)
    {
        var entityMapAddr = areaInstance + entityListOffset;
        var entities = ReadStdMapEntities(handle, entityMapAddr);

        foreach (var entityAddr in entities)
        {
            var component = TryGetPlayerComponent(handle, entityAddr);
            if (component != nint.Zero)
                return component;
        }

        // Also check SleepingEntities (offset + 0x10 from AwakeEntities)
        var sleepingMapAddr = entityMapAddr + 0x10;
        var sleepingEntities = ReadStdMapEntities(handle, sleepingMapAddr);

        foreach (var entityAddr in sleepingEntities)
        {
            var component = TryGetPlayerComponent(handle, entityAddr);
            if (component != nint.Zero)
                return component;
        }

        return nint.Zero;
    }

    private (int Offset, nint PlayerComponent)? DiscoverEntityListOffset(SafeProcessHandle handle, nint areaInstance)
    {
        for (var offset = 0x900; offset <= 0xD40; offset += nint.Size)
        {
            var component = FindPlayerComponentAtEntityListOffset(handle, areaInstance, offset);
            if (component != nint.Zero)
                return (offset, component);
        }

        return null;
    }

    private List<nint> ReadStdMapEntities(SafeProcessHandle handle, nint mapAddr, int maxEntries = 2000)
    {
        var result = new List<nint>();

        var head = ReadPointer(handle, mapAddr + Poe2Offsets.StdMap_Head);
        var size = ReadInt32(handle, mapAddr + Poe2Offsets.StdMap_Size);

        if (head == nint.Zero || size <= 0 || size > maxEntries)
            return result;

        // Root is Head.Parent (+0x08) in MSVC std::map
        var root = ReadPointer(handle, head + 0x08);
        if (root == nint.Zero || root == head)
            return result;

        // Iterative in-order traversal using Morris-like approach
        var stack = new Stack<nint>();
        var visited = new HashSet<nint>();
        stack.Push(root);

        while (stack.Count > 0 && result.Count < maxEntries)
        {
            var node = stack.Pop();
            if (node == nint.Zero || node == head || !visited.Add(node)) continue;

            var entityPtr = ReadPointer(handle, node + Poe2Offsets.StdMapNode_EntityPtr);
            if (entityPtr != nint.Zero)
                result.Add(entityPtr);

            var left = ReadPointer(handle, node + Poe2Offsets.StdMapNode_Left);
            var right = ReadPointer(handle, node + Poe2Offsets.StdMapNode_Right);

            if (right != nint.Zero && right != head && !visited.Contains(right))
                stack.Push(right);
            if (left != nint.Zero && left != head && !visited.Contains(left))
                stack.Push(left);
        }

        return result;
    }

    private nint TryGetPlayerComponent(SafeProcessHandle handle, nint entityAddr) =>
        TryGetNamedComponent(handle, entityAddr, "Player");

    private nint TryGetNamedComponent(SafeProcessHandle handle, nint entityAddr, string targetName)
    {
        // Entity + 0x08 → EntityDetailsPtr
        var entityDetails = ReadPointer(handle, entityAddr + Poe2Offsets.Entity_EntityDetailsPtr);
        if (entityDetails == nint.Zero) return nint.Zero;

        // EntityDetails + 0x28 → ComponentLookUpPtr
        var componentLookUp = ReadPointer(handle, entityDetails + Poe2Offsets.EntityDetails_ComponentLookUpPtr);
        if (componentLookUp == nint.Zero) return nint.Zero;

        // ComponentLookUp + 0x28 → StdBucket
        var bucketAddr = componentLookUp + Poe2Offsets.ComponentLookUp_StdBucket;

        // StdBucket.Data is a StdVector at +0x00
        var dataBegin = ReadPointer(handle, bucketAddr + Poe2Offsets.StdBucket_Data + Poe2Offsets.StdVector_Begin);
        var dataEnd = ReadPointer(handle, bucketAddr + Poe2Offsets.StdBucket_Data + Poe2Offsets.StdVector_End);
        if (dataBegin == nint.Zero || dataEnd == nint.Zero) return nint.Zero;

        var totalBytes = (long)dataEnd - (long)dataBegin;
        if (totalBytes <= 0 || totalBytes > 50 * Poe2Offsets.ComponentNameIndex_Size)
            return nint.Zero;

        var entryCount = (int)(totalBytes / Poe2Offsets.ComponentNameIndex_Size);
        var entriesData = new byte[totalBytes];
        if (!ReadProcessMemory(handle, dataBegin, entriesData, (int)totalBytes, out _))
            return nint.Zero;

        // Read component list pointers (StdVector of IntPtr)
        var compListBegin = ReadPointer(handle, entityAddr + Poe2Offsets.Entity_ComponentListPtr + Poe2Offsets.StdVector_Begin);
        var compListEnd = ReadPointer(handle, entityAddr + Poe2Offsets.Entity_ComponentListPtr + Poe2Offsets.StdVector_End);
        if (compListBegin == nint.Zero || compListEnd == nint.Zero) return nint.Zero;

        var compListBytes = (long)compListEnd - (long)compListBegin;
        if (compListBytes <= 0 || compListBytes > 50 * nint.Size) return nint.Zero;

        var compListCount = (int)(compListBytes / nint.Size);
        var compListData = new byte[compListBytes];
        if (!ReadProcessMemory(handle, compListBegin, compListData, (int)compListBytes, out _))
            return nint.Zero;

        // Search for the requested component in the name-index entries
        for (var i = 0; i < entryCount; i++)
        {
            var offset = i * Poe2Offsets.ComponentNameIndex_Size;
            var namePtr = (nint)BitConverter.ToInt64(entriesData, offset + Poe2Offsets.ComponentNameIndex_NamePtr);
            var index = BitConverter.ToInt32(entriesData, offset + Poe2Offsets.ComponentNameIndex_Index);

            if (namePtr == nint.Zero || index < 0 || index >= compListCount) continue;

            var name = ReadAsciiString(handle, namePtr, 32);
            if (name == targetName)
            {
                var componentAddr = (nint)BitConverter.ToInt64(compListData, index * nint.Size);
                return componentAddr;
            }
        }

        return nint.Zero;
    }

    private bool ValidatePlayerComponent(SafeProcessHandle handle, nint playerComponent)
    {
        var xpBytes = new byte[4];
        if (!ReadProcessMemory(handle, playerComponent + Poe2Offsets.Player_Xp, xpBytes, 4, out _))
            return false;
        var xp = BitConverter.ToUInt32(xpBytes);
        return xp > 0;
    }

    public void InvalidatePlayerCache()
    {
        Interlocked.Exchange(ref _cachedPlayerComponent, nint.Zero);
        Interlocked.Exchange(ref _cachedAreaInstance, nint.Zero);
        // The player inventory usually survives area transitions. Keep the
        // cached pointer across zone changes so short side areas do not start
        // with a cold heap scan; ReadCachedInventoryItems clears it if it goes
        // stale.
    }

    public void Disconnect()
    {
        var old = Interlocked.Exchange(ref _resolved, null);
        Interlocked.Exchange(ref _cachedPlayerComponent, nint.Zero);
        Interlocked.Exchange(ref _cachedAreaInstance, nint.Zero);
        Interlocked.Exchange(ref _cachedPlayerInventory, nint.Zero);
        Interlocked.Exchange(ref _lastInventoryDiscoveryFailureTicks, 0);
        old?.Handle.Dispose();
    }

    public void Dispose()
    {
        Disconnect();
        _connectLock.Dispose();
    }

    private void MarkStale()
    {
        var old = Interlocked.Exchange(ref _resolved, null);
        Interlocked.Exchange(ref _cachedPlayerComponent, nint.Zero);
        Interlocked.Exchange(ref _cachedAreaInstance, nint.Zero);
        Interlocked.Exchange(ref _cachedPlayerInventory, nint.Zero);
        Interlocked.Exchange(ref _lastInventoryDiscoveryFailureTicks, 0);
        old?.Handle.Dispose();
    }

    private static Process? FindPoe2Process()
    {
        foreach (var name in Poe2Offsets.ProcessNames)
        {
            var processes = Process.GetProcessesByName(name);
            if (processes.Length > 0)
            {
                for (var i = 1; i < processes.Length; i++)
                    processes[i].Dispose();
                return processes[0];
            }
        }
        return null;
    }

    private nint ReadPointer(SafeProcessHandle handle, nint address)
    {
        var buf = new byte[nint.Size];
        if (!ReadProcessMemory(handle, address, buf, buf.Length, out _))
            return nint.Zero;
        return (nint)BitConverter.ToInt64(buf);
    }

    private int ReadInt32(SafeProcessHandle handle, nint address)
    {
        var buf = new byte[4];
        if (!ReadProcessMemory(handle, address, buf, 4, out _))
            return 0;
        return BitConverter.ToInt32(buf);
    }

    private uint ReadUInt32(SafeProcessHandle handle, nint address)
    {
        var buf = new byte[4];
        if (!ReadProcessMemory(handle, address, buf, 4, out _))
            return 0;
        return BitConverter.ToUInt32(buf);
    }

    private byte ReadByte(SafeProcessHandle handle, nint address)
    {
        var buf = new byte[1];
        if (!ReadProcessMemory(handle, address, buf, 1, out _))
            return byte.MaxValue;
        return buf[0];
    }

    private string? ReadAsciiString(SafeProcessHandle handle, nint address, int maxLen)
    {
        var buf = new byte[maxLen];
        if (!ReadProcessMemory(handle, address, buf, maxLen, out var bytesRead))
            return null;
        var len = Array.IndexOf(buf, (byte)0, 0, (int)Math.Min(bytesRead, maxLen));
        if (len < 0) len = (int)Math.Min(bytesRead, maxLen);
        return Encoding.ASCII.GetString(buf, 0, len);
    }

    private string? ReadUnicodeString(SafeProcessHandle handle, nint address, int maxLen)
    {
        var buf = new byte[maxLen * 2];
        if (!ReadProcessMemory(handle, address, buf, buf.Length, out var bytesRead) || bytesRead.ToInt64() <= 0)
            return null;

        var text = Encoding.Unicode.GetString(buf, 0, (int)Math.Min(buf.Length, bytesRead.ToInt64()));
        var len = text.IndexOf('\0');
        if (len >= 0)
            text = text[..len];

        text = new string(text.Select(c => c is >= ' ' and <= '~' ? c : ' ').ToArray()).Trim();
        return text.Length == 0 ? null : text;
    }

    private static bool IsReadable(MemoryBasicInformation64 mbi) =>
        mbi.State == MEM_COMMIT
        && (mbi.Protect & PAGE_GUARD) == 0
        && (mbi.Protect & PAGE_NOACCESS) == 0;

    private static bool IsLikelyHeapRegion(MemoryBasicInformation64 mbi)
    {
        var baseAddress = (long)mbi.BaseAddress;
        if (baseAddress <= 0x10000 || baseAddress >= 0x00007FFFFFFF0000)
            return false;

        return IsWritable(mbi) && mbi.RegionSize is >= 0x1000 and <= 0x20000000;
    }

    private static bool IsPlausibleInventoryRegion(MemoryBasicInformation64 mbi)
    {
        var baseAddress = (long)mbi.BaseAddress;
        if (baseAddress <= 0x10000 || baseAddress >= 0x00007FFFFFFF0000)
            return false;

        return mbi.RegionSize is >= 0x1000 and <= 0x20000000;
    }

    private static bool IsWritable(MemoryBasicInformation64 mbi) =>
        (mbi.Protect & 0x04) != 0 || // PAGE_READWRITE
        (mbi.Protect & 0x08) != 0 || // PAGE_WRITECOPY
        (mbi.Protect & 0x40) != 0 || // PAGE_EXECUTE_READWRITE
        (mbi.Protect & 0x80) != 0;   // PAGE_EXECUTE_WRITECOPY

    private static bool IsLikelyInventoryCellArrayVector(nint begin, nint end, nint capacity, int columns, int rows)
    {
        if (!IsLikelyHeapPointer(begin) || !IsLikelyHeapPointer(end) || !IsLikelyHeapPointer(capacity))
            return false;

        var expectedBytes = columns * rows * 8;
        return end == capacity && (long)end - (long)begin == expectedBytes;
    }

    private static bool IsLikelyHeapPointer(nint value) =>
        (long)value is > 0x10000 and < 0x00007FFFFFFF0000;

    private static bool IsPlausiblePointer(nint value) =>
        value != nint.Zero && (long)value is > 0x10000 and < 0x00007FFFFFFF0000;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation64
    {
        public ulong BaseAddress;
        public ulong AllocationBase;
        public uint AllocationProtect;
        public uint Alignment1;
        public ulong RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
        public uint Alignment2;
    }

    private sealed record RawInventoryCandidate(nint Address, int Columns, int Rows, int ItemCount, nint HashPtr, nint CellArrayPtr);
    private sealed record InventoryCandidate(nint Address, int ItemCount, int NodeCount);
    private readonly record struct InventoryNode(nint Entity);

    internal static int? ScanForPattern(ReadOnlySpan<byte> buffer, byte[] pattern, byte[] mask)
    {
        if (pattern.Length != mask.Length || pattern.Length == 0)
            return null;

        var limit = buffer.Length - pattern.Length;
        for (var i = 0; i <= limit; i++)
        {
            var match = true;
            for (var j = 0; j < pattern.Length; j++)
            {
                if ((buffer[i + j] & mask[j]) != (pattern[j] & mask[j]))
                {
                    match = false;
                    break;
                }
            }
            if (match) return i;
        }
        return null;
    }

    internal static long CalculateRipRelativeAddress(long matchAddr, int ripOffset, int rip32Value)
    {
        var instructionEnd = matchAddr + ripOffset + 4;
        return instructionEnd + rip32Value;
    }
}
