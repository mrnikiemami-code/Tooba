using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

// These are internal owner contracts, not transport inputs and not implementations of owner authority.
// A producer must prove completeness, stable versions, validity and authenticity before invoking this boundary.
internal enum CampaignAcceptedProofKind
{
    Checkout = 1, Partition = 2, CandidateSources = 3, Price = 4, Resource = 5, ShippingSelection = 6,
    ShippingGroup = 7, Capacity = 8, Customer = 9, GiftSources = 10, DeferredSources = 11, FundingSources = 12, Payment = 13, SelectionOrder = 14, CapacityCalendar = 15, CapacityInitialization = 16
}

internal sealed record CampaignAcceptedProof(CampaignAcceptedProofKind Kind, string Key, string Reference,
    string Version, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

internal sealed record CampaignAcceptedTtl(CampaignPolicyScope Scope, CampaignPolicyIdentity Policy,
    long Version, string ApprovalReference, long MaximumSeconds, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

internal sealed record CampaignAcceptedConsentRequirement(Guid SellerId, string Role);

/// <summary>Owner-confirmed active economic publication, not the S11 publication timestamp.
/// RequiredConsents is the complete role projection, including external gift supply where required.</summary>
internal sealed record CampaignAcceptedPublication(CampaignPlanRevision Revision, bool Complete, bool Active,
    string Reference, DateTimeOffset ValidFrom, DateTimeOffset? ValidUntil,
    IReadOnlyList<CampaignAcceptedConsentRequirement> RequiredConsents);

/// <summary>Owner-bound payment selection; NoPaymentRequired is an explicit owner decision, never inferred
/// from a missing selection or a zero promotion-only payable (tax and other charges are outside that amount).</summary>
internal sealed record CampaignAcceptedPayment(Guid? MethodId, bool NoPaymentRequired, string Reference, string Version);

/// <summary>Versioned route covering refund/reversal of an actual funding allocation and attributed seller.
/// The actual award, gift row, frozen share and residual remain in the selected commitment digest.</summary>
internal sealed record CampaignAcceptedReversal(Guid RevisionId, Guid PlanId, Guid AllocationId,
    CampaignRewardCostDimension Dimension, string PartyType, Guid? ProviderId, Guid AttributedSellerId,
    string Reference, string Version, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

internal sealed record CampaignAcceptedOwnerEvidence(bool Complete, CampaignPlanHeader Header,
    string InvocationBaselineFingerprint, DateTimeOffset EvaluatedAt, CampaignAcceptedTtl Ttl,
    CampaignAcceptedPayment Payment, Guid? ProtectedCouponReference,
    IReadOnlyList<CampaignAcceptedPublication> Publications, IReadOnlyList<CampaignPlanConsent> Consents,
    IReadOnlyList<CampaignAcceptedProof> Proofs, IReadOnlyList<CampaignAcceptedReversal> Reversals);

internal enum CampaignAcceptedPlanStatus { IncompleteFacts, PolicyBlocked, NoEligible, ResourceLimit, Prepared, RepriceRequired }

// All candidate epochs and all local buckets (including unlimited and nonwinning ones) must be fenced
// together in the same local reserve transaction. Nothing here locks or modifies a database.
internal sealed record CampaignAcceptedLocalPublication(Guid CampaignId, Guid RevisionId, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, long PublicationVersion, long Epoch);
internal sealed record CampaignAcceptedLocalBucket(string BucketKey, CampaignSelectedMovementIdentity Identity, long OwnerVersion, string LimitMode,
    long? EffectiveLimitUnits, long? AvailableUnits, int Scale, DateTimeOffset? WindowEnd = null,
    CampaignCapacityInitializationProof? Initialization = null);

internal sealed record CampaignAcceptedLocalVersions(CampaignPolicyScope Scope, long Generation,
    CampaignPolicyIdentity Policy, IReadOnlyList<CampaignAcceptedLocalPublication> Publications,
    IReadOnlyList<CampaignAcceptedLocalBucket> Buckets, IReadOnlyList<CampaignPlanConsent> Consents);

internal sealed record CampaignAcceptedPlanReceipt(CampaignPlanHeader Header, CampaignPlanHashes Hashes,
    CampaignSelectedPlanMaterialReceipt Winner, CampaignAcceptedLocalVersions LocalFence, bool Revalidated = false,
    CampaignAcceptedClaimEvidence? ClaimEvidence = null, CampaignCouponBinding? Coupon = null);

// Selected, already-verified owner material only. No available-stock snapshot, secret,
// client-supplied route or unselected campaign proof is retained in the durable projection.
internal sealed record CampaignAcceptedGiftFulfillment(Guid EffectiveCommitmentId, Guid OfferId, Guid VariantId,
    Guid SupplierId, string? Responsibility, Guid? ShippingTypeId, long? WeightGrams);
internal sealed record CampaignAcceptedClaimEvidence(IReadOnlyList<CampaignAcceptedReversal> Reversals,
    IReadOnlyList<CampaignCompositionResourceAuthority> Resources,
    IReadOnlyList<CampaignAcceptedGiftFulfillment> GiftFulfillment);

internal sealed record CampaignAcceptedPlanResult(CampaignAcceptedPlanStatus Status,
    CampaignAcceptedPlanReceipt? Receipt = null);
