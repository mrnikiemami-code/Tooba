using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

internal enum CampaignSelectedPlanFenceStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedPlanFenceReason { CapacityStageBlocked, MaterialUnproved, ResourceExhausted, Prepared, PayableFloorExceeded }

/// <summary>Immutable invocation-local material hashes from actual selected arithmetic.
/// CommitmentFingerprint describes actual economic obligations (search tie identity).
/// SelectedEvidenceFingerprint additionally binds every selected revision and verified gate, including zero-award
/// candidates. Neither is the accepted checkout PlanFingerprint/PlanId: non-winner sources, publication,
/// subject/consent, complete owner selection, reversal proof, approved validity and search winner fence remain mandatory.</summary>
internal sealed record CampaignSelectedPlanMaterialReceipt(string CommitmentFingerprint, string SelectedEvidenceFingerprint,
    string InvocationBaselineFingerprint, CampaignPolicyIdentity Policy, CampaignRewardCurrency Currency,
    IReadOnlyList<CampaignCompositionCandidateId> CandidateIds, long RemainingDirectPayableMinor, bool HasGrant,
    CampaignSelectedCapacityPhasePreview Calculation);

internal sealed record CampaignSelectedPlanFenceResult(CampaignSelectedPlanFenceStatus Status,
    CampaignSelectedPlanFenceReason Reason, CampaignSelectedPlanMaterialReceipt? Receipt = null,
    CampaignSelectedCapacityPhaseReason? CapacityReason = null, CampaignSelectedCostPhaseReason? CostReason = null);
