namespace Sift.Data.Entities;

public class ChatCommandEntity
{
    public string Id { get; set; } = string.Empty;
    public string CommandText { get; set; } = string.Empty;
    public bool AutoSend { get; set; } = true;
    public string? HotkeyBinding { get; set; }
    public int SortOrder { get; set; }
}
