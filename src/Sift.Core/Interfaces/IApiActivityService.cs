namespace Sift.Core.Interfaces;

public interface IApiActivityService
{
    string? CurrentActivity { get; }
    event Action? Changed;
    void SetActivity(string? text);
}

public class ApiActivityService : IApiActivityService
{
    public string? CurrentActivity { get; private set; }
    public event Action? Changed;

    public void SetActivity(string? text)
    {
        CurrentActivity = text;
        Changed?.Invoke();
    }
}
