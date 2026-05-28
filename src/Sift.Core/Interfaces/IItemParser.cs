using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IItemParser
{
    ParsedItem? Parse(string clipboardText);
}
