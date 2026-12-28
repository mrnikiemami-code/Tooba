namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Independent dimensions. Only merchandise, shipping and deferred credit
/// count toward the per-order monetary cap. Gift cost is a separate funded expense;
/// points have no admitted monetary valuation.</summary>
public enum CampaignRewardCostDimension
{
    /// <summary>Direct merchandise discount.</summary>
    Merchandise,
    /// <summary>Customer shipping discount.</summary>
    Shipping,
    /// <summary>Deferred credit face value.</summary>
    DeferredCredit,
    /// <summary>Attributed gift expense.</summary>
    GiftCost,
    /// <summary>Integer points without monetary valuation.</summary>
    LoyaltyPoints,
}

/// <summary>Authored limits copied from the exact immutable terms. No usage counters,
/// consumed/reserved balance, remaining capacity, coupon text or claim authorization.</summary>
public sealed record CampaignRewardLimitMetadata(string BudgetMode, long? BudgetCapMinor,
    int? MaxCampaignOrders, int? MaxUsesPerCustomer, string? PerCustomerPeriod,
    long? MaxMonetaryPerOrderMinor, IReadOnlyList<FunderLimitInput> FunderLimits);

/// <summary>Authored limit metadata and unresolved admission gates.</summary>
public sealed record CampaignRewardLimitProposal(CampaignRewardScopeStamp Scope,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardLimitMetadata? Limits,
    IReadOnlyList<string> ExecutionGates);

/// <summary>A matched authored funder row, not remaining capacity. No row differs
/// from an explicit unlimited override (LimitId present and CapMinor null).</summary>
public sealed record CampaignRewardFunderLimitMatch(Guid? LimitId, long? CapMinor);

/// <summary>One selected-plan monetary dimension of a frozen benefit. This does not
/// carry a client-controlled divisibility flag; the policy derives protection from terms.</summary>
public sealed record CampaignRewardOrderCapDemand(Guid BenefitId, CampaignRewardCostDimension Dimension, long RequestedMinor);

/// <summary>Selected order cap authority.</summary>
public enum CampaignRewardOrderCapPolicyKind
{
    /// <summary>Authorized selected order is not established.</summary>
    Unproved,
    /// <summary>Server supplied the exact selected-plan order.</summary>
    AuthorizedSelectedOrder,
}

/// <summary>Future S14 server-only composition handoff. OrderedDemands is the exact
/// chosen plan order, not benefit enumeration/preview order. No winner selection here.</summary>
public sealed record CampaignRewardOrderCapSelection(CampaignRewardScopeStamp Scope, Guid SelectedPlanId,
    string SelectedPlanFingerprint, CampaignRewardOrderCapPolicyKind Policy,
    IReadOnlyList<CampaignRewardOrderCapDemand> OrderedDemands);

/// <summary>Selected-plan order-cap outcomes.</summary>
public enum CampaignRewardOrderCapStatus
{
    /// <summary>Terms or selected scope are invalid.</summary>
    Invalid,
    /// <summary>Selected-plan proof is missing.</summary>
    RequiresComposition,
    /// <summary>Requested amounts fit the cap.</summary>
    WithinCap,
    /// <summary>Calculated ceilings require benefit recomputation.</summary>
    RequiresRecalculation,
}

/// <summary>An allowed ceiling for full recomputation of this selected outcome. Not
/// an awarded line, changed special price, revised quantity, or funding claim.</summary>
public sealed record CampaignRewardOrderCapAllowance(Guid BenefitId, CampaignRewardCostDimension Dimension,
    long RequestedMinor, long CeilingMinor);

/// <summary>Selected-plan cap result and recomputation ceilings.</summary>
public sealed record CampaignRewardOrderCapProposal(CampaignRewardScopeStamp Scope, Guid? SelectedPlanId,
    string? SelectedPlanFingerprint, CampaignRewardOrderCapStatus Status, string Reason, long? OrderCapMinor,
    long? RequestedMinor, IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances, IReadOnlyList<string> ExecutionGates);
