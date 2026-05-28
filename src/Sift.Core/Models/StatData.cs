namespace Sift.Core.Models;

public enum StatCategory
{
    Explicit,
    Implicit,
    Crafted,
    Enchant,
    Pseudo
}

public record StatEntry(string Id, string Text, StatCategory Category);
