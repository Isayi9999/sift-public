using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Sift.Memory.Tests;

public class PatternScanTests
{
    [Fact]
    public void ScanForPattern_FindsPatternAtCorrectOffset()
    {
        var buffer = new byte[100];
        // Place pattern at offset 20
        var pattern = Poe2Offsets.GameStatePattern;
        Array.Copy(pattern, 0, buffer, 20, pattern.Length);
        // Fill wildcard bytes with arbitrary data
        buffer[23] = 0xAB;
        buffer[24] = 0xCD;
        buffer[25] = 0xEF;
        buffer[26] = 0x01;

        var result = Poe2MemoryReader.ScanForPattern(buffer, Poe2Offsets.GameStatePattern, Poe2Offsets.GameStatePatternMask);

        Assert.NotNull(result);
        Assert.Equal(20, result.Value);
    }

    [Fact]
    public void ScanForPattern_ReturnsNull_WhenPatternNotPresent()
    {
        var buffer = new byte[100];
        // Fill with random non-matching data
        new Random(42).NextBytes(buffer);

        var result = Poe2MemoryReader.ScanForPattern(buffer, Poe2Offsets.GameStatePattern, Poe2Offsets.GameStatePatternMask);

        Assert.Null(result);
    }

    [Fact]
    public void ScanForPattern_RespectsMask_WildcardBytesMatchAnything()
    {
        var pattern = new byte[] { 0xAA, 0x00, 0xCC };
        var mask = new byte[] { 0xFF, 0x00, 0xFF };
        var buffer = new byte[] { 0x00, 0x00, 0xAA, 0xFF, 0xCC, 0x00 };

        var result = Poe2MemoryReader.ScanForPattern(buffer, pattern, mask);

        Assert.NotNull(result);
        Assert.Equal(2, result.Value);
    }

    [Fact]
    public void ScanForPattern_FindsFirstOccurrence()
    {
        var pattern = new byte[] { 0xDE, 0xAD };
        var mask = new byte[] { 0xFF, 0xFF };
        var buffer = new byte[] { 0x00, 0xDE, 0xAD, 0x00, 0xDE, 0xAD };

        var result = Poe2MemoryReader.ScanForPattern(buffer, pattern, mask);

        Assert.NotNull(result);
        Assert.Equal(1, result.Value);
    }

    [Fact]
    public void ScanForPattern_EmptyPattern_ReturnsNull()
    {
        var buffer = new byte[10];
        var result = Poe2MemoryReader.ScanForPattern(buffer, [], []);
        Assert.Null(result);
    }

    [Fact]
    public void CalculateRipRelativeAddress_ReturnsCorrectAbsoluteAddress()
    {
        // Pattern match at address 0x1000
        // RIP offset is 3 (the 32-bit offset starts at byte 3 of the pattern)
        // RIP 32-bit value is 0x500
        // instructionEnd = 0x1000 + 3 + 4 = 0x1007
        // target = 0x1007 + 0x500 = 0x1507
        var result = Poe2MemoryReader.CalculateRipRelativeAddress(0x1000, 3, 0x500);
        Assert.Equal(0x1507, result);
    }

    [Fact]
    public void CalculateRipRelativeAddress_NegativeOffset_ReturnsCorrectAddress()
    {
        // Negative RIP offset (backward reference)
        // matchAddr = 0x2000, ripOffset = 3, rip32 = -0x100
        // instructionEnd = 0x2000 + 3 + 4 = 0x2007
        // target = 0x2007 + (-0x100) = 0x1F07
        var result = Poe2MemoryReader.CalculateRipRelativeAddress(0x2000, 3, -0x100);
        Assert.Equal(0x1F07, result);
    }

    [Fact]
    public void XpUintToLong_Zero()
    {
        uint raw = 0;
        long xp = raw;
        Assert.Equal(0L, xp);
    }

    [Fact]
    public void XpUintToLong_IntMaxValue()
    {
        uint raw = (uint)int.MaxValue;
        long xp = raw;
        Assert.Equal(2_147_483_647L, xp);
    }

    [Fact]
    public void XpUintToLong_IntMaxValuePlusOne()
    {
        uint raw = (uint)int.MaxValue + 1;
        long xp = raw;
        Assert.Equal(2_147_483_648L, xp);
    }

    [Fact]
    public void XpUintToLong_MaxPoe2Xp()
    {
        uint raw = 4_250_334_444;
        long xp = raw;
        Assert.Equal(4_250_334_444L, xp);
    }

    [Fact]
    public void InvalidatePlayerCache_KeepsInventoryCache()
    {
        using var reader = new Poe2MemoryReader(NullLogger<Poe2MemoryReader>.Instance);
        var field = typeof(Poe2MemoryReader).GetField(
            "_cachedPlayerInventory",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);

        field!.SetValue(reader, new nint(0x1234));

        reader.InvalidatePlayerCache();

        Assert.Equal(new nint(0x1234), field.GetValue(reader));
    }

