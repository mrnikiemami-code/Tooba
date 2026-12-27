using Microsoft.Extensions.Options;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Infrastructure.Adapters;
using Xunit;

namespace Tooba.Pricing.Tests.Infrastructure;

public sealed class HistoricalCurrencyRateReaderTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch.AddDays(1);
    private static PricingHistoricalRateEntry Entry(DateTimeOffset from, DateTimeOffset? to, decimal rate, long version) =>
        new() { RateId = Guid.NewGuid(), Version = version, SourceCurrency = "USD", TargetCurrency = "IRR",
            Rate = rate, ValidFrom = from, ValidTo = to };

    [Fact]
    public async Task Rate_is_directional_effective_at_payment_time_and_versioned_without_fallback()
    {
        var first = Entry(Start, Start.AddDays(1), 10, 1);
        var second = Entry(Start.AddDays(1), null, 12, 2);
        var reader = new HistoricalCurrencyRateReader(Options.Create(new PricingCurrenciesOptions { HistoricalRates = [first, second] }));
        HistoricalCurrencyRateKey old = new("USD", "IRR", Start);
        HistoricalCurrencyRateKey newer = new("USD", "IRR", Start.AddDays(1));
        var results = await reader.ResolveHistoricalRatesBatchAsync(
            [old, newer, new("IRR", "USD", Start), new("USD", "IRR", Start.AddTicks(-1))], default);
        Assert.Equal(2, results.Count);
        Assert.Equal(first.RateId, results[old].RateId);
        Assert.Equal(10m, results[old].Rate);
        Assert.Equal(2L, results[newer].Version);
        Assert.Equal(12m, results[newer].Rate);
        Assert.Throws<InvalidOperationException>(() => new HistoricalCurrencyRateReader(
            Options.Create(new PricingCurrenciesOptions { HistoricalRates = [first, Entry(Start, null, 20, 2)] })));
        first.Active = false;
        var inactive = new HistoricalCurrencyRateReader(Options.Create(new PricingCurrenciesOptions { HistoricalRates = [first] }));
        Assert.Empty(await inactive.ResolveHistoricalRatesBatchAsync([old], default));
    }
}
