using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

// Invocation-local arithmetic only. The final plan identity is created after funding and all other fences.
/// <summary>Read-only Domain calculation material for reward net amounts; not an independent economic authorization.</summary>
public sealed record CampaignRewardNetAmounts
{
    internal CampaignRewardNetAmounts(long BaseMinor, long DirectDiscountMinor, long NetMinor,
        IReadOnlyList<CampaignRewardNetMerchandiseLine> Lines)
    {
        this.BaseMinor = BaseMinor;
        this.DirectDiscountMinor = DirectDiscountMinor;
        this.NetMinor = NetMinor;
        this.Lines = Lines;
    }

    /// <summary>Domain-calculated base minor.</summary>
    public long BaseMinor { get; internal init; }

    /// <summary>Domain-calculated direct discount minor.</summary>
    public long DirectDiscountMinor { get; internal init; }

    /// <summary>Domain-calculated net minor.</summary>
    public long NetMinor { get; internal init; }

    /// <summary>Domain-calculated lines.</summary>
    public IReadOnlyList<CampaignRewardNetMerchandiseLine> Lines { get; internal init; }
}

/// <summary>Read-only Domain calculation material for credit demand; not an independent economic authorization.</summary>
public sealed record CampaignSelectedCreditDemand
{
    internal CampaignSelectedCreditDemand(long RequestedMinor, long? BenefitCapMinor,
        long? CampaignOrderCapMinor, string ExpiryKind, int? ExpiryDays)
    {
        this.RequestedMinor = RequestedMinor;
        this.BenefitCapMinor = BenefitCapMinor;
        this.CampaignOrderCapMinor = CampaignOrderCapMinor;
        this.ExpiryKind = ExpiryKind;
        this.ExpiryDays = ExpiryDays;
    }

    /// <summary>Domain-calculated requested minor.</summary>
    public long RequestedMinor { get; internal init; }

    /// <summary>Domain-calculated benefit cap minor.</summary>
    public long? BenefitCapMinor { get; internal init; }

    /// <summary>Domain-calculated campaign order cap minor.</summary>
    public long? CampaignOrderCapMinor { get; internal init; }

    /// <summary>Domain-calculated expiry kind.</summary>
    public string ExpiryKind { get; internal init; }

    /// <summary>Domain-calculated expiry days.</summary>
    public int? ExpiryDays { get; internal init; }
}

/// <summary>Read-only Domain calculation material for credit award; not an independent economic authorization.</summary>
public sealed record CampaignSelectedCreditAward
{
    internal CampaignSelectedCreditAward(CampaignSelectedCreditDemand Demand, long AwardMinor,
        long? OrderCapAllowanceMinor)
    {
        this.Demand = Demand;
        this.AwardMinor = AwardMinor;
        this.OrderCapAllowanceMinor = OrderCapAllowanceMinor;
    }

    /// <summary>Domain-calculated demand.</summary>
    public CampaignSelectedCreditDemand Demand { get; internal init; }

    /// <summary>Domain-calculated award minor.</summary>
    public long AwardMinor { get; internal init; }

    /// <summary>Domain-calculated order cap allowance minor.</summary>
    public long? OrderCapAllowanceMinor { get; internal init; }
}

/// <summary>Read-only Domain calculation material for loyalty award; not an independent economic authorization.</summary>
public sealed record CampaignSelectedLoyaltyAward
{
    internal CampaignSelectedLoyaltyAward(long AwardPoints, long? CompletedIncrements, long? PointsCap,
        CampaignRewardLoyaltyFundingStatus FundingStatus)
    {
        this.AwardPoints = AwardPoints;
        this.CompletedIncrements = CompletedIncrements;
        this.PointsCap = PointsCap;
        this.FundingStatus = FundingStatus;
    }

    /// <summary>Domain-calculated award points.</summary>
    public long AwardPoints { get; internal init; }

    /// <summary>Domain-calculated completed increments.</summary>
    public long? CompletedIncrements { get; internal init; }

    /// <summary>Domain-calculated points cap.</summary>
    public long? PointsCap { get; internal init; }

    /// <summary>Domain-calculated funding status.</summary>
    public CampaignRewardLoyaltyFundingStatus FundingStatus { get; internal init; }
}

/// <summary>Owner-read binding between a deferred benefit and its grant resource.</summary>
public sealed record CampaignSelectedDeferredGrantBinding(Guid BenefitId, CampaignCompositionResourceKey Key, string ProofReference);

/// <summary>Owner-bound grant resources, not a S13 proposal or client-controlled key.
/// Actual posting/valuation and versioned capacity remain gated.</summary>
public sealed record CampaignSelectedDeferredOwnerEvidence(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint, CampaignPolicyIdentity Policy,
    int SalesChannel, bool GrantBindingsComplete, IReadOnlyList<CampaignSelectedDeferredGrantBinding> GrantBindings);

internal sealed record CampaignSelectedDeferredDraft(CampaignSelectedBenefitId Id, BenefitInput Benefit, CampaignRewardScopeStamp Scope,
    CampaignRewardNetAmounts Net, CampaignSelectedCreditDemand? Credit, CampaignSelectedLoyaltyAward? Loyalty);

