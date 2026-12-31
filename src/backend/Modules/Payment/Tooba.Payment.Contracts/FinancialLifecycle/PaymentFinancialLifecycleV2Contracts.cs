namespace Tooba.Payment.Contracts.FinancialLifecycle;

/// <summary>Exact lookup for actual V2 payment facts. Caller supplies identity only; not authorization or money.
/// PaymentId is null only when looking up the exact approved zero-payable owner proof.
/// Requested seller set is nonempty/unique/bounded and must be independently authorized; no partial results.</summary>
public sealed record PaymentV2FinancialLookup(Guid CheckoutId, Guid OperationId, Guid? PaymentId, Guid PaymentMethodId,
    string AcceptedSnapshotFingerprint, IReadOnlyList<Guid> SellerOrderIds, bool RequireWholeCheckout);

/// <summary>Payment-owner financial observation. Unknown/unavailable never establishes absence of money.</summary>
public enum PaymentV2FinancialState
{
    /// <summary>Unavailable, not authorized or ambiguous. No verified evidence or inferred no-finality.</summary>
    Unknown = 0,
    /// <summary>Durable initiated/in-progress operation, not a verified debit.</summary>
    Pending = 1,
    /// <summary>Provider outcome uncertain; recover the original operation, no second dispatch.</summary>
    Indeterminate = 2,
    /// <summary>Actual verified original paid owner fact; not final Order confirmation.</summary>
    VerifiedPaid = 3,
    /// <summary>Approved exact zero-payable receipt with no synthetic PaymentId or attempt.</summary>
    VerifiedZeroPayable = 4,
    /// <summary>Definitive verified no-debit for this operation, not a general cancellation authorization.</summary>
    VerifiedNoDebit = 5
}

/// <summary>H4 read-only Payment owner seam. Must authenticate scope and recover original operation, attempt,
/// method, complete authorized allocation set and actual receipt from primary. Do not reprice or refund here.
/// A payment event/status string or absence of a row cannot establish financial finality.</summary>
public interface IPaymentV2FinancialReader
{
    /// <summary>Reads only the exact requested payment/recovery identity and financial evidence.</summary>
    Task<PaymentV2FinancialSnapshot?> ReadAsync(PaymentV2FinancialLookup lookup, CancellationToken token);
}

/// <summary>Exact durable owner payment evidence and actual payment allocations. Monetary values are integral minor
/// units in the bound currency and scale. AcceptedSnapshotFingerprint identifies immutable Order H2 material.
/// Scoped seller responses contain only authorized allocations; checkout-wide success requires exact full membership.
/// Pending/indeterminate carry no verified paid or no-debit receipt; do not infer no-finality from expiry.</summary>
public sealed record PaymentV2FinancialSnapshot(int SchemaVersion, Guid CheckoutId, Guid OperationId, Guid? PaymentId, Guid? AttemptId,
    Guid PaymentMethodId, string AcceptedSnapshotFingerprint, string Currency, int CurrencyScale,
    PaymentV2FinancialState State, string? OwnerOutcomeReceiptReference, string? OutcomeFingerprint,
    IReadOnlyList<PaymentV2SellerAllocation> Sellers, PaymentV2NoFinalityEvidence? NoFinalityEvidence);

/// <summary>Original accepted payable and paid amount attributed to the exact seller and original destinations.
/// PaidMinor is null until verified actual paid/approved zero evidence. No assumption of zero from pending.</summary>
public sealed record PaymentV2SellerAllocation(Guid SellerOrderId, long PayableMinor, long? PaidMinor,
    IReadOnlyList<PaymentV2AllocationSlice> Slices);

/// <summary>Actual original Payment allocation ID and immutable Order destination IDs; no current price or fee lookup.
/// For each seller, allocations reconcile to its accepted and verified paid totals. A tax slice may also carry its
/// owning line, shipping group or other charge identity. Payment owns the precise persisted mapping.</summary>
public sealed record PaymentV2AllocationSlice(Guid AllocationId, Guid? OrderLineId, Guid? OrderShippingGroupId,
    Guid? OtherChargeId, Guid? TaxSliceId, long PayableMinor, long? PaidMinor,
    PaymentV2RefundBalance? RefundBalance);

/// <summary>Atomic owner balance on one original verified paid allocation, including outstanding uncertain requests.
/// SucceededMinor + ReservedOrIndeterminateMinor + RemainingMinor == original PaidMinor. No estimate from Returns.
/// Return/cancellation concurrency must share this same ceiling; an unknown refund keeps its reservation.</summary>
public sealed record PaymentV2RefundBalance(long SucceededMinor, long ReservedOrIndeterminateMinor, long RemainingMinor);

