using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

// Order-owned, checkout-wide decision. Never a transport input or payment-status projection.
internal sealed record OrderPromotionPostCheckoutMaterial(OrderPromotionTerminalOperation Operation,
    OrderPromotionTerminalReason Reason, string AcceptedFingerprint, string SellerSetFingerprint);

internal sealed record OrderPromotionPostCheckoutReceipt(Guid OperationId, Guid ClaimId, Guid CheckoutId,
    long ClaimVersion, DateTimeOffset ExpiresAt, Guid EventId, string Status, string? RejectionCode = null);

internal sealed record OrderPromotionPostCheckoutCompensation(Guid EventId, DateTimeOffset At, string OwnerProofReference);

// Internal owner-supplied, previously verified evidence. The real S16 compensation owner must
// allocate this exact durable event and verify both references; no status/clock inference.
internal sealed record OrderPromotionPostCheckoutCompensationProof(Guid CompensationEventId,
    Guid OriginalOperationId, Guid OriginalDecisionEventId, string AcceptedFingerprint,
    string SellerSetFingerprint, string CompensationReference, string NoFinalityReference)
{
    public override string ToString() => nameof(OrderPromotionPostCheckoutCompensationProof);
}

internal sealed record OrderPromotionPostCheckoutFact(OrderPromotionReserveLookup Key, OrderPromotionIntentScope Scope,
    Guid ActorUserId, Guid CustomerId, Guid OperationId, Guid EventId, Guid? OrderId,
    DateTimeOffset DecidedAt, DateTimeOffset ClaimExpiresAt, OrderPromotionPostCheckoutMaterial Material,
    OrderPromotionPostCheckoutReceipt? Receipt = null, OrderPromotionPostCheckoutCompensation? Compensation = null)
{
    internal string ExpectedStatus => Material.Operation == OrderPromotionTerminalOperation.Commit ? "Consumed" : "Released";

    internal bool Matches(OrderPromotionPostCheckoutReceipt? receipt) => receipt is not null
        && receipt.OperationId == OperationId && receipt.ClaimId == Key.ClaimId && receipt.CheckoutId == Key.CheckoutId
        && receipt.ClaimVersion == 2 && receipt.EventId != Guid.Empty && receipt.ExpiresAt == ClaimExpiresAt
        && (receipt.Status == ExpectedStatus && receipt.RejectionCode is null
            || Material.Operation == OrderPromotionTerminalOperation.Commit && Compensation is not null
                && receipt.Status == "Expired" && receipt.RejectionCode == PromotionErrorCodes.CheckoutV2Stale);

    // An original consumed receipt recovered after compensation requires S16 reversal,
    // never renewed finality. A stale/Expired receipt is always a rejected Order outcome.
    internal bool CanConfirmOrder => Material.Operation == OrderPromotionTerminalOperation.Commit
        && Compensation is null && Receipt is { Status: "Consumed", RejectionCode: null } && Matches(Receipt);

    public override string ToString() => nameof(OrderPromotionPostCheckoutFact);
}

