using Tooba.BuildingBlocks.Results;

namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Exact Order-owned accepted intent and original reserve-operation identity.
/// The caller supplies no monetary facts, actor, namespace, credentials, or authority.
/// The owner independently resolves the authenticated buyer and current commerce scope.</summary>
public sealed record ReadPromotionClaimAllocationsRequest(Guid ClaimId, Guid CheckoutId, Guid CartId,
    int CartVersion, Guid OrderIntentId, Guid ReserveOperationId, string AcceptedPlanFingerprint,
    long PolicyVersion);

/// <summary>Read-only owner projection of the immutable allocations of one accepted claim.
/// This is not a terminal authorization, new evaluation, reservation, or payment instruction.
/// The successful result requires the exact original successful reserve receipt, matching
/// primary claim and campaign rows, verified complete allocation rows and matching owner scope.
/// Released, expired, rejected, unknown, corrupt, partial or policy-deferred claims must not be materialized.
/// The current status and the original reserve receipt are distinct historical facts.
/// No absence/negative-quote fallback and no raw persistence payload crosses this port.</summary>
public interface IPromotionClaimAllocationsV2
{
    /// <summary>Reads schema-versioned frozen allocation facts; errors deny materialization.</summary>
    Task<Result<PromotionClaimAllocationsSnapshot>> ReadAsync(ReadPromotionClaimAllocationsRequest request,
        CancellationToken token);
}

/// <summary>Exact campaign publication identity frozen when the claim was reserved.</summary>
public sealed record PromotionClaimAllocationRevision(Guid CampaignId, Guid RevisionId,
    long CommercialRevision, long PublicationVersion, long Epoch, string TermsFingerprint,
    string PayloadHash, string EvidenceHash);

/// <summary>One complete claim allocation projection, schema version 1.
/// SnapshotFingerprint identifies the immutable ordered award/share projection, NOT the
/// mutable current status. A consumed claim may support exact historical readback only;
/// a snapshot alone never authorizes another materialization or terminal transition.
/// Amounts are native currency minor units; award dimensions must never be added to buyer payable.</summary>
public sealed record PromotionClaimAllocationsSnapshot(int SchemaVersion, PromotionClaimSnapshot CurrentClaim,
    PromotionClaimReceipt OriginalReserveReceipt, Guid CartId, int CartVersion, Guid OrderIntentId,
    string ScopeFingerprint, string AcceptedPlanFingerprint, string PolicyFingerprint, long PolicyVersion, long Generation,
    string Currency, int CurrencyScale, PromotionClaimAllocationRevision Revision,
    string SnapshotFingerprint, IReadOnlyList<PromotionClaimAwardAllocation> Awards);

/// <summary>Actual cost dimension. Unknown/default is not valid financial evidence.</summary>
public enum PromotionClaimAllocationDimension
{
    /// <summary>Unknown or unsupported.</summary>
    Unknown = 0,
    /// <summary>Actual reduction of paid merchandise consideration.</summary>
    Merchandise = 1,
    /// <summary>Actual reduction of selected shipment group charge.</summary>
    Shipping = 2,
    /// <summary>Economic cost of zero-customer-consideration gift.</summary>
    GiftCost = 3,
    /// <summary>Deferred face value, never an executable current credit.</summary>
    DeferredCredit = 4
}

/// <summary>One original award, identified within its claim by AwardOrdinal.
/// Funding shares retain their original positive row identities; rounding belongs to
/// the allocation aggregate, not each seller-attributed share. Dimension-specific
/// detail and portions must reconcile exactly with AmountMinor; the unused lists
/// are empty, not unknown. Gift and EconomicBundle are absent only when not applicable.</summary>
public sealed record PromotionClaimAwardAllocation(int AwardOrdinal, Guid BenefitId,
    PromotionClaimAllocationDimension Dimension, long AmountMinor, string AwardSnapshotHash,
    IReadOnlyList<PromotionClaimCostPortion> Portions, IReadOnlyList<PromotionClaimPaidLineAllocation> PaidLines,
    IReadOnlyList<PromotionClaimShipmentAllocation> ShipmentGroups, PromotionClaimGiftAllocation? Gift,
    PromotionClaimEconomicBundleAllocation? EconomicBundle,
    IReadOnlyList<PromotionClaimSetPriceGroup> SetPriceGroups,
    IReadOnlyList<PromotionClaimQuantitySlice> QuantitySlices,
    IReadOnlyList<PromotionClaimFundingRounding> FundingRounding,
    IReadOnlyList<PromotionClaimFundingShare> FundingShares);

/// <summary>Exact attributed cost portion; preserves seller, line, price, tier,
/// component, shipment and gift identifiers without reallocating money.</summary>
public sealed record PromotionClaimCostPortion(long AmountMinor, Guid SellerId, Guid? LineId,
    Guid? PriceId, Guid? TierId, Guid? ComponentId, Guid? ShipmentGroupId, Guid? GiftRowId);

/// <summary>Immutable bundle revision identity; no lookup by reference Offer or current composition.</summary>
public sealed record PromotionClaimBundleIdentity(Guid BundleId, long BundleRevision);

/// <summary>Exact per-benefit paid line amounts in original application order.
/// Consumed/matched quantities are in native scaled units and are not an Inventory hold.
/// PreBenefitMinor minus DiscountMinor equals RemainingMinor; successive awards are not summed as gross.</summary>
public sealed record PromotionClaimPaidLineAllocation(Guid LineId, Guid SellerId, Guid PriceId,
    Guid? OfferId, Guid? ProductId, PromotionClaimBundleIdentity? Bundle, int QuantityScale,
    long MatchedQuantityScaled, long ConsumedQuantityScaled, long OriginalBaseMinor, long PreBenefitMinor,
    long DiscountMinor, long RemainingMinor);

