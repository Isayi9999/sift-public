using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IBaseItemDataService
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    BaseItemDefenses? GetBaseDefenses(string typeLine);
    string? ResolveBaseType(string fullName);
}
