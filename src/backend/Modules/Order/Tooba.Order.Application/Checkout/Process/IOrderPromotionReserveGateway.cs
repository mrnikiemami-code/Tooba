using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Application.Checkout.Process;

/// <summary>Server-owned scenario identifiers and an explicit acceptance of a previously displayed prepared plan.
/// Input itself confers no authority; the gateway must revalidate through the actual Promotion engine.</summary>
public sealed record AcceptOrderPromotionIntent(OrderPromotionReserveLookup Key, int CartVersion,
    int IntentSchemaVersion, string AcceptedPlanFingerprint, long PolicyVersion, OrderPromotionAcceptedMaterial Material)
{
    public override string ToString() => nameof(AcceptOrderPromotionIntent);
}

/// <summary>Exact independently verified plan returned by the owning Promotion/checkout facts pipeline.</summary>
public sealed record OrderVerifiedPromotionPlan(OrderPromotionReserveLookup Key, int CartVersion,
    int IntentSchemaVersion, Guid ActorUserId, Guid CustomerId, string PlanFingerprint, long PolicyVersion,
    OrderPromotionAcceptedMaterial Material)
{
    public override string ToString() => nameof(OrderVerifiedPromotionPlan);
}

/// <summary>Semantic projection of the exact finalized Promotion receipt; not an order price quote.</summary>
public sealed record OrderPromotionReserveReceipt(Guid OperationId, Guid ClaimId, Guid? CheckoutId,
    long? ClaimVersion, DateTimeOffset? ExpiresAt, Guid? EventId, string? RejectionCode)
{
    public override string ToString() => nameof(OrderPromotionReserveReceipt);
}

public enum OrderPromotionReserveOutcome { Unavailable, Accepted, Reserved, Rejected, UnknownOutcome, CompensationPending }

public sealed record OrderPromotionReserveResult(OrderPromotionReserveOutcome Outcome, OrderPromotionReserveReceipt? Receipt = null)
{
    public override string ToString() => nameof(OrderPromotionReserveResult);
}

/// <summary>Owner-internal adapter to Promotion contracts only; no fake plan/receipt or public endpoint.</summary>
public interface IOrderPromotionReserveGateway
{
    Task<OrderVerifiedPromotionPlan?> VerifyAcceptedAsync(AcceptOrderPromotionIntent input, CancellationToken token);
    Task<OrderPromotionReserveResult> ReserveAsync(OrderPromotionReserveAuthority authority, CancellationToken token);
}
