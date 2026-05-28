namespace Sift.Core.Interfaces;

public interface IScannerSettingsProvider
{
    string League { get; }
    bool AutoScan { get; }
    int StatThreshold { get; }
    bool WeightedResistances { get; }
    bool WeightedAttributes { get; }
    bool InstantBuyout { get; }
    bool MatchRarity { get; }
    bool MatchBaseType { get; }
    bool AutoLowerThreshold { get; }
    int AlertChaos { get; }
    int AlertExalted { get; }
    int AlertDivine { get; }
    int AlertAnnul { get; }
    HashSet<string> ExcludedStatIds { get; }
    Task LoadAsync();
}
