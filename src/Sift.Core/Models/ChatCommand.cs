namespace Sift.Core.Models;

public class ChatCommand
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string CommandText { get; set; } = string.Empty;
    public bool AutoSend { get; set; } = true;
    public string? HotkeyBinding { get; set; }
    public int SortOrder { get; set; }
}
