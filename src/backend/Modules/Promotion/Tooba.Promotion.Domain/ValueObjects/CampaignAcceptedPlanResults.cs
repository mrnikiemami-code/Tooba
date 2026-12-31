using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

// These are owning-module inter-layer data contracts, not transport inputs or implementations of owner authority.
// A producer must prove completeness, stable versions, validity and authenticity before invoking this boundary.
/// <summary>Categories of owner evidence required by the acceptance fence.</summary>
public enum CampaignAcceptedProofKind
{
    /// <summary>Checkout.</summary>
    Checkout = 1,
    /// <summary>Partition.</summary>
    Partition = 2,
    /// <summary>Candidate sources.</summary>
    CandidateSources = 3,
    /// <summary>Price.</summary>
    Price = 4,
    /// <summary>Resource.</summary>
    Resource = 5,
    /// <summary>Shipping selection.</summary>
    ShippingSelection = 6,
    /// <summary>Shipping group.</summary>
    ShippingGroup = 7,
    /// <summary>Capacity.</summary>
    Capacity = 8,
    /// <summary>Customer.</summary>
    Customer = 9,
    /// <summary>Gift sources.</summary>
    GiftSources = 10,
    /// <summary>Deferred sources.</summary>
    DeferredSources = 11,
    /// <summary>Funding sources.</summary>
    FundingSources = 12,
    /// <summary>Payment.</summary>
    Payment = 13,
    /// <summary>Selection order.</summary>
    SelectionOrder = 14,
    /// <summary>Capacity calendar.</summary>
    CapacityCalendar = 15,
    /// <summary>Capacity initialization.</summary>
    CapacityInitialization = 16
}

