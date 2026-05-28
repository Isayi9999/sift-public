using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface ICraftingItemAnalyzer
{
    CraftableItem? AnalyzeItem(string clipboardText);
}
