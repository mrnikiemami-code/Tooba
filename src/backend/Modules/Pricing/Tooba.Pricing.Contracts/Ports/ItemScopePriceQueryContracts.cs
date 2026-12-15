#pragma warning disable CS1591
namespace Tooba.Pricing.Contracts.Ports;

/// <summary>Trusted context and optional amount predicate for active base Prices.</summary>
public sealed record PriceItemScopeFilter(
    string Market,
    string Channel,
    string Currency,
    DateTimeOffset At,
    decimal? MinInclusive = null,
    decimal? MaxInclusive = null,
    decimal? StrictlyAbove = null,
    decimal? StrictlyBelow = null,
    decimal? ExcludeExact = null);

public sealed record PriceItemScopeValue(Guid OfferId, decimal Amount, string Currency);

/// <summary>Pricing-owned bounded read port; reads only the Pricing schema.</summary>
public interface IPriceItemScopeQueryGateway
{
    Task<IReadOnlyList<Guid>> ListEligibleOfferIdsAsync(PriceItemScopeFilter filter, CancellationToken token);
    Task<IReadOnlyDictionary<Guid, PriceItemScopeValue>> GetEligiblePricesAsync(IReadOnlyCollection<Guid> offerIds, PriceItemScopeFilter filter, CancellationToken token);
}
