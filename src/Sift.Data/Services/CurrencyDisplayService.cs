using Microsoft.EntityFrameworkCore;
using Sift.Core.Interfaces;
using Sift.Data.Entities;

namespace Sift.Data.Services;

public class CurrencyDisplayService : ICurrencyDisplayService
{
    private const string SettingKey = "display_currency";
    private readonly IDbContextFactory<SiftDbContext> _dbFactory;

    private bool _divinePrimary;
    private decimal _divinePrice;
    private Dictionary<string, string> _currencyIcons = new(StringComparer.OrdinalIgnoreCase);

    public CurrencyDisplayService(IDbContextFactory<SiftDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
        LoadPreference();
    }

    public bool IsDivinePrimary => _divinePrimary;
    public decimal DivinePrice => _divinePrice;
    public string PrimaryCurrency => _divinePrimary ? "Divine Orb" : "Chaos Orb";
    public string PrimaryAlt => _divinePrimary ? "div" : "c";

    public event Action? OnChanged;

    public void Toggle()
    {
        _divinePrimary = !_divinePrimary;
        SavePreference();
        OnChanged?.Invoke();
    }

    public void UpdateDivinePrice(decimal chaosPerDivine)
    {
        if (chaosPerDivine <= 0) return;
        var changed = _divinePrice != chaosPerDivine;
        _divinePrice = chaosPerDivine;
        if (changed)
            OnChanged?.Invoke();
    }

    public void UpdateCurrencyIcons(IDictionary<string, string> icons)
    {
        _currencyIcons = new Dictionary<string, string>(icons, StringComparer.OrdinalIgnoreCase);
    }

    public string DisplayCost(decimal chaosCost) =>
        _divinePrimary && _divinePrice > 0
            ? FormatCost(chaosCost / _divinePrice)
            : FormatCost(chaosCost);

    public string? CurrencyIcon(string currencyName)
    {
        if (_currencyIcons.TryGetValue(currencyName, out var icon))
            return icon;

        foreach (var prefix in new[] { "Greater ", "Perfect " })
        {
            if (currencyName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var baseName = currencyName[prefix.Length..];
                if (_currencyIcons.TryGetValue(baseName, out var baseIcon))
                    return baseIcon;
            }
        }

        return null;
    }

    internal static string FormatCost(decimal cost)
    {
        if (cost >= decimal.MaxValue / 2) return "---";
        if (cost >= 1_000_000) return $"{cost / 1_000_000:F1}M";
        if (cost >= 1000) return $"{cost / 1000:F1}k";
        if (cost >= 1) return $"{cost:F0}";
        if (cost >= 0.01m) return $"{cost:F2}";
        return cost > 0 ? "<0.01" : "0";
    }

    private void LoadPreference()
    {
        try
        {
            using var db = _dbFactory.CreateDbContext();
            var setting = db.Settings.FirstOrDefault(s => s.Key == SettingKey);
            _divinePrimary = setting?.Value == "divine";
        }
        catch
        {
            _divinePrimary = false;
        }
    }

    private void SavePreference()
    {
        try
        {
            using var db = _dbFactory.CreateDbContext();
            var setting = db.Settings.FirstOrDefault(s => s.Key == SettingKey);
            var value = _divinePrimary ? "divine" : "chaos";

            if (setting is not null)
            {
                setting.Value = value;
            }
            else
            {
                db.Settings.Add(new SettingEntity { Key = SettingKey, Value = value });
            }

            db.SaveChanges();
        }
        catch
        {
        }
    }
}
