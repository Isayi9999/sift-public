namespace Sift.Core.Models;

public enum LeagueCategory
{
    Standard,
    Challenge
}

public record League(
    string Id,
    string Name,
    string Realm,
    LeagueCategory Category);
