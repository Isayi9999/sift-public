using Sift.Core.Models;

namespace Sift.Core.Interfaces;

public interface IChatCommandService
{
    IReadOnlyList<ChatCommand> Commands { get; }
    Task LoadAsync();
    Task AddAsync(ChatCommand command);
    Task RemoveAsync(Guid id);
    Task UpdateAsync(ChatCommand command);
    void Execute(ChatCommand command);
    IReadOnlyList<string> AvailableHotkeys { get; }
}
