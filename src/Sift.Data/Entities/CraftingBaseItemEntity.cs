namespace Sift.Data.Entities;

public class CraftingBaseItemEntity
{
    public int Id { get; set; }
    public required string BaseItemId { get; set; }
    public required string Name { get; set; }
    public required string ItemClass { get; set; }
    public required string TagsJson { get; set; }
    public int DropLevel { get; set; }
    public string? ImplicitsJson { get; set; }
}
