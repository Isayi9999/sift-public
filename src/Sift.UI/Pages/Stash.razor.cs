using System.Text.Json;

namespace Sift.UI.Pages;

public partial class Stash
{
    private static List<ExcludedMod>? DeserializeExcludedMods(string json)
        => JsonSerializer.Deserialize<List<ExcludedMod>>(json);
}
