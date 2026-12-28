using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Protected operations whose permission must be established by the owning service.</summary>
public enum PromotionClaimOperation { Reserve = 1, Commit, Release, Expire, Reconcile, Report }

/// <summary>Request-local evidence from the authenticated owner, never a transport DTO.
/// A verifier must bind every requested identifier and the current commerce namespace.</summary>
public sealed record PromotionClaimAuthorization(PromotionClaimOperation Operation,
    CommerceContext Commerce, Guid? StoreId, Guid OperationId, Guid CheckoutId, Guid ClaimId,
    Guid? CartId, Guid OrderIntentId, Guid? OrderId, Guid? OrderEventId,
    Guid? ActorUserId, string ServicePrincipalReference, string AuthorityReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil)
{
    public override string ToString() => nameof(PromotionClaimAuthorization);
}

/// <summary>Economic authorization seam. Must reject unknown proof, caller, identifiers and scope.
/// No production implementation can be registered before the owner exposes a service capability.</summary>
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
