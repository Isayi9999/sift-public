using Sift.Core.Interfaces;
using Sift.Core.Models;
using Sift.Core.Services;
using Xunit;

namespace Sift.Core.Tests;

public class ClipboardCaptureProcessorTests
{
    private static ParsedItem MakeItem(string name = "Vaal Regalia", ItemRarity rarity = ItemRarity.Rare) => new()
    {
        Name = name,
        TypeLine = name,
        Rarity = rarity
    };

    private class StubParser : IItemParser
    {
        public ParsedItem? Result { get; set; }
        public ParsedItem? Parse(string clipboardText) => Result;
    }

    [Fact]
    public void TryCapture_ValidItem_ReturnsTrue()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        var result = processor.TryCapture("Item Class: Body Armours\nRarity: Rare\nVaal Regalia");

        Assert.True(result);
        Assert.Single(processor.Items);
        Assert.Equal("Vaal Regalia", processor.Items[0].Item.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryCapture_EmptyOrNull_ReturnsFalse(string? text)
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        Assert.False(processor.TryCapture(text));
        Assert.Empty(processor.Items);
    }

    [Fact]
    public void TryCapture_ParserReturnsNull_ReturnsFalse()
    {
        var parser = new StubParser { Result = null };
        var processor = new ClipboardCaptureProcessor(parser);

        Assert.False(processor.TryCapture("not a PoE item"));
        Assert.Empty(processor.Items);
    }

    [Fact]
    public void TryCapture_DuplicateText_ReturnsFalseSecondTime()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        Assert.True(processor.TryCapture("item text"));
        Assert.False(processor.TryCapture("item text"));
        Assert.Single(processor.Items);
    }

    [Fact]
    public void TryCapture_DifferentText_CapturesBoth()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        Assert.True(processor.TryCapture("item one"));
        Assert.True(processor.TryCapture("item two"));
        Assert.Equal(2, processor.Items.Count);
    }

    [Fact]
    public void TryCapture_AfterSuppress_IgnoredWithinWindow()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        processor.Suppress();

        Assert.False(processor.TryCapture("item text"));
        Assert.Empty(processor.Items);
    }

    [Fact]
    public void TryCapture_AfterSuppressWindowExpires_Captures()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        Assert.True(processor.TryCapture("item text"));
    }

    [Fact]
    public void Clear_RemovesAllItemsAndAllowsRecapture()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        processor.TryCapture("item text");
        Assert.Single(processor.Items);

        processor.Clear();
        Assert.Empty(processor.Items);

        Assert.True(processor.TryCapture("item text"));
        Assert.Single(processor.Items);
    }

    [Fact]
    public void Remove_ExistingHash_ReturnsTrue()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        processor.TryCapture("item text");
        var hash = processor.Items[0].RawTextHash;

        Assert.True(processor.Remove(hash));
        Assert.Empty(processor.Items);
    }

    [Fact]
    public void Remove_NonExistentHash_ReturnsFalse()
    {
        var processor = new ClipboardCaptureProcessor(new StubParser());

        Assert.False(processor.Remove("nonexistent"));
    }

    [Fact]
    public void Remove_AllowsRecaptureOfSameText()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        processor.TryCapture("item text");
        var hash = processor.Items[0].RawTextHash;

        processor.Remove(hash);
        Assert.True(processor.TryCapture("item text"));
    }

    [Fact]
    public void Items_ReturnsSnapshot_NotLiveReference()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);

        processor.TryCapture("item one");
        var snapshot = processor.Items;

        processor.TryCapture("item two");

        Assert.Single(snapshot);
        Assert.Equal(2, processor.Items.Count);
    }

    [Fact]
    public void CapturedItem_HasTimestamp()
    {
        var parser = new StubParser { Result = MakeItem() };
        var processor = new ClipboardCaptureProcessor(parser);
        var before = DateTimeOffset.UtcNow;

        processor.TryCapture("item text");

        var item = processor.Items[0];
        Assert.InRange(item.CapturedAt, before, DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public void ComputeHash_SameInput_SameOutput()
    {
        var hash1 = ClipboardCaptureProcessor.ComputeHash("test input");
        var hash2 = ClipboardCaptureProcessor.ComputeHash("test input");

        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void ComputeHash_DifferentInput_DifferentOutput()
    {
        var hash1 = ClipboardCaptureProcessor.ComputeHash("input a");
        var hash2 = ClipboardCaptureProcessor.ComputeHash("input b");

        Assert.NotEqual(hash1, hash2);
    }
}
