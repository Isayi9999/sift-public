using System.ComponentModel.DataAnnotations;

namespace Sift.Data.Entities;

public class SettingEntity
{
    [Key]
    [MaxLength(256)]
    public required string Key { get; set; }

    [MaxLength(4096)]
    public required string Value { get; set; }
}
