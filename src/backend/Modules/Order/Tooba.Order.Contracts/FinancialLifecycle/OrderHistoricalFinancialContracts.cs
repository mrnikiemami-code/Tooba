using Tooba.Order.Contracts.Storefront;

namespace Tooba.Order.Contracts.FinancialLifecycle;

/// <summary>H2 owner read scope. Default/unknown must deny; whole checkout requires separate complete-set authority.</summary>
public enum OrderHistoricalFinancialReadScope
{
    /// <summary>No authority or scope specified.</summary>
    Unknown = 0,
    /// <summary>Only the exact requested seller orders, each independently authorized.</summary>
    SellerOrders = 1,
    /// <summary>Complete checkout with the exact authoritative seller set, for authorized owner services only.</summary>
    WholeCheckout = 2
}

/// <summary>Identity-only query. The owner verifies current service/actor and commerce scope, never trusts IDs as authority.
/// SellerOrderIds must be a nonempty, unique, bounded set. WholeCheckout also requires exact set equality with primary.
/// Any missing, unauthorized or ambiguous member denies the entire query; no partial successful projection.</summary>
public sealed record ReadOrderHistoricalFinancialRequest(Guid CheckoutId,
    OrderHistoricalFinancialReadScope Scope, IReadOnlyList<Guid> SellerOrderIds);

/// <summary>Legacy, negative V2 and positive V2 are not interchangeable. Default denies financial calculations.</summary>
public enum OrderHistoricalFinancialStatus
{
    /// <summary>Unavailable, unauthorized, corrupt, unknown history or incomplete evidence.</summary>
    Unavailable = 0,
    /// <summary>Proven legacy order; only the existing legacy owner contract applies.</summary>
    Legacy = 1,
    /// <summary>Complete immutable V2 accepted snapshot for the exact authorized scope.</summary>
    VerifiedV2 = 2
}

/// <summary>H2 internal owner-to-owner read port. No financial mutation, repricing, public route or synthetic fallback.
/// Implementations read Order primary, validate the entire canonical snapshot and return only the permitted seller subset.
/// A verified snapshot is accepted monetary history, not payment, tax-policy, refund or settlement authorization.</summary>
public interface IOrderHistoricalFinancialReader
{
    /// <summary>Returns the exact accepted history and independently recorded payment evidence if available.</summary>
    Task<OrderHistoricalFinancialReadResult> ReadAsync(ReadOrderHistoricalFinancialRequest request, CancellationToken token);
}

/// <summary>Unavailable and Legacy carry no V2 payload. VerifiedV2 requires non-null History.
/// Payment is separate from immutable accepted material: absence means no verified payment outcome, not zero paid.</summary>
public sealed record OrderHistoricalFinancialReadResult(OrderHistoricalFinancialStatus Status,
    OrderHistoricalFinancialSnapshot? History, OrderHistoricalPaymentEvidence? Payment);

/// <summary>Immutable accepted claim identity. Null only for a verified NoEligible V2 quote, never a missing positive claim.</summary>
public sealed record OrderHistoricalClaimBinding(Guid ClaimId, Guid OrderIntentId, Guid ReserveOperationId,
    long OriginalReservedVersion, string AcceptedPlanFingerprint, string ClaimAllocationFingerprint,
    Guid CampaignId, Guid RevisionId, string TermsFingerprint);

/// <summary>Versioned historical money. All Minor amounts are integral in Currency/CurrencyScale.
/// SnapshotFingerprint binds the complete stored checkout, not the returned subset or mutable paid state.
/// Each seller's own hash binds the full seller projection. Never derive a subset from current catalog/policy.</summary>
public sealed record OrderHistoricalFinancialSnapshot(int SchemaVersion, Guid CheckoutId, Guid CartId, int CartVersion,
    OrderPromotionIntentScope Scope, string AcceptanceReference, string PayableFingerprint, string SnapshotFingerprint,
    string Currency, int CurrencyScale, long PolicyVersion, string PolicyFingerprint, Guid PaymentMethodId,
    DateTimeOffset AcceptedAt, bool IsNoEligible, OrderHistoricalClaimBinding? Claim,
    IReadOnlyList<OrderHistoricalSellerFinancialSnapshot> Sellers,
    IReadOnlyList<OrderHistoricalFundingRounding> FundingRounding)
{
    /// <inheritdoc />
    public override string ToString() => nameof(OrderHistoricalFinancialSnapshot);
}

