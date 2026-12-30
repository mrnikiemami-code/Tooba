namespace Tooba.Order.Contracts.Storefront;

/// <summary>Lifecycle evidence is independent of reserve acceptance and cannot be inferred
/// from an Order ID, an expired timestamp or a caller-provided event ID.</summary>
public enum OrderPromotionTerminalOperation { Commit = 1, Release, Expire }
public enum OrderPromotionTerminalReason { Unspecified = 0, CheckoutCancelled, OrderRejected, Compensation }

/// <summary>Operation + checkout are required, other identities are exact predicates when known.
/// An expiry lookup must use the deterministic operation for the scoped original claim version.</summary>
public sealed record OrderPromotionTerminalLookup(Guid OperationId, Guid CheckoutId, Guid? ClaimId,
    Guid? IntentId, Guid? CartId);

/// <summary>Independent, verified durable Order evidence, including an independently
/// approved, durable no-final-order/expiry barrier if applicable. Proof window is a fresh
/// technical authorization lease; historic finality must remain replayable. Not a transport DTO.</summary>
public sealed record OrderPromotionTerminalAuthority(OrderPromotionTerminalOperation Operation,
    OrderPromotionIntentScope Scope, Guid OperationId, Guid ClaimId, Guid CheckoutId, Guid IntentId,
    Guid CartId, Guid ActorUserId, Guid CustomerId, long ExpectedClaimVersion, DateTimeOffset ClaimExpiresAt,
    Guid? OrderId, Guid? OrderEventId, OrderPromotionTerminalReason Reason, string LifecycleReference,
    string? ExpiryBarrierReference, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, bool ReplayOnly)
{
    public override string ToString() => nameof(OrderPromotionTerminalAuthority);
}

/// <summary>Order-owned durable finalization/cancellation/expiry-barrier producer (S14-11/S15).
/// Must authenticate the invoking owner/worker or interactive checkout actor independently,
/// read its primary, bind original buyer/store and exact operation, and prove terminal Order
/// state. Never echo key IDs as evidence; never infer permission from silence, time or a failed
/// dependency. For Expire, durably prevent a competing future finalization before granting
/// the barrier. No fallback authorization is allowed.</summary>
public interface IOrderPromotionTerminalAuthorityReader
{
    Task<OrderPromotionTerminalAuthority?> ReadAsync(OrderPromotionTerminalLookup key, CancellationToken token);
}

/// <summary>Explicit short-lived in-process service authority for exactly one primary-scanned
/// claim and operation. Authentication absence alone is not a worker capability.
/// Only the trusted scoped reaper may produce this; Order independently proves finality.</summary>
public sealed record OrderPromotionExpiryWorkerProof(OrderPromotionIntentScope Scope, OrderPromotionTerminalLookup Lookup,
    Guid ActorUserId, Guid CustomerId, DateTimeOffset ClaimExpiresAt, long ClaimVersion);

public interface IOrderPromotionExpiryWorkerAuthority
{
    OrderPromotionExpiryWorkerProof? Read(OrderPromotionTerminalLookup lookup);
}