/// <summary>Exact shipment owner capture and the actual selection-revision-specific discount.</summary>
public sealed record PromotionClaimShipmentAllocation(Guid GroupId, Guid SellerId, long SelectionRevision,
    string MethodCode, Guid FulfillmentOwnerId, string FulfillmentOwnerKind, string CaptureId,
    long CaptureRevision, string QuoteId, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    long ChargeMinor, long DiscountMinor, IReadOnlyList<Guid> PaidLineIds);

/// <summary>Frozen all-of economic bundle component allocation, not a second discount or stock pool.</summary>
public sealed record PromotionClaimEconomicBundleAllocation(PromotionClaimBundleIdentity Bundle,
    Guid SellerId, string CompositionFingerprint, long SelectedCompleteUnits, long SpecialPriceMinor,
    long SpecialTotalMinor, IReadOnlyList<PromotionClaimEconomicBundleComponent> Components);

/// <summary>Exact component quantity and discount; the physical owner must still prove inventory.</summary>
public sealed record PromotionClaimEconomicBundleComponent(Guid OfferId, Guid PriceId,
    int QuantityScale, long RequiredQuantityScaled, long ConsumedQuantityScaled, long DiscountMinor);

/// <summary>Frozen special-price grouping, using the original Offer or bundle revision exclusively.</summary>
public sealed record PromotionClaimSetPriceGroup(Guid TargetId, Guid SellerId, Guid PriceId,
    Guid? OfferId, PromotionClaimBundleIdentity? Bundle, int QuantityScale, long StepScaled,
    long ConsumedQuantityScaled, long BaseUnitMinor, long SpecialUnitMinor);

/// <summary>Native resource evidence. ResourceKind and Dimension use the frozen
/// canonical resource codes; SliceRole distinguishes merchandise, gift-paid, gift-grant and shipment evidence.
/// The read owner validates them, not the caller.
/// Offset and quantity express the exact half-open interval, not additional physical stock.</summary>
public sealed record PromotionClaimQuantitySlice(string ResourceKind, string SliceRole, Guid SellerId, Guid SubjectId,
    PromotionClaimBundleIdentity? Bundle, Guid? ComponentOfferId, string? Dimension,
    int QuantityScale, long OffsetScaled, long QuantityScaled, long OwnerQuantityScaled,
    string ProofReference, IReadOnlyList<Guid> ShipmentLineIds);

/// <summary>Actual zero-consideration gift with frozen valuation, supplier authority,
/// agreement and exact components; EconomicCostMinor is never customer refund value.</summary>
public sealed record PromotionClaimGiftAllocation(Guid RowId, Guid? TierId, Guid OriginalCommitmentId,
    Guid EffectiveCommitmentId, Guid SupplierPartyId, Guid? SupplierRequestId, Guid? AgreementId,
    string? AgreementFingerprint, int? ProposalVersion, Guid FundingPlanId, string Authority,
    Guid ReferenceOfferId, Guid PriceId, PromotionClaimBundleIdentity? Bundle, string? CompositionFingerprint,
    long GrantedQuantityScaled, long FrozenQuantityScaled, int QuantityScale, long FrozenUnitMinor, long FrozenTotalMinor,
    long EconomicCostMinor, IReadOnlyList<PromotionClaimGiftComponent> Components);

/// <summary>One exact gift supply obligation with native units and historical fulfillment facts.
/// No parent-bundle stock or inference of today's capability is authorized.</summary>
public sealed record PromotionClaimGiftComponent(Guid OfferId, Guid VariantId, Guid SupplierPartyId,
    Guid UnitOfMeasureId, int QuantityScale, long UnitsPerGiftScaled, long GrantedQuantityScaled,
    long? StepScaled, string RoundingMode, string? Responsibility, Guid? ShippingTypeId, long? WeightGrams);

/// <summary>Historical actual rounding at one original funding allocation in the award.
/// Residual must not be duplicated across its seller-attributed rows.</summary>
public sealed record PromotionClaimFundingRounding(Guid AllocationId, int ShareBps,
    long AmountMinor, long RoundingResidualMinor);

/// <summary>Original positive funding share. ShareOrdinal is unique within the claim and
/// identifies an immutable original row, distinct from the authored funding AllocationId.
/// Platform role has no provider party ID. Route identifies the historical policy, not a new approval.</summary>
public sealed record PromotionClaimFundingShare(int ShareOrdinal, Guid PlanId, Guid AllocationId,
    int AllocationOrder, string PartyType, Guid? ProviderPartyId, Guid AttributedSellerId,
    long AmountMinor, Guid? GiftRowId, Guid? EffectiveCommitmentId, Guid? FrozenShareId,
    string ShareSnapshotHash, PromotionClaimReversalRoute ReversalRoute);

/// <summary>Frozen reversal evidence for the exact revision, allocation, dimension and attributed
/// role/seller. Historical validity is retained; it cannot authorize a later reversal by itself.</summary>
public sealed record PromotionClaimReversalRoute(Guid RevisionId, Guid PlanId, Guid AllocationId,
    PromotionClaimAllocationDimension Dimension, string PartyType, Guid? ProviderPartyId,
    Guid AttributedSellerId, string Reference, string Version, DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil);
