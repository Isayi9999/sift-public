namespace Sift.Core.Interfaces;

public interface ITradeLoginService
{
    bool IsConnected { get; }
    Task<bool> LoginAsync();
    void Disconnect();
}