    [Fact]
    public void IsLikelyHeapPointer_AcceptsLowerUserModePointers()
    {
        var method = typeof(Poe2MemoryReader).GetMethod(
            "IsLikelyHeapPointer",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(method);

        Assert.True((bool)method!.Invoke(null, [new nint(0x0000008000000000)])!);
        Assert.False((bool)method.Invoke(null, [nint.Zero])!);
        Assert.False((bool)method.Invoke(null, [new nint(unchecked((long)0xFFFF800000000000))])!);
    }

    [Theory]
    [InlineData("G3_11", true)]
    [InlineData("MapSevenWaters", true)]
    [InlineData("Infested Barrens", true)]
    [InlineData("Neck", false)]
    [InlineData("Loaders::CraftingBenchUnlockCategories>(void)", false)]
    public void IsLikelyZoneName_Strict_FiltersAreaNamesFromPointerNoise(string value, bool expected)
    {
        var method = typeof(Poe2MemoryReader).GetMethod(
            "IsLikelyZoneName",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(method);

        Assert.Equal(expected, (bool)method!.Invoke(null, [value, true])!);
    }

    [Fact]
    public void IsXpInLevelRange_ValidatesCumulativeXpAgainstLevel()
    {
        var method = typeof(Poe2MemoryReader).GetMethod(
            "IsXpInLevelRange",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(method);

        Assert.True((bool)method!.Invoke(null, [20_171_471L, 41])!);
        Assert.False((bool)method.Invoke(null, [20_171_470L, 41])!);
    }

    [Fact]
    public void PrepareInventoryDiscoveryAttempt_ResetsAfterCooldown()
    {
        using var reader = new Poe2MemoryReader(NullLogger<Poe2MemoryReader>.Instance);
        var exhausted = typeof(Poe2MemoryReader).GetField(
            "_inventoryDiscoveryExhausted",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var failureTicks = typeof(Poe2MemoryReader).GetField(
            "_lastInventoryDiscoveryFailureTicks",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var method = typeof(Poe2MemoryReader).GetMethod(
            "PrepareInventoryDiscoveryAttempt",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(exhausted);
        Assert.NotNull(failureTicks);
        Assert.NotNull(method);

        exhausted!.SetValue(reader, true);
        failureTicks!.SetValue(reader, DateTime.UtcNow.AddMinutes(-1).Ticks);

        Assert.True((bool)method!.Invoke(reader, [])!);
        Assert.False((bool)exhausted.GetValue(reader)!);
    }

    [Fact]
    public void PrepareInventoryDiscoveryAttempt_WaitsDuringCooldown()
    {
        using var reader = new Poe2MemoryReader(NullLogger<Poe2MemoryReader>.Instance);
        var exhausted = typeof(Poe2MemoryReader).GetField(
            "_inventoryDiscoveryExhausted",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var failureTicks = typeof(Poe2MemoryReader).GetField(
            "_lastInventoryDiscoveryFailureTicks",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var method = typeof(Poe2MemoryReader).GetMethod(
            "PrepareInventoryDiscoveryAttempt",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(exhausted);
        Assert.NotNull(failureTicks);
        Assert.NotNull(method);

        exhausted!.SetValue(reader, true);
        failureTicks!.SetValue(reader, DateTime.UtcNow.Ticks);

        Assert.False((bool)method!.Invoke(reader, [])!);
        Assert.True((bool)exhausted.GetValue(reader)!);
    }

    [Fact]
    public void MergeInventoryNodes_UnionsArrayAndHashNodes()
    {
        var nodeType = typeof(Poe2MemoryReader).GetNestedType(
            "InventoryNode",
            BindingFlags.NonPublic);
        var method = typeof(Poe2MemoryReader).GetMethod(
            "MergeInventoryNodes",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(nodeType);
        Assert.NotNull(method);

        var arrayNodes = CreateInventoryNodeList(nodeType!, 0x1000, 0x2000);
        var hashNodes = CreateInventoryNodeList(nodeType!, 0x2000, 0x3000);

        var merged = method!.Invoke(null, [arrayNodes, hashNodes]);
        var count = (int)merged!.GetType().GetProperty("Count")!.GetValue(merged)!;

        Assert.Equal(3, count);
    }

    private static object CreateInventoryNodeList(Type nodeType, params long[] entities)
    {
        var listType = typeof(List<>).MakeGenericType(nodeType);
        var list = Activator.CreateInstance(listType)!;
        var add = listType.GetMethod("Add")!;
        var constructor = nodeType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            [typeof(nint)],
            null)!;

        foreach (var entity in entities)
            add.Invoke(list, [constructor.Invoke([new nint(entity)])]);

        return list;
    }
}
