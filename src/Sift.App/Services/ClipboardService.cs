using System.Windows;
using Sift.Core.Interfaces;

namespace Sift.App.Services;

public class ClipboardService : IClipboardService
{
    public string? GetText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : null;
        }
        catch
        {
            return null;
        }
    }
}
