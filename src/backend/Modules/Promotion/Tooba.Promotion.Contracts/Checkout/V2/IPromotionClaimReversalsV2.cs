namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Independently owned source of a consumed-claim reversal occurrence.
/// These are not claim lifecycle release reasons.</summary>
public enum PromotionClaimReversalSource
{
    /// <summary>Unknown or unsupported owner; deny.</summary>
    Unknown = 0,
    /// <summary>Returns owner, from an exact committed return occurrence.</summary>
    Return = 1,
    /// <summary>Order owner, from an exact committed cancellation occurrence.</summary>
    OrderCancellation = 2
}

/// <summary>Identity-only locator for one reversal of a consumed claim. All IDs,
/// hashes and scope require independent owner verification; no caller-provided
/// amounts, credentials, actor, route approval or permission. The same source
/// occurrence must recover the same operation and immutable instruction.</summary>
public sealed record PromotionClaimReversalLookup(Guid CheckoutId, Guid ClaimId, Guid OrderIntentId,
    Guid ReserveOperationId, Guid ConsumedOperationId, string AcceptedPlanFingerprint,
    string ClaimAllocationFingerprint, string OrderSnapshotFingerprint,
    PromotionClaimReversalSource Source, Guid SourceOccurrenceId, Guid OperationId);

/// <summary>Extent of the actual independently approved original occurrence.
/// Full does not mean automatic full funding reversal or reopening the claim.</summary>
public enum PromotionClaimReversalExtent
{
    /// <summary>Not established; deny.</summary>
    Unknown = 0,
    /// <summary>Exact approved partial occurrence.</summary>
    Partial = 1,
    /// <summary>Exact approved full occurrence.</summary>
    Full = 2
}

/// <summary>Payment evidence for the exact occurrence, separate from promotion cost.
/// Missing/uncertain payment outcome must never be treated as no refund required.</summary>
public enum PromotionClaimReversalPaymentKind
{
    /// <summary>Missing, unknown or indeterminate; deny.</summary>
    Unknown = 0,
    /// <summary>Actual successful H4 refund for this exact original source occurrence.</summary>
    VerifiedRefund = 1,
    /// <summary>Explicitly authorized economic-only reversal with no buyer refund.
/// Requires independent applicable owner evidence and approved policy, not zero inferred from missing payment.</summary>
    ApprovedNoBuyerRefund = 2
}

/// <summary>Actual owner evidence locator. For VerifiedRefund, payment, exact refund
/// operation and original successful attempt are required and verified against
/// Payment owner facts. For ApprovedNoBuyerRefund, the reason, proof and policy
/// must be independently established; unknown provider outcome is never this kind.
/// RefundMinor concerns only buyer money; it does not cap or define gift/funder cost.</summary>
public sealed record PromotionClaimReversalPaymentEvidence(PromotionClaimReversalPaymentKind Kind,
    Guid? PaymentId, Guid? RefundOperationId, Guid? RefundAttemptId,
    string EvidenceReference, string EvidenceFingerprint, long RefundMinor);

/// <summary>Independent named source reader for the exact committed Returns or Order
/// instruction. Promotion resolves exactly one applicable owner and independently
/// verifies current actor/service and scope, actual historical H1/H2, consumed receipt,
/// Payment H4 facts and original/current applicable reversal authority. No approval is
/// created by an ID, HTTP success, a receipt alone, or construction of this record.</summary>
public interface IPromotionClaimReversalAuthorityV2
{
    /// <summary>Named owning source represented by this reader.</summary>
    PromotionClaimReversalSource Source { get; }

    /// <summary>Reads the actual immutable approved source instruction, or null to deny.</summary>
    Task<PromotionClaimReversalInstruction?> ReadApprovedAsync(PromotionClaimReversalLookup lookup,
        CancellationToken token);
}

/// <summary>Exact approved occurrence from an independently verified owner.
/// Original H1/H2 fingerprints, the original consumed receipt and actual H4 evidence
/// must be verified by Promotion before a local atomic write. Source policy is not
/// sufficient to grant Promotion capacity/coupon/budget movement; D04 is independently
/// evaluated. All amounts are integer minor units in the exact original currency.
/// Award and original share vectors reconcile per award and attributed seller;
/// no rerounding from current BPS, prices or policies.</summary>
public sealed record PromotionClaimReversalInstruction(int SchemaVersion, PromotionClaimReversalLookup Lookup,
    Guid CampaignId, Guid RevisionId, string TermsFingerprint, string SourceInstructionFingerprint,
    string SourceAuthorityReference, string SourcePolicyReference, string SourcePolicyVersion,
    PromotionClaimReversalExtent Extent, string Currency, int CurrencyScale,
    PromotionClaimReversalPaymentEvidence PaymentEvidence,
    IReadOnlyList<PromotionClaimAwardPortionReversal> AwardPortions,
    IReadOnlyList<PromotionClaimFundingShareReversal> FundingShares);

