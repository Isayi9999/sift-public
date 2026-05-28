namespace Sift.Memory;

// Offsets sourced from GameHelper2 (derekShaheen/GameHelper2 on GitHub, GPLv3).
// Verify against live GameHelper2 repo when PoE2 patches break the pattern scan.
internal static class Poe2Offsets
{
    // Pattern: "48 39 2D ?? ?? ?? ?? 0F 85 16 01 00 00"
    public static readonly byte[] GameStatePattern =
        [0x48, 0x39, 0x2D, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x85, 0x16, 0x01, 0x00, 0x00];

    public static readonly byte[] GameStatePatternMask =
        [0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    public const int GameStatePatternRipOffset = 3;

    // GameStateOffset struct — States is an inline buffer at 0x48
    public const int GameState_StatesBuffer = 0x48;
    public const int GameStateBufferEntrySize = 16; // StdTuple2D<IntPtr>
    public const int InGameStateIndex = 4; // hardcoded in GameHelper2 GameStateTypes enum

    // InGameStateOffset
    public const int InGameState_AreaInstanceData = 0x290;

    // AreaInstanceOffsets
    public const int AreaInstance_WorldAreaRef = 0xA0; // ptr → struct with zone name at +0x00 → ptr+6 (UTF-16)
    public const int AreaInstance_BaseAreaLevel = 0xC0; // base level before waystone scaling
    public const int AreaInstance_MonsterLevel = 0xC4; // effective monster level (= area level on the map)
    public const int AreaInstance_EntityList = 0xB68; // AwakeEntities StdMap (SleepingEntities at +0x10)

    // StdMap layout (red-black tree)
    public const int StdMap_Head = 0x00;
    public const int StdMap_Size = 0x08;

    // StdMap node layout
    public const int StdMapNode_Left = 0x00;
    public const int StdMapNode_Right = 0x10;
    public const int StdMapNode_IsNil = 0x19;
    public const int StdMapNode_Data = 0x20; // EntityNodeKey (8 bytes) + EntityNodeValue (8 bytes)
    public const int StdMapNode_EntityPtr = 0x28; // Data + 8 = entity IntPtr

    // Entity offsets
    public const int Entity_EntityDetailsPtr = 0x08;
    public const int Entity_ComponentListPtr = 0x10; // StdVector of IntPtr
    public const int Entity_Id = 0x80;

    // EntityDetails offsets
    public const int EntityDetails_ComponentLookUpPtr = 0x28;

    // ComponentLookUp offsets
    public const int ComponentLookUp_StdBucket = 0x28;

    // StdBucket — contains a StdVector at +0x00
    public const int StdBucket_Data = 0x00; // StdVector (Begin/End/Capacity)

    // ComponentNameAndIndexStruct (16 bytes each)
    public const int ComponentNameIndex_NamePtr = 0x00;
    public const int ComponentNameIndex_Index = 0x08;
    public const int ComponentNameIndex_Size = 0x10;

    // Player component offsets
    public const int Player_Xp = 0x1D8;
    public const int Player_Level = 0x204;

    // Map mod stats: StdVector of {int32 StatId, int32 Value} at AreaInstance+0x140
    // Validated against a live Crypt map (Monster Level 79)
    public const int AreaInstance_MapModStats = 0x140; // StdVector of MapModStatEntry (8 bytes each)
    public const int MapModStatEntry_Size = 8; // {int32 StatId, int32 Value}

    // Candidate objective/progress vector observed on endgame maps. Entries are
    // 0x58-byte objective records. The completed shape varies by map/content, so
    // callers compare the live count to the per-run entry baseline.
    public const int AreaInstance_MapCompletionVector = 0x08;
    public const int MapCompletionVectorEntry_Size = 0x58;

    // StdVector layout
    public const int StdVector_Begin = 0x00;
    public const int StdVector_End = 0x08;
    public const int StdVector_Capacity = 0x10;

    public static readonly string[] ProcessNames = ["PathOfExileSteam", "PathOfExile2", "PathOfExile"];
}