/// <summary>Owner-read proof data supplied to the validated acceptance policy; this value alone grants no authority.</summary>
public sealed record CampaignAcceptedProof(CampaignAcceptedProofKind Kind, string Key, string Reference,
    string Version, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

/// <summary>Approved owner time window supplied to the acceptance policy.</summary>
public sealed record CampaignAcceptedTtl(CampaignPolicyScope Scope, CampaignPolicyIdentity Policy,
    long Version, string ApprovalReference, long MaximumSeconds, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

/// <summary>One role-specific consent required by the economic publication.</summary>
public sealed record CampaignAcceptedConsentRequirement(Guid SellerId, string Role);

/// <summary>Owner-confirmed active economic publication, not the S11 publication timestamp.
/// RequiredConsents is the complete role projection, including external gift supply where required.</summary>
public sealed record CampaignAcceptedPublication(CampaignPlanRevision Revision, bool Complete, bool Active,
    string Reference, DateTimeOffset ValidFrom, DateTimeOffset? ValidUntil,
    IReadOnlyList<CampaignAcceptedConsentRequirement> RequiredConsents);

/// <summary>Owner-bound payment selection; NoPaymentRequired is an explicit owner decision, never inferred
/// from a missing selection or a zero promotion-only payable (tax and other charges are outside that amount).</summary>
public sealed record CampaignAcceptedPayment(Guid? MethodId, bool NoPaymentRequired, string Reference, string Version);

/// <summary>Versioned route covering refund/reversal of an actual funding allocation and attributed seller.
/// The actual award, gift row, frozen share and residual remain in the selected commitment digest.</summary>
public sealed record CampaignAcceptedReversal(Guid RevisionId, Guid PlanId, Guid AllocationId,
    CampaignRewardCostDimension Dimension, string PartyType, Guid? ProviderId, Guid AttributedSellerId,
    string Reference, string Version, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

/// <summary>Complete server-read owner facts; the acceptance policy independently validates completeness, binding and expiry.</summary>
public sealed record CampaignAcceptedOwnerEvidence(bool Complete, CampaignPlanHeader Header,
    string InvocationBaselineFingerprint, DateTimeOffset EvaluatedAt, CampaignAcceptedTtl Ttl,
    CampaignAcceptedPayment Payment, Guid? ProtectedCouponReference,
    IReadOnlyList<CampaignAcceptedPublication> Publications, IReadOnlyList<CampaignPlanConsent> Consents,
    IReadOnlyList<CampaignAcceptedProof> Proofs, IReadOnlyList<CampaignAcceptedReversal> Reversals);

/// <summary>Typed outcome of the acceptance policy.</summary>
public enum CampaignAcceptedPlanStatus
{
    /// <summary>Incomplete facts.</summary>
    IncompleteFacts,
    /// <summary>Policy blocked.</summary>
    PolicyBlocked,
    /// <summary>No eligible.</summary>
    NoEligible,
    /// <summary>Resource limit.</summary>
    ResourceLimit,
    /// <summary>Prepared.</summary>
    Prepared,
    /// <summary>Reprice required.</summary>
    RepriceRequired
}

// All candidate epochs and all local buckets (including unlimited and nonwinning ones) must be fenced
// together in the same local reserve transaction. Nothing here locks or modifies a database.
/// <summary>Publication version observed under the local economic persistence fence.</summary>
public sealed record CampaignAcceptedLocalPublication(Guid CampaignId, Guid RevisionId, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, long PublicationVersion, long Epoch);
/// <summary>Capacity bucket observation used to compare the locked local state.</summary>
public sealed record CampaignAcceptedLocalBucket(string BucketKey, CampaignSelectedMovementIdentity Identity, long OwnerVersion, string LimitMode,
    long? EffectiveLimitUnits, long? AvailableUnits, int Scale, DateTimeOffset? WindowEnd = null,
    CampaignCapacityInitializationProof? Initialization = null);

/// <summary>Local version observations used by the acceptance fence; not an accepted receipt.</summary>
public sealed record CampaignAcceptedLocalVersions(CampaignPolicyScope Scope, long Generation,
    CampaignPolicyIdentity Policy, IReadOnlyList<CampaignAcceptedLocalPublication> Publications,
    IReadOnlyList<CampaignAcceptedLocalBucket> Buckets, IReadOnlyList<CampaignPlanConsent> Consents);

/// <summary>Domain-issued accepted plan. Only the Domain may construct or mark it revalidated.</summary>
public sealed record CampaignAcceptedPlanReceipt
{
    internal CampaignAcceptedPlanReceipt(CampaignPlanHeader Header, CampaignPlanHashes Hashes,
        CampaignSelectedPlanMaterialReceipt Winner, CampaignAcceptedLocalVersions LocalFence, bool Revalidated = false,
        CampaignAcceptedClaimEvidence? ClaimEvidence = null, CampaignCouponBinding? Coupon = null)
    {
        this.Header = Header;
        this.Hashes = Hashes;
        this.Winner = Winner;
        this.LocalFence = LocalFence;
        this.Revalidated = Revalidated;
        this.ClaimEvidence = ClaimEvidence;
        this.Coupon = Coupon;
    }

    /// <summary>Domain-calculated header.</summary>
    public CampaignPlanHeader Header { get; internal init; }

    /// <summary>Domain-calculated hashes.</summary>
    public CampaignPlanHashes Hashes { get; internal init; }

    /// <summary>Domain-calculated winner.</summary>
    public CampaignSelectedPlanMaterialReceipt Winner { get; internal init; }

    /// <summary>Domain-calculated local fence.</summary>
    public CampaignAcceptedLocalVersions LocalFence { get; internal init; }

    /// <summary>Domain-calculated revalidated.</summary>
    public bool Revalidated { get; internal init; }

    /// <summary>Domain-calculated claim evidence.</summary>
    public CampaignAcceptedClaimEvidence? ClaimEvidence { get; internal init; }

    /// <summary>Domain-calculated coupon.</summary>
    public CampaignCouponBinding? Coupon { get; internal init; }
}

// Selected, already-verified owner material only. No available-stock snapshot, secret,
// client-supplied route or unselected campaign proof is retained in the durable projection.
/// <summary>Domain-frozen gift fulfillment material for the selected commitment.</summary>
public sealed record CampaignAcceptedGiftFulfillment
{
    internal CampaignAcceptedGiftFulfillment(Guid EffectiveCommitmentId, Guid OfferId, Guid VariantId,
        Guid SupplierId, string? Responsibility, Guid? ShippingTypeId, long? WeightGrams)
    {
        this.EffectiveCommitmentId = EffectiveCommitmentId;
        this.OfferId = OfferId;
        this.VariantId = VariantId;
        this.SupplierId = SupplierId;
        this.Responsibility = Responsibility;
        this.ShippingTypeId = ShippingTypeId;
        this.WeightGrams = WeightGrams;
    }

    /// <summary>Domain-calculated effective commitment id.</summary>
    public Guid EffectiveCommitmentId { get; internal init; }

    /// <summary>Domain-calculated offer id.</summary>
    public Guid OfferId { get; internal init; }

    /// <summary>Domain-calculated variant id.</summary>
    public Guid VariantId { get; internal init; }

    /// <summary>Domain-calculated supplier id.</summary>
    public Guid SupplierId { get; internal init; }

    /// <summary>Domain-calculated responsibility.</summary>
    public string? Responsibility { get; internal init; }

    /// <summary>Domain-calculated shipping type id.</summary>
    public Guid? ShippingTypeId { get; internal init; }

    /// <summary>Domain-calculated weight grams.</summary>
    public long? WeightGrams { get; internal init; }
}
/// <summary>Domain-frozen claim material from the verified winner, not a transport DTO.</summary>
public sealed record CampaignAcceptedClaimEvidence
{
    internal CampaignAcceptedClaimEvidence(IReadOnlyList<CampaignAcceptedReversal> Reversals,
        IReadOnlyList<CampaignCompositionResourceAuthority> Resources,
        IReadOnlyList<CampaignAcceptedGiftFulfillment> GiftFulfillment)
    {
        this.Reversals = Reversals;
        this.Resources = Resources;
        this.GiftFulfillment = GiftFulfillment;
    }

    /// <summary>Domain-calculated reversals.</summary>
    public IReadOnlyList<CampaignAcceptedReversal> Reversals { get; internal init; }

    /// <summary>Domain-calculated resources.</summary>
    public IReadOnlyList<CampaignCompositionResourceAuthority> Resources { get; internal init; }

    /// <summary>Domain-calculated gift fulfillment.</summary>
    public IReadOnlyList<CampaignAcceptedGiftFulfillment> GiftFulfillment { get; internal init; }
}

/// <summary>Domain-issued acceptance outcome; only a prepared result carries a receipt.</summary>
public sealed record CampaignAcceptedPlanResult
{
    internal CampaignAcceptedPlanResult(CampaignAcceptedPlanStatus Status,
        CampaignAcceptedPlanReceipt? Receipt = null)
    {
        this.Status = Status;
        this.Receipt = Receipt;
    }

    /// <summary>Domain-calculated status.</summary>
    public CampaignAcceptedPlanStatus Status { get; internal init; }

    /// <summary>Domain-calculated receipt.</summary>
    public CampaignAcceptedPlanReceipt? Receipt { get; internal init; }
}
