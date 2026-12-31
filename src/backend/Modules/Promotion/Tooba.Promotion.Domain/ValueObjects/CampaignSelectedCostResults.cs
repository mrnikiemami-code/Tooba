using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Read-only Domain calculation material for benefit cost; not an independent economic authorization.</summary>
public sealed record CampaignSelectedBenefitCost
{
    internal CampaignSelectedBenefitCost(CampaignSelectedBenefitId Id, CampaignRewardCostVector Vector,
        IReadOnlyList<CampaignRewardCostPortion> Portions)
    {
        this.Id = Id;
        this.Vector = Vector;
        this.Portions = Portions;
    }

    /// <summary>Domain-calculated id.</summary>
    public CampaignSelectedBenefitId Id { get; internal init; }

    /// <summary>Domain-calculated vector.</summary>
    public CampaignRewardCostVector Vector { get; internal init; }

    /// <summary>Domain-calculated portions.</summary>
    public IReadOnlyList<CampaignRewardCostPortion> Portions { get; internal init; }
}

/// <summary>Owner evidence for authored funding and partner registry, bound to the
/// current verified budget gate. Registry eligibility is NOT partner economic admission.</summary>
public sealed record CampaignSelectedFundingOwnerEvidence(CampaignCompositionCandidateId Id, long CommercialRevision,
    string TermsFingerprint, string PayloadHash, CampaignPolicyScope Scope, Guid CartId, int CartVersion,
    DateTimeOffset EvaluatedAt, CampaignRewardCurrency Currency, string BaselineFingerprint, CampaignPolicyIdentity Policy,
    int SalesChannel, string FundingProofReference, IReadOnlyList<Guid> EligiblePartnerIds);

/// <summary>Read-only Domain calculation material for benefit funding; not an independent economic authorization.</summary>
public sealed record CampaignSelectedBenefitFunding
{
    internal CampaignSelectedBenefitFunding(CampaignSelectedBenefitCost Cost, CampaignRewardProvisionalFunding Funding,
        FundingPlanInput AuthoredPlan)
    {
        this.Cost = Cost;
        this.Funding = Funding;
        this.AuthoredPlan = AuthoredPlan;
    }

    /// <summary>Domain-calculated cost.</summary>
    public CampaignSelectedBenefitCost Cost { get; internal init; }

    /// <summary>Domain-calculated funding.</summary>
    public CampaignRewardProvisionalFunding Funding { get; internal init; }

    /// <summary>Domain-calculated authored plan.</summary>
    public FundingPlanInput AuthoredPlan { get; internal init; }
}

/// <summary>Read-only Domain calculation material for funder cost; not an independent economic authorization.</summary>
public sealed record CampaignSelectedFunderCost
{
    internal CampaignSelectedFunderCost(string PartyType, Guid? ProviderPartyId, long Minor,
        CampaignRewardFunderLimitMatch AuthoredLimit)
    {
        this.PartyType = PartyType;
        this.ProviderPartyId = ProviderPartyId;
        this.Minor = Minor;
        this.AuthoredLimit = AuthoredLimit;
    }

    /// <summary>Domain-calculated party type.</summary>
    public string PartyType { get; internal init; }

    /// <summary>Domain-calculated provider party id.</summary>
    public Guid? ProviderPartyId { get; internal init; }

    /// <summary>Domain-calculated minor.</summary>
    public long Minor { get; internal init; }

    /// <summary>Domain-calculated authored limit.</summary>
    public CampaignRewardFunderLimitMatch AuthoredLimit { get; internal init; }
}

/// <summary>Actual cost of the selected campaign and combined authored limit checks.
/// No live usage, owner version, reservation or capacity key is inferred from these amounts.</summary>
public sealed record CampaignSelectedCampaignFunding
{
    internal CampaignSelectedCampaignFunding(CampaignCompositionCandidateId Id, long TotalCostMinor,
        CampaignRewardLimitMetadata Limits, IReadOnlyList<CampaignSelectedBenefitFunding> Benefits,
        IReadOnlyList<CampaignSelectedFunderCost> Funders)
    {
        this.Id = Id;
        this.TotalCostMinor = TotalCostMinor;
        this.Limits = Limits;
        this.Benefits = Benefits;
        this.Funders = Funders;
    }

    /// <summary>Domain-calculated id.</summary>
    public CampaignCompositionCandidateId Id { get; internal init; }

    /// <summary>Domain-calculated total cost minor.</summary>
    public long TotalCostMinor { get; internal init; }

    /// <summary>Domain-calculated limits.</summary>
    public CampaignRewardLimitMetadata Limits { get; internal init; }

    /// <summary>Domain-calculated benefits.</summary>
    public IReadOnlyList<CampaignSelectedBenefitFunding> Benefits { get; internal init; }

    /// <summary>Domain-calculated funders.</summary>
    public IReadOnlyList<CampaignSelectedFunderCost> Funders { get; internal init; }
}

internal enum CampaignSelectedCostPhaseStatus { IncompleteFacts, PolicyBlocked, ChoiceRequired, ResourceLimit, Prepared }

internal enum CampaignSelectedCostPhaseReason
{
    DeferredStageBlocked, CostAttributionUnproved, FundingOwnerUnproved, FundingUnproved, PointsValuationUnproved,
    AuthoredBudgetExceeded, AuthoredFunderLimitExceeded, FundingTotalUnproved, ResourceExhausted, Prepared
}

/// <summary>Actual selected arithmetic and provisional funding; not a final economic plan.
/// Versioned capacity, publication, consent, final material and atomic claim are still mandatory.</summary>
public sealed record CampaignSelectedCostPhasePreview
{
    internal CampaignSelectedCostPhasePreview(CampaignSelectedDeferredPhasePreview Calculation,
        IReadOnlyList<CampaignSelectedCampaignFunding> Campaigns, long TotalCostMinor)
    {
        this.Calculation = Calculation;
        this.Campaigns = Campaigns;
        this.TotalCostMinor = TotalCostMinor;
    }

    /// <summary>Domain-calculated calculation.</summary>
    public CampaignSelectedDeferredPhasePreview Calculation { get; internal init; }

    /// <summary>Domain-calculated campaigns.</summary>
    public IReadOnlyList<CampaignSelectedCampaignFunding> Campaigns { get; internal init; }

    /// <summary>Domain-calculated total cost minor.</summary>
    public long TotalCostMinor { get; internal init; }
}

internal sealed record CampaignSelectedCostPhaseResult(CampaignSelectedCostPhaseStatus Status,
    CampaignSelectedCostPhaseReason Reason, CampaignSelectedCostPhasePreview? Preview = null,
    CampaignSelectedDeferredPhaseReason? DeferredReason = null, string? FundingReason = null);