/// <summary>Exact original H1 award/portion and persisted H2 slice identity.
/// Quantity interval, when applicable, uses the native frozen scale and original
/// offset and must be within that persisted slice. A nullable triple is permitted
/// only for a verified money-only source allocation. ReversalMinor is actual campaign
/// cost attribution, not buyer refund money. No guess of gift/component quantity,
/// shipping share or current catalog membership is allowed.</summary>
public sealed record PromotionClaimAwardPortionReversal(int AwardOrdinal, int SourcePortionOrdinal,
    Guid OrderAwardSliceId, Guid BenefitId, Guid SellerOrderId, Guid AttributedSellerId,
    PromotionClaimAllocationDimension Dimension, Guid? OrderLineId, Guid? OrderShippingGroupId,
    Guid? BundleComponentId, Guid? GiftRowId, int? QuantityScale, long? OffsetScaled, long? QuantityScaled,
    long ReversalMinor, string OriginalAwardSnapshotHash);

/// <summary>Exact positive original H1 funding row to reverse. ShareOrdinal is the
/// persisted row identity, not the authored AllocationId. The historical frozen
/// reversal route must be the original row's route and is not itself a new approval.
/// Amounts may differ across partial occurrences; the cumulative amount is limited
/// by the original verified row. Allocation rounding is never duplicated across sellers.</summary>
public sealed record PromotionClaimFundingShareReversal(int AwardOrdinal, int ShareOrdinal, Guid PlanId,
    Guid AllocationId, Guid SellerOrderId, Guid AttributedSellerId, string PartyType, Guid? ProviderPartyId,
    long ReversalMinor, string OriginalShareSnapshotHash, PromotionClaimReversalRoute OriginalRoute);

/// <summary>Durable local reversal operation outcome, distinct from claim state.</summary>
public enum PromotionClaimReversalState
{
    /// <summary>Unavailable/ambiguous/not authorized; never evidence of no effect.</summary>
    Unknown = 0,
    /// <summary>Exact immutable reversal occurrence was atomically recorded.</summary>
    Applied = 1,
    /// <summary>Definitive original operation rejection; no reversal effect.</summary>
    Rejected = 2,
    /// <summary>Same owner occurrence or operation with different immutable material.</summary>
    Conflict = 3
}

/// <summary>Receipt for one original local occurrence, read/replayed unchanged.
/// Applied requires the original consumed receipt, source-instruction and original
/// historical snapshot identities, exact validated vectors, and separately authorized
/// Promotion policy evidence. A transaction also enforces cumulative original
/// quantity and money ceilings across occurrences and records the outbox event.
/// No successful receipt implies a refund, payout, claim reset or new reservation.
/// Claim remains historically Consumed; any D04 compensating movement is a distinct
/// append-only journal action for the original approved bucket/version.</summary>
public sealed record PromotionClaimReversalReceipt(int SchemaVersion, PromotionClaimReversalLookup Lookup,
    string SourceInstructionFingerprint, PromotionClaimReversalState State,
    Guid CampaignId, Guid RevisionId, string TermsFingerprint, PromotionClaimReceipt? OriginalConsumedReceipt,
    string Currency, int CurrencyScale, PromotionClaimReversalPaymentEvidence? PaymentEvidence,
    string? PromotionPolicyReference, string? PromotionPolicyVersion, string? PromotionPolicyFingerprint,
    Guid? ReversalEventId, string? ReceiptFingerprint, DateTimeOffset? AppliedAt,
    IReadOnlyList<PromotionClaimAwardPortionReversal> AwardPortions,
    IReadOnlyList<PromotionClaimFundingShareReversal> FundingShares);

/// <summary>Promotion-owned append-only reversal command and exact receipt recovery.
/// It never calls ReleaseAsync for a consumed claim and never accepts client money.
/// The owner verifies the actual source and original receipt and enforces cumulative
/// remaining money/quantity in the same local transaction as the immutable occurrence/outbox.
/// Same occurrence/material recovers its receipt; conflicts/unknown do not authorize
/// another operation. Existing S14 claim terminal protocol remains distinct.</summary>
public interface IPromotionClaimReversalsV2
{
    /// <summary>Applies or recovers only the exact independently approved occurrence.</summary>
    Task<PromotionClaimReversalReceipt?> ExecuteAsync(PromotionClaimReversalLookup lookup, CancellationToken token);

    /// <summary>Read-only recovery of that exact authorized occurrence, with no side effect.</summary>
    Task<PromotionClaimReversalReceipt?> ReadAsync(PromotionClaimReversalLookup lookup, CancellationToken token);
}