/// <summary>Read-only Domain calculation material for deferred step; not an independent economic authorization.</summary>
public sealed record CampaignSelectedDeferredStep
{
    internal CampaignSelectedDeferredStep(CampaignSelectedBenefitId Id, CampaignRewardScopeStamp Scope,
        CampaignRewardNetAmounts Net, CampaignSelectedCreditAward? Credit, CampaignSelectedLoyaltyAward? Loyalty,
        IReadOnlyList<CampaignSelectedQuantitySlice> GrantSlices)
    {
        this.Id = Id;
        this.Scope = Scope;
        this.Net = Net;
        this.Credit = Credit;
        this.Loyalty = Loyalty;
        this.GrantSlices = GrantSlices;
    }

    /// <summary>Domain-calculated id.</summary>
    public CampaignSelectedBenefitId Id { get; internal init; }

    /// <summary>Domain-calculated scope.</summary>
    public CampaignRewardScopeStamp Scope { get; internal init; }

    /// <summary>Domain-calculated net.</summary>
    public CampaignRewardNetAmounts Net { get; internal init; }

    /// <summary>Domain-calculated credit.</summary>
    public CampaignSelectedCreditAward? Credit { get; internal init; }

    /// <summary>Domain-calculated loyalty.</summary>
    public CampaignSelectedLoyaltyAward? Loyalty { get; internal init; }

    /// <summary>Domain-calculated grant slices.</summary>
    public IReadOnlyList<CampaignSelectedQuantitySlice> GrantSlices { get; internal init; }
}

internal sealed record CampaignSelectedOrderCapEvaluation(CampaignRewardOrderCapStatus Status, string Reason,
    long? OrderCapMinor, long? RequestedMinor, IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances);

/// <summary>Read-only Domain calculation material for order cap receipt; not an independent economic authorization.</summary>
public sealed record CampaignSelectedOrderCapReceipt
{
    internal CampaignSelectedOrderCapReceipt(CampaignCompositionCandidateId CandidateId, long? LimitMinor,
        long RequestedMinor, long AwardedMinor, bool CreditRecalculated, IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances,
        bool DirectRecalculated = false, IReadOnlyList<CampaignRewardOrderCapDemand>? FinalAwards = null)
    {
        this.CandidateId = CandidateId;
        this.LimitMinor = LimitMinor;
        this.RequestedMinor = RequestedMinor;
        this.AwardedMinor = AwardedMinor;
        this.CreditRecalculated = CreditRecalculated;
        this.Allowances = Allowances;
        this.DirectRecalculated = DirectRecalculated;
        this.FinalAwards = FinalAwards;
    }

    /// <summary>Domain-calculated candidate id.</summary>
    public CampaignCompositionCandidateId CandidateId { get; internal init; }

    /// <summary>Domain-calculated limit minor.</summary>
    public long? LimitMinor { get; internal init; }

    /// <summary>Domain-calculated requested minor.</summary>
    public long RequestedMinor { get; internal init; }

    /// <summary>Domain-calculated awarded minor.</summary>
    public long AwardedMinor { get; internal init; }

    /// <summary>Domain-calculated credit recalculated.</summary>
    public bool CreditRecalculated { get; internal init; }

    /// <summary>Domain-calculated allowances.</summary>
    public IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances { get; internal init; }

    /// <summary>Domain-calculated direct recalculated.</summary>
    public bool DirectRecalculated { get; internal init; }

    /// <summary>Domain-calculated final awards.</summary>
    public IReadOnlyList<CampaignRewardOrderCapDemand>? FinalAwards { get; internal init; }
}

internal enum CampaignSelectedDeferredPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedDeferredPhaseReason
{
    ShippingStageBlocked, UnprovedDeferredNet, UnprovedDeferredEvidence, DeferredTermsUnproved, MissingGateEvidence,
    OrderCapUnproved, OrderCapRecalculationUnproved, GrantResourceUnproved, BenefitCoverageUnproved,
    InvariantClaimsUnproved, ResourceExhausted, Prepared, InternalReplayRequired
}

/// <summary>All authored benefit arithmetic and aggregate caps reconciled for supported cases.
/// Not a final economic alternative, cost/funding, capacity or commitment.</summary>
public sealed record CampaignSelectedDeferredPhasePreview
{
    internal CampaignSelectedDeferredPhasePreview(CampaignSelectedShippingPhasePreview ShippingPhase,
        IReadOnlyList<CampaignSelectedDeferredStep> Deferred, IReadOnlyList<CampaignSelectedOrderCapReceipt> OrderCaps)
    {
        this.ShippingPhase = ShippingPhase;
        this.Deferred = Deferred;
        this.OrderCaps = OrderCaps;
    }

    /// <summary>Domain-calculated shipping phase.</summary>
    public CampaignSelectedShippingPhasePreview ShippingPhase { get; internal init; }

    /// <summary>Domain-calculated deferred.</summary>
    public IReadOnlyList<CampaignSelectedDeferredStep> Deferred { get; internal init; }

    /// <summary>Domain-calculated order caps.</summary>
    public IReadOnlyList<CampaignSelectedOrderCapReceipt> OrderCaps { get; internal init; }
}

internal sealed record CampaignSelectedDeferredPhaseResult(CampaignSelectedDeferredPhaseStatus Status,
    CampaignSelectedDeferredPhaseReason Reason, CampaignSelectedDeferredPhasePreview? Preview = null,
    CampaignSelectedShippingPhaseReason? ShippingReason = null, CampaignSelectedGiftPhaseReason? GiftReason = null,
    CampaignSelectedMerchandiseStageReason? MerchandiseReason = null);
