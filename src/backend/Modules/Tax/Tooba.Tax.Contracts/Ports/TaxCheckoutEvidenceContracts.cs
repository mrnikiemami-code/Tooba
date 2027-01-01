using Tooba.BuildingBlocks;

namespace Tooba.Tax.Contracts.Ports;

/// <summary>Explicit presence of the actual third-party funding fact. Unknown denies.</summary>
public enum TaxCheckoutFundingPresence
{
    /// <summary>Missing owner fact.</summary>
    Unknown = 0,
    /// <summary>No third-party funded discount.</summary>
    None = 1,
    /// <summary>Actual third-party funding exists.</summary>
    ThirdParty = 2
}

/// <summary>Tax-owner decision about the taxable consideration of funded discounts.</summary>
public enum TaxCheckoutFundingTreatment
{
    /// <summary>No configured decision.</summary>
    Unknown = 0,
    /// <summary>Do not calculate checkout with third-party funding.</summary>
    Deny = 1,
    /// <summary>Owner explicitly permits the same actual net basis for funded discounts.</summary>
    NetAfterAllDiscounts = 2
}

/// <summary>Tax-owner treatment of selected shipment groups.</summary>
public enum TaxCheckoutShipmentTreatment
{
    /// <summary>No configured decision.</summary>
    Unknown = 0,
    /// <summary>Do not calculate shipment groups.</summary>
    Deny = 1,
    /// <summary>Use exact net group consideration and the policy's actual classified category.</summary>
    NetCharge = 2
}

/// <summary>Tax-owner treatment of physical gift components; never implies buyer liability.</summary>
public enum TaxCheckoutGiftTreatment
{
    /// <summary>No configured decision.</summary>
    Unknown = 0,
    /// <summary>Do not calculate gifts.</summary>
    Deny = 1,
    /// <summary>Owner approved zero customer consideration, still requires the actual classified rule.</summary>
    ZeroConsideration = 2,
    /// <summary>Use an independently proved component-level economic cost allocation.</summary>
    AllocatedEconomicCost = 3
}

/// <summary>Owner-approved historical allocation mode, not a refund authorization.</summary>
public enum TaxHistoricalAdjustmentMode
{
    /// <summary>No configured decision.</summary>
    Unknown = 0,
    /// <summary>Hold all tax adjustments.</summary>
    Deny = 1,
    /// <summary>Only an exact complete adjustment of the original consideration.</summary>
    FullOnly = 2,
    /// <summary>Allocate the original actual tax using cumulative consideration and one rounded residual.</summary>
    CumulativeProportional = 3
}

/// <summary>Explicit immutable content of a Tax-owner configured D02 policy version.
/// No caller may choose this policy, its category, rounding, or approval reference.
/// The version is operator-owned; the content fingerprint binds its actual values.</summary>
public sealed record TaxCheckoutPolicySnapshot(Guid PolicyId, long Version, string ApprovalReference,
    TaxEvidenceScope Scope, Guid StoreId, string Jurisdiction, string Market, string Currency, int CurrencyScale,
    QuantityRoundingMode? RoundingMode, DateTimeOffset ApprovedAt, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    TaxCheckoutFundingTreatment Funding, TaxCheckoutShipmentTreatment Shipping, Guid? ShippingCategoryId,
    TaxCheckoutGiftTreatment Gifts, TaxHistoricalAdjustmentMode HistoricalAdjustment,
    QuantityRoundingMode? HistoricalRoundingMode);

/// <summary>Actual destination of an original owner allocation.</summary>
public enum TaxCheckoutSliceKind
{
    /// <summary>Invalid/unknown.</summary>
    Unknown = 0,
    /// <summary>Original paid cart line.</summary>
    PaidLine = 1,
    /// <summary>Actual selected shipping group.</summary>
    ShipmentGroup = 2,
    /// <summary>One component of one original gift commitment.</summary>
    GiftComponent = 3
}

/// <summary>Original exact accepted source material. SubjectId is the cart line,
/// shipment group or gift row. For gifts OfferId identifies the actual component,
/// never a reference Offer used as a proxy for the bundle. GiftRowCostMinor is the
/// original complete economic cost, not customer consideration. Optional component
/// cost is independently allocated by the owner, not inferred by Tax.
/// SourceReference is the original capture/claim allocation identity, not permission.
/// Other fields not applicable to that kind must be absent.</summary>
public sealed record TaxCheckoutBasisSlice(TaxCheckoutSliceKind Kind, Guid SubjectId, Guid SellerPartyId,
    Guid? OfferId, Guid? PriceId, Guid? GiftCommitmentId, Guid? ComponentVariantId,
    long? GiftQuantityScaled, int? GiftQuantityScale, string SourceReference,
    long OriginalMinor, long DiscountMinor, long NetMinor,
    long? GiftRowCostMinor = null, long? GiftComponentCostMinor = null, string? GiftCostAllocationReference = null);

