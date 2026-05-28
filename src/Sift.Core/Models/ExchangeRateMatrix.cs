namespace Sift.Core.Models;

public class ExchangeRateMatrix
{
    private readonly Dictionary<(string Have, string Want), List<ExchangeRate>> _rates = new();
    private readonly HashSet<string> _currencies = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<ExchangeRate> AllRates =>
        _rates.Values.SelectMany(r => r).ToList();

    public IReadOnlySet<string> Currencies => _currencies;

    public void Add(ExchangeRate rate)
    {
        var key = (rate.Have, rate.Want);
        if (!_rates.TryGetValue(key, out var list))
        {
            list = [];
            _rates[key] = list;
        }

        list.Add(rate);
        _currencies.Add(rate.Have);
        _currencies.Add(rate.Want);
    }

    public ExchangeRate? GetRate(string have, string want)
    {
        if (!_rates.TryGetValue((have, want), out var list) || list.Count == 0)
            return null;

        return list.Count == 1
            ? list[0]
            : list.OrderByDescending(r => r.Volume ?? 0)
                  .ThenByDescending(r => r.Timestamp)
                  .First();
    }

    public ExchangeRate? GetRate(string have, string want, string source)
    {
        if (!_rates.TryGetValue((have, want), out var list))
            return null;

        return list.FirstOrDefault(r =>
            r.Source.Equals(source, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<ExchangeRate> GetAllRates(string have, string want)
    {
        return _rates.TryGetValue((have, want), out var list)
            ? list
            : [];
    }

    public IReadOnlyList<(string Have, string Want)> GetAllPairs() =>
        _rates.Keys.ToList();
}
