using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Pricing.Contracts.Ports;

/// <summary>One explicitly authored price for an exact immutable bundle composition. No component price derivation.</summary>
public sealed record AuthorBundleBasePrice(Guid OperationId, Guid ActorUserId, BundleRevisionKey Key,
    Guid SellerPartyId, string Market, SalesChannel Channel, string Currency, decimal Amount,
    DateTimeOffset ValidFrom, DateTimeOffset? ValidTo);

/// <summary>Retires one authored price within the already-authorized seller and commercial context.</summary>
public sealed record RetireBundleBasePrice(Guid PriceId, Guid ActorUserId, Guid SellerPartyId,
    string Market, SalesChannel Channel);

/// <summary>Exact immutable authored price read in an already-authorized seller and commerce context.</summary>
public sealed record AuthoredBundlePriceRead(Guid PriceId, Guid SellerPartyId, string Market, SalesChannel Channel);

/// <summary>Pricing-owned exact bundle price, independently authored in major currency units.</summary>
public sealed record BundleBasePriceQuote(Guid PriceId, BundleRevisionKey Key, Guid SellerPartyId,
    string Market, SalesChannel Channel, string Currency, int CurrencyScale, decimal Amount,
    string CompositionFingerprint, DateTimeOffset ValidFrom, DateTimeOffset? ValidTo,
    DateTimeOffset? RetiredAt);

/// <summary>Expected exact owner composition; supplied only by an authorized owning use case.</summary>
public sealed record BundlePriceTarget(BundleRevisionKey Key, Guid SellerPartyId, string CompositionFingerprint);

/// <summary>Bounded effective price read for exact bundle revisions in one market/channel/currency/instant.</summary>
public sealed record BundlePriceResolution(IReadOnlyCollection<BundlePriceTarget> Targets,
    string Market, SalesChannel Channel, string Currency, DateTimeOffset At);

/// <summary>Internal Pricing write boundary; callers must bind the actor and seller from authorization, not body values.</summary>
public interface IBundlePriceDirectory
{
    /// <summary>Authors an active base price, idempotent by operation id; overlapping active intervals are rejected.</summary>
    Task<BundleBasePriceQuote> AuthorAsync(AuthorBundleBasePrice request, CancellationToken token);
    /// <summary>Retires an exact authored price without changing its authored amount or composition.</summary>
    Task<BundleBasePriceQuote> RetireAsync(RetireBundleBasePrice request, CancellationToken token);
}

/// <summary>Internal Pricing read boundary. Missing, ambiguous or stale composition quotes are omitted.</summary>
public interface IBundlePriceLookupGateway
{
    /// <summary>
    /// Reads one original authored price in the authorized context, including scheduled or retired rows.
    /// Returns null for missing/out-of-scope identities. This is not an effective price or sale authorization.
    /// </summary>
    Task<BundleBasePriceQuote?> ReadAuthoredBundlePriceAsync(AuthoredBundlePriceRead request, CancellationToken token) =>
        Task.FromResult<BundleBasePriceQuote?>(null);

    /// <summary>Reads at most sixty exact typed bundle targets; invalid requests return no quotes.</summary>
    Task<IReadOnlyDictionary<BundleRevisionKey, BundleBasePriceQuote>> ResolveBundlePricesBatchAsync(
        BundlePriceResolution request, CancellationToken token);
}