/// <summary>Complete accepted checkout source, supplied by the in-process Order owner
/// after exact H0/H1 identity, purchase/gift/group and funding reconciliation.
/// No client policy or rate. Completeness flags are owner facts, not self-authenticating
/// permission; the consumer must recheck the frozen original checkout before materialization.</summary>
public sealed record TaxCheckoutEvidenceRequest(Guid CheckoutId, Guid StoreId, Guid CartId, int CartVersion,
    string AcceptedPlanFingerprint, string AcceptedPayableFingerprint, string Jurisdiction, string Market,
    string Currency, int CurrencyScale, DateTimeOffset At, DateTimeOffset AcceptedUntil, TaxCheckoutFundingPresence FundingPresence,
    bool Complete, IReadOnlyList<TaxCheckoutBasisSlice> Slices);

/// <summary>Exact frozen Tax calculation for one destination. Tax on a gift economic
/// basis is separate, never silently added to buyer payable.</summary>
public sealed record TaxCheckoutSliceEvidence(TaxCheckoutBasisSlice Source, long TaxableBasisMinor,
    TaxFrozenRuleEvidence Rule, string RuleFingerprint, long TaxMinor, long InclusiveMinor);

/// <summary>Complete, ordered tax evidence for the original checkout. Both totals
/// are distinct and do not authorize a payment or a refund.</summary>
public sealed record TaxCheckoutEvidence(int SchemaVersion, string CalculationVersion, TaxEvidenceScope Scope,
    TaxCheckoutEvidenceRequest Source, TaxCheckoutPolicySnapshot Policy, string PolicyFingerprint,
    IReadOnlyList<TaxCheckoutSliceEvidence> Slices, long CustomerTaxMinor, long GiftEconomicTaxMinor,
    string EvidenceFingerprint);

/// <summary>No partial or guessed zero result on failure.</summary>
public sealed record TaxCheckoutEvidenceResult(TaxPaidLineEvidenceStatus Status, TaxCheckoutEvidence? Evidence);

/// <summary>Owner-only read-only Tax calculation across the actual complete checkout,
/// using one primary snapshot and a uniquely effective explicit Tax-owner policy.
/// No financial action, rule override, public HTTP route or Order write.</summary>
public interface ITaxCheckoutEvidenceCalculator
{
    /// <summary>Returns complete original evidence or a typed denial.</summary>
    Task<TaxCheckoutEvidenceResult> CalculateAsync(TaxCheckoutEvidenceRequest request, CancellationToken cancellationToken);
}

/// <summary>Original independently persisted digest and exact destination, plus the
/// real cumulative prior effect (including uncertain/reserved effects) supplied by
/// the owner. This is not a claim that the prior amounts or occurrence are authorized.</summary>
public sealed record TaxHistoricalAdjustmentRequest(TaxCheckoutEvidence Original, string ExpectedFingerprint,
    TaxCheckoutSliceKind Kind, Guid SubjectId, Guid? OfferId, Guid OccurrenceId,
    long PreviousBasisMinor, long PreviousTaxMinor, long ProposedBasisMinor);

/// <summary>Calculated adjustment against original actual tax only. The consumer
/// must separately authorize and atomically apply the occurrence and cumulative cap;
/// an economic gift tax result is not customer refundable consideration.</summary>
public sealed record TaxHistoricalAdjustmentResult(Guid OccurrenceId, string OriginalEvidenceFingerprint,
    TaxCheckoutSliceKind Kind, Guid SubjectId, Guid? OfferId, long BasisMinor, long TaxMinor,
    long CumulativeBasisMinor, long CumulativeTaxMinor, bool IsCustomerTax);

/// <summary>Pure historical calculation; must not query current configuration, tax rates,
/// money movement or stock. Only an independently proved original snapshot is usable.</summary>
public interface ITaxHistoricalAdjustmentCalculator
{
    /// <summary>Returns null for unproved, unsupported, over-ceiling or inconsistent adjustment.</summary>
    TaxHistoricalAdjustmentResult? Calculate(TaxHistoricalAdjustmentRequest request);
}
