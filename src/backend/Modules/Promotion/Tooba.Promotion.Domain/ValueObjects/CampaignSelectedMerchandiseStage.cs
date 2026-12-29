namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact server-side frozen terms and owner price proofs for one already verified candidate.
/// The snapshot payload must come from the existing final-fenced reader; this is not a transport DTO.</summary>
public sealed record CampaignSelectedMerchandiseCampaign(CampaignCompositionCandidate Candidate,
    CampaignRewardSnapshotTerms Terms, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof> SetPriceProofs,
    IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>? EconomicBundleProofs = null,
    string? PayloadHash = null, CampaignCouponBinding? Coupon = null);

public enum CampaignSelectedMerchandiseStageStatus { IncompleteFacts, PolicyBlocked, ResourceLimit, Prepared }
public enum CampaignSelectedMerchandiseStageReason
{
    UnprovedInput, MissingOrStalePolicy, MissingGateEvidence, IncompatibleCampaigns,
    SameFamilyOrderUnproved, ResidualQuantityUnproved, UnsupportedMerchandiseFamily,
    CalculationUnproved, QuantityUnproved, ResourceExhausted, MerchandisePrepared, InvariantClaimsUnproved
}
public enum CampaignSelectedMerchandiseFamily { SetPrice = 1, Percentage, Fixed, Tier }
public sealed record CampaignSelectedBenefitId(CampaignCompositionCandidateId CandidateId, Guid BenefitId);

/// <summary>Actual per-step quantity allocation in native scaled units, not a pre-search invariant.
/// Offset denotes the exact next unconsumed interval of a homogeneous line/package.</summary>
public sealed record CampaignSelectedQuantitySlice(CampaignCompositionResourceKey Key, int Scale,
    long OffsetScaled, long QuantityScaled);

/// <summary>One fresh, reconciled merchandise step; exactly one proposal family is present.
/// Typed proposals use the actual arithmetic scope (possibly residual); Lines always use the full matched baseline.
/// A tier with gift intents still requires the later gift phase.</summary>
public sealed record CampaignSelectedMerchandiseStep(CampaignSelectedBenefitId Id,
    CampaignSelectedMerchandiseFamily Family, long DiscountMinor,
    IReadOnlyList<CampaignRewardGoodsLine> Lines, IReadOnlyList<CampaignSelectedQuantitySlice> QuantitySlices,
    CampaignRewardGoodsProposal? Cash = null, CampaignRewardSetPriceProposal? SetPrice = null,
    CampaignRewardTierProposal? Tier = null, CampaignRewardEconomicBundleProposal? EconomicBundle = null,
    CampaignSelectedMerchandiseScope? TierGiftArithmeticScope = null,
    CampaignSelectedMerchandiseScope? ArithmeticScope = null);

/// <summary>Only a completed merchandise stage. Not a full composition alternative:
/// gifts, shipment, deferred grants, order caps, cost/funding, capacity and final commitment are not established.</summary>
public sealed record CampaignSelectedMerchandisePreview(string MerchandiseFingerprint, string AuthorityBaselineFingerprint,
    CampaignPolicyIdentity Policy, IReadOnlyList<CampaignCompositionCandidateId> CandidateIds,
    long OriginalMinor, long RemainingMinor, IReadOnlyDictionary<Guid, long> RemainingByLine,
    IReadOnlyList<CampaignSelectedMerchandiseStep> Steps, IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits);

public sealed record CampaignSelectedMerchandiseStageResult(CampaignSelectedMerchandiseStageStatus Status,
    CampaignSelectedMerchandiseStageReason Reason, CampaignSelectedMerchandisePreview? Preview = null);
