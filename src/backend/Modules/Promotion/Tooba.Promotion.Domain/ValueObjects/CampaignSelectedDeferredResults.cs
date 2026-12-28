using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

// Invocation-local arithmetic only. The final plan identity is created after funding and all other fences.
internal sealed record CampaignRewardNetAmounts(long BaseMinor, long DirectDiscountMinor, long NetMinor,
    IReadOnlyList<CampaignRewardNetMerchandiseLine> Lines);

internal sealed record CampaignSelectedCreditDemand(long RequestedMinor, long? BenefitCapMinor,
    long? CampaignOrderCapMinor, string ExpiryKind, int? ExpiryDays);

internal sealed record CampaignSelectedCreditAward(CampaignSelectedCreditDemand Demand, long AwardMinor,
    long? OrderCapAllowanceMinor);

internal sealed record CampaignSelectedLoyaltyAward(long AwardPoints, long? CompletedIncrements, long? PointsCap,
    CampaignRewardLoyaltyFundingStatus FundingStatus);

internal sealed record CampaignSelectedDeferredGrantBinding(Guid BenefitId, CampaignCompositionResourceKey Key, string ProofReference);

/// <summary>Owner-bound grant resources, not a S13 proposal or client-controlled key.
/// Actual posting/valuation and versioned capacity remain gated.</summary>
internal sealed record CampaignSelectedDeferredOwnerEvidence(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint, CampaignPolicyIdentity Policy,
    int SalesChannel, bool GrantBindingsComplete, IReadOnlyList<CampaignSelectedDeferredGrantBinding> GrantBindings);

internal sealed record CampaignSelectedDeferredDraft(CampaignSelectedBenefitId Id, BenefitInput Benefit, CampaignRewardScopeStamp Scope,
    CampaignRewardNetAmounts Net, CampaignSelectedCreditDemand? Credit, CampaignSelectedLoyaltyAward? Loyalty);

internal sealed record CampaignSelectedDeferredStep(CampaignSelectedBenefitId Id, CampaignRewardScopeStamp Scope,
    CampaignRewardNetAmounts Net, CampaignSelectedCreditAward? Credit, CampaignSelectedLoyaltyAward? Loyalty,
    IReadOnlyList<CampaignSelectedQuantitySlice> GrantSlices);

internal sealed record CampaignSelectedOrderCapEvaluation(CampaignRewardOrderCapStatus Status, string Reason,
    long? OrderCapMinor, long? RequestedMinor, IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances);

internal sealed record CampaignSelectedOrderCapReceipt(CampaignCompositionCandidateId CandidateId, long? LimitMinor,
    long RequestedMinor, long AwardedMinor, bool CreditRecalculated, IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances,
    bool DirectRecalculated = false, IReadOnlyList<CampaignRewardOrderCapDemand>? FinalAwards = null);

internal enum CampaignSelectedDeferredPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedDeferredPhaseReason
{
    ShippingStageBlocked, UnprovedDeferredNet, UnprovedDeferredEvidence, DeferredTermsUnproved, MissingGateEvidence,
    OrderCapUnproved, OrderCapRecalculationUnproved, GrantResourceUnproved, BenefitCoverageUnproved,
    InvariantClaimsUnproved, ResourceExhausted, Prepared, InternalReplayRequired
}

/// <summary>All authored benefit arithmetic and aggregate caps reconciled for supported cases.
/// Not a final economic alternative, cost/funding, capacity or commitment.</summary>
internal sealed record CampaignSelectedDeferredPhasePreview(CampaignSelectedShippingPhasePreview ShippingPhase,
    IReadOnlyList<CampaignSelectedDeferredStep> Deferred, IReadOnlyList<CampaignSelectedOrderCapReceipt> OrderCaps);

internal sealed record CampaignSelectedDeferredPhaseResult(CampaignSelectedDeferredPhaseStatus Status,
    CampaignSelectedDeferredPhaseReason Reason, CampaignSelectedDeferredPhasePreview? Preview = null,
    CampaignSelectedShippingPhaseReason? ShippingReason = null, CampaignSelectedGiftPhaseReason? GiftReason = null,
    CampaignSelectedMerchandiseStageReason? MerchandiseReason = null);
