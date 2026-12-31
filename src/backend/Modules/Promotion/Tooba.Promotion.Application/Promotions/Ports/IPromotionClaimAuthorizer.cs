using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Protected operations whose permission must be established by the owning service.</summary>
public enum PromotionClaimOperation { Reserve = 1, Commit, Release, Expire, Reconcile, Report }

/// <summary>Exact buyer and canonical intent independently established by the reserve owner.
/// The digest must originate from the accepted owner intent, not be computed over an unverified
/// caller request merely to satisfy the receipt comparison.</summary>
public sealed record PromotionReserveAuthorizationBinding(Guid? CustomerId, string IntentHash,
    string PolicyFingerprint, string PlanId, long Generation, string Currency, int CurrencyScale,
    DateTimeOffset AcceptedFrom, DateTimeOffset AcceptedUntil, bool ReplayOnly = false, string? AcceptanceReference = null)
{
    public override string ToString() => nameof(PromotionReserveAuthorizationBinding);
}

/// <summary>Separate verified final-order, cancellation or expiry-barrier evidence.
/// The lifecycle owner binds the full canonical terminal intent, original buyer and version.
/// A non-empty barrier reference represents explicit approved expiry authority, never time alone.
/// ReplayOnly permits recovery of a finalized exact receipt, not a new transition.</summary>
public sealed record PromotionTerminalAuthorizationBinding(Guid CustomerId, string IntentHash,
    long ExpectedClaimVersion, PromotionClaimReleaseReason ReleaseReason, string LifecycleReference,
    string? ExpiryBarrierReference = null, bool ReplayOnly = false, DateTimeOffset? ExpectedClaimExpiresAt = null)
{
    public override string ToString() => nameof(PromotionTerminalAuthorizationBinding);
}

/// <summary>Request-local evidence from the authenticated owner, never a transport DTO.
/// A verifier must bind every requested identifier and the current commerce namespace.</summary>
public sealed record PromotionClaimAuthorization(PromotionClaimOperation Operation,
    CommerceContext Commerce, Guid? StoreId, Guid OperationId, Guid CheckoutId, Guid ClaimId,
    Guid? CartId, Guid OrderIntentId, Guid? OrderId, Guid? OrderEventId,
    Guid? ActorUserId, string ServicePrincipalReference, string AuthorityReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, PromotionReserveAuthorizationBinding? ReserveBinding = null,
    PromotionTerminalAuthorizationBinding? TerminalBinding = null)
{
    public override string ToString() => nameof(PromotionClaimAuthorization);
}

/// <summary>Economic authorization seam. Must reject unknown proof, caller, identifiers and scope.
/// Reserve requires a non-null independently established buyer/intent binding; legacy ownership alone is not evidence.
/// The reserve implementation reads the Order-owned durable intent; terminal authority remains separate.</summary>
public interface IPromotionClaimAuthorizer
{
    Task<PromotionClaimAuthorization> RequireReserveAsync(ReservePromotionClaimRequest request, CancellationToken token);
    Task<PromotionClaimAuthorization> RequireCommitAsync(CommitPromotionClaimRequest request, CancellationToken token);
    Task<PromotionClaimAuthorization> RequireReleaseAsync(ReleasePromotionClaimRequest request, CancellationToken token);
}

/// <summary>One prerequisite for claim recovery: current actor owns the specified Order checkout
/// and the exact CartId. This does not authorize any economic command or claim lookup on its own.</summary>
public interface IPromotionCheckoutOwnershipReader
{
    Task RequireOwnedAsync(Guid checkoutId, Guid cartId, string? guestSecret, CancellationToken token);
}