/// <summary>Complete frozen seller history. PayableMinor = sum net paid consideration, tax, net shipping and
/// explicitly authorized other charges. Gift economic cost and deferred awards are not buyer consideration.
/// Seller-scoped reads do not contain the other sellers' rows or checkout-wide totals.</summary>
public sealed record OrderHistoricalSellerFinancialSnapshot(Guid SellerOrderId, Guid SellerPartyId,
    string SellerSnapshotFingerprint, long PayableMinor,
    IReadOnlyList<OrderHistoricalFinancialLine> Lines, IReadOnlyList<OrderHistoricalShippingCharge> ShippingGroups,
    IReadOnlyList<OrderHistoricalOtherCharge> OtherCharges, IReadOnlyList<OrderHistoricalAwardSlice> AwardSlices,
    IReadOnlyList<OrderHistoricalFundingShare> FundingShares);

/// <summary>Native quantity and purchasing unit frozen at order creation. No float or guessed unit conversion.</summary>
public sealed record OrderHistoricalQuantity(Guid UnitOfMeasureId, int Scale, long QuantityScaled, long? StepScaled);

/// <summary>Physical and economic role, independent of buyer consideration.</summary>
public enum OrderHistoricalLineKind
{
    /// <summary>Unknown is not a valid V2 line.</summary>
    Unknown = 0,
    /// <summary>Paid ordinary item.</summary>
    PaidItem = 1,
    /// <summary>Paid fixed bundle.</summary>
    PaidBundle = 2,
    /// <summary>Zero-consideration gift item.</summary>
    GiftItem = 3,
    /// <summary>Zero-consideration fixed gift bundle.</summary>
    GiftBundle = 4
}

/// <summary>Immutable accepted line totals and identity. OriginalMinor - DiscountMinor = NetMinor.
/// CartLineId and price identity may be absent for a gift, not fabricated; Gift binds the original award.
/// Economic bundle components are materialized through their fixed revision; no parent-level stock for bundles.</summary>
public sealed record OrderHistoricalFinancialLine(Guid OrderLineId, Guid? CartLineId, Guid OfferId, Guid? PriceId,
    OrderHistoricalLineKind Kind, OrderHistoricalQuantity Quantity, long OriginalMinor, long DiscountMinor, long NetMinor,
    IReadOnlyList<OrderHistoricalTaxSlice> Taxes, OrderHistoricalGiftBinding? Gift, OrderHistoricalBundleBinding? Bundle,
    Guid? InventoryReservationId, string? InventoryReceiptReference);

/// <summary>Original gift valuation and supplier identity; EconomicCostMinor is never customer refund value.</summary>
public sealed record OrderHistoricalGiftBinding(int AwardOrdinal, Guid BenefitId, Guid GiftRowId,
    Guid OriginalCommitmentId, Guid EffectiveCommitmentId, Guid SupplierPartyId, Guid? SupplierRequestId,
    Guid? AgreementId, string? AgreementFingerprint, int? ProposalVersion, string ValuationAuthority,
    long EconomicCostMinor);

/// <summary>Frozen physical composition, used for ordinary, economic and gift bundles.</summary>
public sealed record OrderHistoricalBundleBinding(Guid BundleId, long BundleRevision, string CompositionFingerprint,
    IReadOnlyList<OrderHistoricalBundleComponent> Components);

/// <summary>Component obligations must retain native quantity, actual supply and exact owner reservation reference.</summary>
public sealed record OrderHistoricalBundleComponent(Guid ComponentId, Guid OfferId, Guid VariantId,
    Guid SupplierPartyId, OrderHistoricalQuantity Quantity, Guid InventoryReservationId, string InventoryReceiptReference);

/// <summary>Accepted shipping owner charge and member mapping. OriginalMinor - DiscountMinor = NetMinor.</summary>
public sealed record OrderHistoricalShippingCharge(Guid OrderShippingGroupId, Guid SourceShippingGroupId,
    string MethodCode, string AcceptedQuoteVersion, long OriginalMinor, long DiscountMinor, long NetMinor,
    IReadOnlyList<Guid> OrderLineIds, IReadOnlyList<OrderHistoricalTaxSlice> Taxes);

/// <summary>Other consideration only from an explicitly approved owner charge (empty if none).</summary>
public sealed record OrderHistoricalOtherCharge(Guid ChargeId, string OwnerReference, string ChargeKind, long AmountMinor,
    IReadOnlyList<OrderHistoricalTaxSlice> Taxes);

