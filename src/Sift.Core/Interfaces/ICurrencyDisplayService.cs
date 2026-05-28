namespace Sift.Core.Interfaces;

public interface ICurrencyDisplayService
{
    bool IsDivinePrimary { get; }
    decimal DivinePrice { get; }
    string PrimaryCurrency { get; }
    string PrimaryAlt { get; }

    void Toggle();
    void UpdateDivinePrice(decimal chaosPerDivine);
    void UpdateCurrencyIcons(IDictionary<string, string> icons);

    string DisplayCost(decimal chaosCost);
    string? CurrencyIcon(string currencyName);

    event Action? OnChanged;
}
