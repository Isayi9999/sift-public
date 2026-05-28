using System.Text.Json.Serialization;

namespace Sift.API.Models;

public class GggTradeLeaguesResponse
{
    [JsonPropertyName("result")]
    public List<GggTradeLeague> Result { get; set; } = [];
}

public class GggTradeLeague
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("realm")]
    public string Realm { get; set; } = "";

    [JsonPropertyName("text")]
    public string Text { get; set; } = "";
}
