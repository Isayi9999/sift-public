using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public record StashTab(
    string Id,
    string Name,
    string Type,
    int Index,
    string? Colour,
    IReadOnlyList<StashTab> Children);

public record StashTabContents(
    string Id,
    string Name,
    string Type,
    IReadOnlyList<StashItem> Items);

public record StashItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string TypeLine { get; init; }
    public required ItemRarity Rarity { get; init; }
    public int ItemLevel { get; init; }
    public bool Identified { get; init; } = true;
    public bool Corrupted { get; init; }
    public string Icon { get; init; } = string.Empty;
    public int X { get; init; }
    public int Y { get; init; }
    public int W { get; init; }
    public int H { get; init; }
    public int? StackSize { get; init; }
    public IReadOnlyList<string> ExplicitMods { get; init; } = [];
    public IReadOnlyList<string> ImplicitMods { get; init; } = [];
    public int? Sockets { get; init; }
    public IReadOnlyList<StashItemProperty> Properties { get; init; } = [];
    public IReadOnlyList<StashItemProperty> Requirements { get; init; } = [];
}

public record StashItemProperty(string Name, string? Value);

public interface IStashApiClient
{
    Task<IReadOnlyList<StashTab>> GetTabsAsync(string league, CancellationToken cancellationToken = default);
    Task<StashTabContents> GetTabContentsAsync(string league, string tabId, CancellationToken cancellationToken = default);
    Task<StashTabContents> GetSubTabContentsAsync(string league, string tabId, string subTabId, CancellationToken cancellationToken = default);
}
