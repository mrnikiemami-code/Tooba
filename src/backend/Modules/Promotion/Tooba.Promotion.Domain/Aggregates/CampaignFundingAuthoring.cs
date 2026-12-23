using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Campaign default or per-benefit override funding plan persisted in promotion.campaign_funding_plans.
/// Shares are stored in promotion.campaign_funding_allocations as integer basis points.
/// </summary>
public sealed class CampaignFundingPlan
{
    private CampaignFundingPlan() { }
    /// <summary>Stable plan identity.</summary>
    public Guid PlanId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>campaign_default | benefit_override.</summary>
    public string PlanScope { get; private set; } = "";
    /// <summary>Override target benefit; null for campaign default.</summary>
    public Guid? BenefitId { get; private set; }
    /// <summary>platform | seller | partner | shared.</summary>
    public string Mode { get; private set; } = "";
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Creates one funding plan header satisfying the frozen scope/target shape.</summary>
    public static CampaignFundingPlan Create(Guid revisionId, FundingPlanInput input, DateTimeOffset now)
    {
        if (revisionId == Guid.Empty || input.PlanId == Guid.Empty
            || input.PlanScope is not ("campaign_default" or "benefit_override")
            || input.Mode is not ("platform" or "seller" or "partner" or "shared"))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.PlanScope == "campaign_default" && input.BenefitId is not null)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.PlanScope == "benefit_override"
            && (input.BenefitId is null || input.BenefitId == Guid.Empty))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignFundingPlan
        {
            PlanId = input.PlanId, RevisionId = revisionId, PlanScope = input.PlanScope,
            BenefitId = input.BenefitId, Mode = input.Mode, CreatedAt = now, UpdatedAt = now,
        };
    }
}

/// <summary>Funding participant row with integer basis-point share.</summary>
public sealed class CampaignFundingAllocation
{
    private CampaignFundingAllocation() { }
    /// <summary>Stable allocation identity.</summary>
    public Guid AllocationId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning funding plan.</summary>
    public Guid PlanId { get; private set; }
    /// <summary>Allocation ordering inside the plan.</summary>
    public int AllocationOrder { get; private set; }
    /// <summary>platform | seller | partner.</summary>
    public string PartyType { get; private set; } = "";
    /// <summary>Party identity; nullable only where the role resolves contextually.</summary>
    public Guid? PartyId { get; private set; }
    /// <summary>Share in basis points 0..10000; stored without normalization or clamping.</summary>
    public int? ShareBps { get; private set; }

    /// <summary>Creates one funding allocation row.</summary>
    public static CampaignFundingAllocation Create(Guid revisionId, Guid planId, int order,
        FundingAllocationInput input)
    {
        if (revisionId == Guid.Empty || planId == Guid.Empty || input.AllocationId == Guid.Empty || order < 0
            || input.PartyType is not ("platform" or "seller" or "partner")
            || input.PartyId == Guid.Empty || input.ShareBps is < 0 or > 10000)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignFundingAllocation
        {
            AllocationId = input.AllocationId, RevisionId = revisionId, PlanId = planId,
            AllocationOrder = order, PartyType = input.PartyType, PartyId = input.PartyId,
            ShareBps = input.ShareBps,
        };
    }
}

/// <summary>
/// Legacy gift valuation row retained for historical contract revision reads and fingerprint
/// verification. New contracts bind gift rows directly to a reference Offer and record the
/// immutable financial commitment when the revision is confirmed.
/// </summary>
public sealed class CampaignGiftValuation
{
    private CampaignGiftValuation() { }
    /// <summary>Stable valuation identity.</summary>
    public Guid ValuationId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Benefit gift row when the valuation targets a benefit gift.</summary>
    public Guid? GiftItemId { get; private set; }
    /// <summary>Tier gift row when the valuation targets a tier gift.</summary>
    public Guid? TierGiftId { get; private set; }
    /// <summary>pending_supplier | valued | blocked.</summary>
    public string Status { get; private set; } = "";
    /// <summary>marketplace | supplier when valued.</summary>
    public string? Authority { get; private set; }
    /// <summary>Party identity of the valuation authority when resolved.</summary>
    public Guid? AuthorityPartyId { get; private set; }
    /// <summary>per_unit | per_package.</summary>
    public string? ValuationBasis { get; private set; }
    /// <summary>Approved economic value in minor units.</summary>
    public long? AmountMinor { get; private set; }
    /// <summary>ISO 4217 currency of the approved value.</summary>
    public string? Currency { get; private set; }
    /// <summary>Validity days when bounded.</summary>
    public int? ValidityDays { get; private set; }
    /// <summary>Supplier agreement or approval reference.</summary>
    public string? AgreementRef { get; private set; }
    /// <summary>Approval instant.</summary>
    public DateTimeOffset? ApprovedAt { get; private set; }
    /// <summary>Approving party identity.</summary>
    public Guid? ApprovedByPartyId { get; private set; }
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
}