/// <summary>Exact historical tax owner result; explicit zero/exempt outcome differs from missing evidence.
/// Rule/policy reference and adjustment eligibility are owner facts, not a current rate lookup.</summary>
public sealed record OrderHistoricalTaxSlice(Guid TaxSliceId, Guid RuleId, string RuleVersion, string PolicyReference,
    string Outcome, long TaxExclusiveMinor, long TaxMinor);

/// <summary>Promotion cost dimensions match H1 semantics. Only Merchandise and Shipping reduce buyer payable.</summary>
public enum OrderHistoricalAwardDimension
{
    /// <summary>Unknown is invalid evidence.</summary>
    Unknown = 0,
    /// <summary>Merchandise consideration reduction.</summary>
    Merchandise = 1,
    /// <summary>Shipping consideration reduction.</summary>
    Shipping = 2,
    /// <summary>Economic gift cost, not buyer consideration.</summary>
    GiftCost = 3
}

/// <summary>Stable Order-owned attribution of an exact H1 award portion to its historical destination.
/// SliceId is independently persisted, not generated by a consumer. Source ordinal is from original H1 award;
/// slice money cannot be re-sliced from current price or inferred from current policies.</summary>
public sealed record OrderHistoricalAwardSlice(Guid SliceId, int AwardOrdinal, int SourcePortionOrdinal, Guid BenefitId,
    OrderHistoricalAwardDimension Dimension, Guid? OrderLineId, Guid? OrderShippingGroupId,
    Guid? BundleComponentId, Guid? GiftRowId, Guid? TierId, int? QuantityScale,
    long? OffsetScaled, long? QuantityScaled, long AmountMinor, string SourceAwardSnapshotHash);

/// <summary>Exact immutable original positive H1 funding row, tied to the historical seller.
/// ShareOrdinal identifies the claim's original row; AllocationId is the authored funding ID.
/// The actual amount is not reconstructed from BPS. ProviderPartyId may be null for platform only.</summary>
public sealed record OrderHistoricalFundingShare(int ShareOrdinal, int AwardOrdinal, Guid PlanId, Guid AllocationId,
    int AllocationOrder, string PartyType, Guid? ProviderPartyId, Guid AttributedSellerId, long AmountMinor,
    Guid? GiftRowId, Guid? EffectiveCommitmentId, Guid? FrozenShareId, string SourceShareSnapshotHash,
    OrderHistoricalReversalRoute ReversalRoute);

/// <summary>Historical reversal evidence; a reference alone is never permission to refund or reverse.</summary>
public sealed record OrderHistoricalReversalRoute(Guid RevisionId, Guid PlanId, Guid AllocationId,
    OrderHistoricalAwardDimension Dimension, string PartyType, Guid? ProviderPartyId, Guid AttributedSellerId,
    string Reference, string Version, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

/// <summary>Original H1 funding allocation-level rounding. Recorded once per award/allocation, never repeated per seller.
/// Returned only in an authorized WholeCheckout read; seller queries return an empty list, not inferred rounding.</summary>
public sealed record OrderHistoricalFundingRounding(int AwardOrdinal, Guid AllocationId, int ShareBps,
    long AmountMinor, long RoundingResidualMinor);

/// <summary>Separate verified Payment-owner evidence, not part of the accepted-snapshot hash.
/// This references the actual durable owner payment/zero-payable proof and exact paid allocation.
/// A paid fact does not prove Promotion consumption, whole-order confirmation, fulfillment or refund authorization.
/// Pending/unknown must not populate this record. A zero-payable proof has no synthetic payment ID.</summary>
public sealed record OrderHistoricalPaymentEvidence(Guid CheckoutId, Guid PaymentMethodId, string Currency, int CurrencyScale,
    string AcceptedSnapshotFingerprint, Guid? PaymentId, Guid? AttemptId, string OwnerReceiptReference,
    string PaymentEvidenceFingerprint, bool IsVerifiedZeroPayable, IReadOnlyList<OrderHistoricalPaidSellerAllocation> Sellers);

/// <summary>Exact Payment-owner seller allocation and its original paid destinations; no consumer redistribution.</summary>
public sealed record OrderHistoricalPaidSellerAllocation(Guid SellerOrderId, long PaidMinor,
    IReadOnlyList<OrderHistoricalPaidSlice> Slices);

/// <summary>Actual paid money attributed to an order line, shipping group, other charge or tax slice.
/// Destination IDs and Payment allocation identity are original owner evidence, never a refund instruction.</summary>
public sealed record OrderHistoricalPaidSlice(Guid AllocationId, Guid? OrderLineId,
    Guid? OrderShippingGroupId, Guid? OtherChargeId, Guid? TaxSliceId, long PaidMinor);
