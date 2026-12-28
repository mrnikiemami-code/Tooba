using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

internal sealed record CampaignSelectedBenefitCost(CampaignSelectedBenefitId Id, CampaignRewardCostVector Vector,
    IReadOnlyList<CampaignRewardCostPortion> Portions);

/// <summary>Owner evidence for authored funding and partner registry, bound to the
/// current verified budget gate. Registry eligibility is NOT partner economic admission.</summary>
internal sealed record CampaignSelectedFundingOwnerEvidence(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint, CampaignPolicyIdentity Policy,
    int SalesChannel, string FundingProofReference, IReadOnlyList<Guid> EligiblePartnerIds);

internal sealed record CampaignSelectedBenefitFunding(CampaignSelectedBenefitCost Cost, CampaignRewardProvisionalFunding Funding,
    FundingPlanInput AuthoredPlan);

internal sealed record CampaignSelectedFunderCost(string PartyType, Guid? ProviderPartyId, long Minor,
    CampaignRewardFunderLimitMatch AuthoredLimit);

/// <summary>Actual cost of the selected campaign and combined authored limit checks.
/// No live usage, owner version, reservation or capacity key is inferred from these amounts.</summary>
internal sealed record CampaignSelectedCampaignFunding(CampaignCompositionCandidateId Id, long TotalCostMinor,
    CampaignRewardLimitMetadata Limits, IReadOnlyList<CampaignSelectedBenefitFunding> Benefits,
    IReadOnlyList<CampaignSelectedFunderCost> Funders);

internal enum CampaignSelectedCostPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedCostPhaseReason
{
    DeferredStageBlocked, CostAttributionUnproved, FundingOwnerUnproved, FundingUnproved, PointsValuationUnproved,
    AuthoredBudgetExceeded, AuthoredFunderLimitExceeded, FundingTotalUnproved, ResourceExhausted, Prepared
}

/// <summary>Actual selected arithmetic and provisional funding; not a final economic plan.
/// Versioned capacity, publication, consent, final material and atomic claim are still mandatory.</summary>
internal sealed record CampaignSelectedCostPhasePreview(CampaignSelectedDeferredPhasePreview Calculation,
    IReadOnlyList<CampaignSelectedCampaignFunding> Campaigns, long TotalCostMinor);

internal sealed record CampaignSelectedCostPhaseResult(CampaignSelectedCostPhaseStatus Status,
    CampaignSelectedCostPhaseReason Reason, CampaignSelectedCostPhasePreview? Preview = null,
    CampaignSelectedDeferredPhaseReason? DeferredReason = null, string? FundingReason = null);
