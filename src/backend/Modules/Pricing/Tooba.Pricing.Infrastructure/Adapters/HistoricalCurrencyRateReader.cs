using Microsoft.Extensions.Options;
using Tooba.Pricing.Contracts.Dtos;
using Tooba.Pricing.Contracts.Ports;

namespace Tooba.Pricing.Infrastructure.Adapters;

/// <summary>Immutable configured historical rate reference. No runtime conversion guesses or network access.</summary>
public sealed class HistoricalCurrencyRateReader : IHistoricalCurrencyRateReader
{
    private sealed record Entry(Guid Id, long Version, string From, string To, decimal Rate,
        DateTimeOffset Start, DateTimeOffset? End);
    private readonly ILookup<(string From, string To), Entry> _rates;

    /// <summary>Validates and freezes active historical intervals supplied by the pricing owner.</summary>
    public HistoricalCurrencyRateReader(IOptions<PricingCurrenciesOptions> options)
    {
        var active = (options.Value.HistoricalRates ?? []).Where(x => x.Active).ToArray();
        if (active.Any(x => x.RateId == Guid.Empty || x.Version <= 0 || x.Rate <= 0
            || !IsCurrency(x.SourceCurrency) || !IsCurrency(x.TargetCurrency) || x.SourceCurrency == x.TargetCurrency
            || x.ValidFrom == default || x.ValidTo is { } end && end <= x.ValidFrom)
            || active.Select(x => (x.RateId, x.Version)).Distinct().Count() != active.Length)
            throw new InvalidOperationException("Pricing:HistoricalRates contains an invalid or duplicate active version.");
        var rows = active.Select(x => new Entry(x.RateId, x.Version, x.SourceCurrency, x.TargetCurrency,
            x.Rate, x.ValidFrom.ToUniversalTime(), x.ValidTo?.ToUniversalTime())).ToArray();
        _rates = rows.ToLookup(x => (x.From, x.To));
        foreach (var group in _rates)
        {
            Entry? previous = null;
            foreach (var row in group.OrderBy(x => x.Start))
            {
                if (previous is not null && (previous.End is null || row.Start < previous.End))
                    throw new InvalidOperationException("Pricing:HistoricalRates contains overlapping active intervals.");
                previous = row;
            }
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>> ResolveHistoricalRatesBatchAsync(
        IReadOnlyCollection<HistoricalCurrencyRateKey> keys, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (keys.Count > 200 || keys.Distinct().Count() != keys.Count
            || keys.Any(x => x is null || !IsCurrency(x.SourceCurrency) || !IsCurrency(x.TargetCurrency)
                || x.SourceCurrency == x.TargetCurrency))
            throw new ArgumentException("Invalid historical directional rate batch.", nameof(keys));
        var output = new Dictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>();
        foreach (var key in keys)
        {
            var match = _rates[(key.SourceCurrency, key.TargetCurrency)]
                .SingleOrDefault(x => x.Start <= key.At && (x.End is null || key.At < x.End));
            if (match is not null)
                output.Add(key, new(key, match.Id, match.Version, match.Rate, match.Start, match.End));
        }
        return Task.FromResult<IReadOnlyDictionary<HistoricalCurrencyRateKey, HistoricalCurrencyRateQuote>>(output);
    }

    private static bool IsCurrency(string? value) => value is not null && CurrencyCode.TryParse(value, out var code, out _)
        && code.Value == value;
}
