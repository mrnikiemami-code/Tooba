namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Independent dimensions. Only merchandise, shipping and deferred credit
/// count toward the per-order monetary cap. Gift cost is a separate funded expense;
/// points have no admitted monetary valuation.</summary>
public enum CampaignRewardCostDimension
{
    /// <summary>Direct merchandise discount cost.</summary>
    Merchandise,
    /// <summary>Shipping discount cost.</summary>
    Shipping,
    /// <summary>Deferred credit cost.</summary>
    DeferredCredit,
    /// <summary>Gift cost funded separately.</summary>
    GiftCost,
    /// <summary>Loyalty points without an admitted monetary valuation.</summary>
    LoyaltyPoints
}

/// <summary>Authored limits copied from the exact immutable terms. No usage counters,
/// consumed/reserved balance, remaining capacity, coupon text or claim authorization.</summary>
public sealed record CampaignRewardLimitMetadata(string BudgetMode, long? BudgetCapMinor,
    int? MaxCampaignOrders, int? MaxUsesPerCustomer, string? PerCustomerPeriod,
    long? MaxMonetaryPerOrderMinor, IReadOnlyList<FunderLimitInput> FunderLimits);

/// <summary>Projected authored limits for one exact scope.</summary>
public sealed record CampaignRewardLimitProposal(CampaignRewardScopeStamp Scope,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardLimitMetadata? Limits,
    IReadOnlyList<string> ExecutionGates);

/// <summary>A matched authored funder row, not remaining capacity. No row differs
/// from an explicit unlimited override (LimitId present and CapMinor null).</summary>
public sealed record CampaignRewardFunderLimitMatch(Guid? LimitId, long? CapMinor);

/// <summary>One selected-plan monetary dimension of a frozen benefit. This does not
/// carry a client-controlled divisibility flag; the policy derives protection from terms.</summary>
public sealed record CampaignRewardOrderCapDemand(Guid BenefitId, CampaignRewardCostDimension Dimension, long RequestedMinor);

/// <summary>Proof level of the selected-plan order-cap policy.</summary>
public enum CampaignRewardOrderCapPolicyKind
{
    /// <summary>The selected-plan policy is not proven.</summary>
    Unproved,
    /// <summary>The selected plan order is authorized for cap evaluation.</summary>
    AuthorizedSelectedOrder
}

/// <summary>Future S14 server-only composition handoff. OrderedDemands is the exact
/// chosen plan order, not benefit enumeration/preview order. No winner selection here.</summary>
public sealed record CampaignRewardOrderCapSelection(CampaignRewardScopeStamp Scope, Guid SelectedPlanId,
    string SelectedPlanFingerprint, CampaignRewardOrderCapPolicyKind Policy,
    IReadOnlyList<CampaignRewardOrderCapDemand> OrderedDemands);

/// <summary>Outcome of evaluating the per-order monetary cap.</summary>
public enum CampaignRewardOrderCapStatus
{
    /// <summary>The terms or selected demand are invalid.</summary>
    Invalid,
    /// <summary>Composition or protected-application resolution is required.</summary>
    RequiresComposition,
    /// <summary>All selected demands are within the authored cap.</summary>
    WithinCap,
    /// <summary>Allowances were reduced and the selected plan must be recalculated.</summary>
    RequiresRecalculation
}

/// <summary>An allowed ceiling for full recomputation of this selected outcome. Not
/// an awarded line, changed special price, revised quantity, or funding claim.</summary>
public sealed record CampaignRewardOrderCapAllowance(Guid BenefitId, CampaignRewardCostDimension Dimension,
    long RequestedMinor, long CeilingMinor);

/// <summary>Order-cap evaluation and allowable ceilings for the selected plan.</summary>
public sealed record CampaignRewardOrderCapProposal(CampaignRewardScopeStamp Scope, Guid? SelectedPlanId,
    string? SelectedPlanFingerprint, CampaignRewardOrderCapStatus Status, string Reason, long? OrderCapMinor,
    long? RequestedMinor, IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances, IReadOnlyList<string> ExecutionGates);