/// <summary>Independent exact compensation/no-debit proof. A successful refund alone is not no-finality;
/// Payment validates actual external outcome, outstanding attempts and original receipt before publishing this evidence.
/// Order must independently prove full seller/stock/finality barriers and consume evidence with the original operation.</summary>
public sealed record PaymentV2NoFinalityEvidence(Guid OperationId, string OwnerReceiptReference,
    string EvidenceFingerprint, DateTimeOffset VerifiedAt);

/// <summary>Distinct owning source of an approved refund occurrence; default denies.</summary>
public enum PaymentV2RefundSource
{
    /// <summary>Unknown source.</summary>
    Unknown = 0,
    /// <summary>Returns owner confirmed refund instruction for an exact occurrence.</summary>
    Return = 1,
    /// <summary>Order owner approved cancellation/compensation occurrence.</summary>
    OrderCancellation = 2
}

/// <summary>Exact immutable refund operation locator. These IDs are not authority; no money, gateway, or actor
/// comes from the caller. A changed occurrence/material conflicts, a retry reuses this same operation.</summary>
public sealed record PaymentV2RefundLookup(Guid CheckoutId, Guid PaymentId, PaymentV2RefundSource Source,
    Guid SourceOccurrenceId, Guid OperationId, string AcceptedSnapshotFingerprint);

/// <summary>Owner-internal refund authority read seam. Each named source must be independently authenticated;
/// resolve exactly one applicable owner reader. Read actual committed occurrence/instruction, not caller DTOs.
/// No authorization from matching IDs, request amount, browser action or receipt alone.</summary>
public interface IPaymentV2RefundAuthorityReader
{
    /// <summary>The owner source supported by this independently registered reader.</summary>
    PaymentV2RefundSource Source { get; }

    /// <summary>Returns immutable approved instruction for this exact operation or null to deny.</summary>
    Task<PaymentV2RefundInstruction?> ReadApprovedAsync(PaymentV2RefundLookup lookup, CancellationToken token);
}

/// <summary>Durable independently approved occurrence, bound to original Payment owner allocations and exact policy.
/// Payment verifies source authority, scope, snapshot and every allocation against its own original paid facts,
/// then atomically reserves the cumulative ceiling before any external dispatch. No new approval created by this DTO.</summary>
public sealed record PaymentV2RefundInstruction(PaymentV2RefundLookup Lookup, string SourceInstructionFingerprint,
    string SourceAuthorityReference, string Currency, int CurrencyScale, long RefundMinor,
    IReadOnlyList<PaymentV2RefundSlice> Slices);

/// <summary>Exact approved portion of one original paid allocation for the same seller.
/// No new fee/discount calculation or fallback to a current policy.</summary>
public sealed record PaymentV2RefundSlice(Guid AllocationId, Guid SellerOrderId, long RefundMinor);

/// <summary>Durable receipt state, not inferred from transport status.</summary>
public enum PaymentV2RefundState
{
    /// <summary>Unknown/unavailable/unauthorized; not a proof of absence or rejection.</summary>
    Unknown = 0,
    /// <summary>Exact authorized occurrence is durably reserved; dispatch/reconciliation may be pending.</summary>
    Reserved = 1,
    /// <summary>Actual external effect uncertain. Keep reservation and reconcile same operation.</summary>
    Indeterminate = 2,
    /// <summary>Verified actual successful refund receipt, applied once.</summary>
    Succeeded = 3,
    /// <summary>Verified definitive no-refund for this occurrence, reservation handled by owner.</summary>
    Rejected = 4,
    /// <summary>Known operation/material conflict; never issue another dispatch.</summary>
    Conflict = 5
}

/// <summary>Original immutable owner refund operation receipt and outcome; exact source occurrence and same
/// allocation vector retained across retries. A refund receipt is not itself Promotion reversal or payout authority.</summary>
public sealed record PaymentV2RefundReceipt(int SchemaVersion, PaymentV2RefundLookup Lookup,
    string SourceInstructionFingerprint, string Currency, int CurrencyScale, Guid? RefundAttemptId,
    PaymentV2RefundState State, long RefundMinor, IReadOnlyList<PaymentV2RefundSlice> Slices,
    string? OwnerOutcomeReceiptReference, string? OutcomeFingerprint);

/// <summary>One Payment-owned refund occurrence command and separate recovery read. The real owner persists
/// intent, attempt identity and cumulative reservation before provider side effect. Duplicate same material replays
/// the original; unknown external result is never retried with a new attempt/key. Existing legacy refund port remains distinct.</summary>
public interface IPaymentV2RefundOccurrencePort
{
    /// <summary>Executes/reconciles the independently approved original operation, never caller-provided money.</summary>
    Task<PaymentV2RefundReceipt?> ExecuteAsync(PaymentV2RefundLookup lookup, CancellationToken token);

    /// <summary>Read-only exact operation receipt recovery; null is not proof of no effect.</summary>
    Task<PaymentV2RefundReceipt?> ReadAsync(PaymentV2RefundLookup lookup, CancellationToken token);
}