internal static class OrderPromotionPostCheckoutEvidence
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, PropertyNameCaseInsensitive = false
    };

    // Technical bound, above the 1,000-seller scale target; reject instead of silently truncating.
    internal const int MaximumOrders = 4096;

    internal static string? SellerFingerprint(IReadOnlyCollection<Guid>? ids)
    {
        if (ids is null || ids.Count is < 1 or > MaximumOrders) return null;
        var copy = ids.ToArray();
        if (copy.Length != ids.Count || copy.Any(x => x == Guid.Empty) || copy.Distinct().Count() != copy.Length) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(
            string.Join("", copy.OrderBy(x => x).Select(x => x.ToString("N"))))));
    }

    internal static bool ValidDecision(OrderPromotionTerminalOperation operation, OrderPromotionTerminalReason reason, Guid? orderId) =>
        orderId != Guid.Empty && (operation == OrderPromotionTerminalOperation.Commit && reason == OrderPromotionTerminalReason.Unspecified
            && orderId.HasValue || operation == OrderPromotionTerminalOperation.Release
            && reason is (OrderPromotionTerminalReason.CheckoutCancelled or OrderPromotionTerminalReason.OrderRejected or OrderPromotionTerminalReason.Compensation)
            && (reason != OrderPromotionTerminalReason.Compensation || orderId.HasValue));

    internal static string Encode<T>(T value) => JsonSerializer.Serialize(value, Json);

    // Bind the independently verified references to the exact prior immutable decision.
    // The bounded digest is retained, not raw external economic references; the owner event
    // remains the auditable lookup identity. Never create a proof in this module.
    internal static string? BindCompensation(OrderPromotionPostCheckoutFact decision,
        OrderPromotionPostCheckoutCompensationProof? proof)
    {
        if (decision.Material.Operation != OrderPromotionTerminalOperation.Commit || proof is null
            || proof.CompensationEventId == Guid.Empty || proof.CompensationEventId == decision.EventId
            || proof.CompensationEventId == decision.OperationId || proof.CompensationEventId == decision.Key.OperationId
            || proof.OriginalOperationId != decision.OperationId || proof.OriginalDecisionEventId != decision.EventId
            || proof.AcceptedFingerprint != decision.Material.AcceptedFingerprint || proof.SellerSetFingerprint != decision.Material.SellerSetFingerprint
            || !ValidReference(proof.CompensationReference) || !ValidReference(proof.NoFinalityReference)) return null;
        return "owner-compensation-v1:" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(proof, Json)));
    }

    private static bool ValidReference(string? value) => value is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(value);

    internal static OrderPromotionPostCheckoutFact? Read(AcceptedPromotionIntent row)
    {
        if (row.Status != "Reserved" || row.PromotionLifecycleFencedAt is null
            || row.PromotionCheckoutCreatedAt is not DateTimeOffset created || row.PromotionExpiryBarrierAt is not null
            || row.PromotionCancelledAt is not null || row.PromotionPostCheckoutOperationId is not Guid operation
            || operation == Guid.Empty || operation == row.OperationId || row.PromotionPostCheckoutEventId is not Guid evt
            || evt == Guid.Empty || row.PromotionPostCheckoutAt is not DateTimeOffset at || at < created
            || row.PromotionPostCheckoutDecisionJson is not { Length: > 0 and <= 4096 } json
            || AcceptedPromotionIntentMaterialCodec.Decode(row) is not { } material
            || AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(row, material)
                is not { ClaimVersion: 1, ExpiresAt: DateTimeOffset expiry }) return null;
        try
        {
            var decision = JsonSerializer.Deserialize<OrderPromotionPostCheckoutMaterial>(json, Json);
            if (decision is null || !ValidDecision(decision.Operation, decision.Reason, row.PromotionPostCheckoutOrderId)
                || decision.Operation == OrderPromotionTerminalOperation.Commit && at >= expiry
                || decision.AcceptedFingerprint != row.AcceptedPlanFingerprint
                || decision.SellerSetFingerprint is not { Length: 64 } hash || hash.Any(c => !Uri.IsHexDigit(c) || char.IsLower(c))) return null;
            var fact = new OrderPromotionPostCheckoutFact(new(row.OperationId, row.IntentId, row.ClaimId, row.CheckoutId, row.CartId),
                material.Scope, row.ActorUserId, row.CustomerId, operation, evt, row.PromotionPostCheckoutOrderId, at, expiry, decision);
            if (row.PromotionPostCheckoutCompensationEventId is Guid compensationEvent)
            {
                if (decision.Operation != OrderPromotionTerminalOperation.Commit || compensationEvent == Guid.Empty
                    || compensationEvent == evt || row.PromotionPostCheckoutCompensatedAt is not DateTimeOffset compensatedAt
                    || compensatedAt < expiry || compensatedAt < at
                    || row.PromotionPostCheckoutCompensationReference is not { Length: > 0 and <= 256 } proof
                    || string.IsNullOrWhiteSpace(proof)) return null;
                fact = fact with { Compensation = new(compensationEvent, compensatedAt, proof) };
            }
            else if (row.PromotionPostCheckoutCompensatedAt is not null || row.PromotionPostCheckoutCompensationReference is not null)
                return null;
            if (row.PromotionPostCheckoutReceiptJson is null) return fact;
            if (row.PromotionPostCheckoutReceiptJson is not { Length: > 0 and <= 4096 } receiptJson) return null;
            var receipt = JsonSerializer.Deserialize<OrderPromotionPostCheckoutReceipt>(receiptJson, Json);
            return fact.Matches(receipt) ? fact with { Receipt = receipt } : null;
        }
        catch (JsonException) { return null; }
    }
}
