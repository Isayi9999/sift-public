namespace Sift.Core.Interfaces;

public interface ISettingsWindowService
{
    void RequestClose();
    event Action<string>? NavigationRequested;
}
