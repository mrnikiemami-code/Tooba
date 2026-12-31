using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

internal enum CampaignSelectedPlanFenceStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedPlanFenceReason { CapacityStageBlocked, MaterialUnproved, ResourceExhausted, Prepared, PayableFloorExceeded }

/// <summary>Immutable invocation-local material hashes from actual selected arithmetic.
/// CommitmentFingerprint describes actual economic obligations (search tie identity).
/// SelectedEvidenceFingerprint additionally binds every selected revision and verified gate, including zero-award
/// candidates. Neither is the accepted checkout PlanFingerprint/PlanId: non-winner sources, publication,
/// subject/consent, complete owner selection, reversal proof, approved validity and search winner fence remain mandatory.</summary>
public sealed record CampaignSelectedPlanMaterialReceipt
{
    internal CampaignSelectedPlanMaterialReceipt(string CommitmentFingerprint, string SelectedEvidenceFingerprint,
        string InvocationBaselineFingerprint, CampaignPolicyIdentity Policy, CampaignRewardCurrency Currency,
        IReadOnlyList<CampaignCompositionCandidateId> CandidateIds, long RemainingDirectPayableMinor, bool HasGrant,
        CampaignSelectedCapacityPhasePreview Calculation)
    {
        this.CommitmentFingerprint = CommitmentFingerprint;
        this.SelectedEvidenceFingerprint = SelectedEvidenceFingerprint;
        this.InvocationBaselineFingerprint = InvocationBaselineFingerprint;
        this.Policy = Policy;
        this.Currency = Currency;
        this.CandidateIds = CandidateIds;
        this.RemainingDirectPayableMinor = RemainingDirectPayableMinor;
        this.HasGrant = HasGrant;
        this.Calculation = Calculation;
    }

    /// <summary>Domain-calculated commitment fingerprint.</summary>
    public string CommitmentFingerprint { get; internal init; }

    /// <summary>Domain-calculated selected evidence fingerprint.</summary>
    public string SelectedEvidenceFingerprint { get; internal init; }

    /// <summary>Domain-calculated invocation baseline fingerprint.</summary>
    public string InvocationBaselineFingerprint { get; internal init; }

    /// <summary>Domain-calculated policy.</summary>
    public CampaignPolicyIdentity Policy { get; internal init; }

    /// <summary>Domain-calculated currency.</summary>
    public CampaignRewardCurrency Currency { get; internal init; }

    /// <summary>Domain-calculated candidate ids.</summary>
    public IReadOnlyList<CampaignCompositionCandidateId> CandidateIds { get; internal init; }

    /// <summary>Domain-calculated remaining direct payable minor.</summary>
    public long RemainingDirectPayableMinor { get; internal init; }

    /// <summary>Domain-calculated has grant.</summary>
    public bool HasGrant { get; internal init; }

    /// <summary>Domain-calculated calculation.</summary>
    public CampaignSelectedCapacityPhasePreview Calculation { get; internal init; }
}

internal sealed record CampaignSelectedPlanFenceResult(CampaignSelectedPlanFenceStatus Status,
    CampaignSelectedPlanFenceReason Reason, CampaignSelectedPlanMaterialReceipt? Receipt = null,
    CampaignSelectedCapacityPhaseReason? CapacityReason = null, CampaignSelectedCostPhaseReason? CostReason = null);
