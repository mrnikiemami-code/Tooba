namespace Tooba.Pricing.Contracts.Ports;

/// <summary>Directional conversion of one unit of the source currency at the historical paid instant.</summary>
public sealed record HistoricalCurrencyRateKey(string SourceCurrency, string TargetCurrency, DateTimeOffset At);
/// <summary>Authoritatively configured rate and its actual immutable identity/version and effective interval.</summary>
public sealed record HistoricalCurrencyRateQuote(HistoricalCurrencyRateKey Key, Guid RateId, long Version,
    decimal Rate, DateTimeOffset ValidFrom, DateTimeOffset? ValidTo);
/// <summary>Pricing-owned read-only historical rates. No live rate, reciprocal, or implicit fallback.</summary>
public interface IHistoricalCurrencyRateReader
{
    /// <summary>Resolves up to 200 distinct directional keys; missing or ambiguous rates are omitted.</summary>
    Task<IReadOnlyDictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>> ResolveHistoricalRatesBatchAsync(
        IReadOnlyCollection<HistoricalCurrencyRateKey> keys, CancellationToken token);
}
