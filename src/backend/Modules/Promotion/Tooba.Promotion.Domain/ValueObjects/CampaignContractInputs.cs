namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Complete material terms of one S11 contract revision revision document.</summary>
public sealed record CampaignContractDocument(
    string Currency,
    DateTimeOffset? ParticipationDeadline,
    IReadOnlyList<BenefitInput> Benefits,
    IReadOnlyList<FundingPlanInput> FundingPlans,
    LimitsInput? Limits);

/// <summary>Authoring input for one typed benefit row and its owned children.</summary>
public sealed record BenefitInput(
    Guid BenefitId, string Form, string? Family, string? TierBasis, string? TierMode,
    short? QuantityPrecision, string? ReceiptMode, decimal? RepeatStep, int? RepeatCap,
    int? PercentageBps, long? AmountMinor, string? FixedMode, string? SetPriceVariant,
    Guid? BundleId, long? BundleRevision, string? BundleCompositionMode, int? ChooseNCount,
    long? BundlePriceMinor, int? ChooseCount, string? ShippingDiscountKind, string? ShippingMethodScope,
    int? ShippingPercentageBps, long? ShippingAmountMinor, short? CreditVersion, string? CreditKind,
    int? CreditPercentageBps, long? CreditAmountMinor, string? CreditExpiryKind, int? CreditExpiryDays,
    short? LoyaltyVersion, string? LoyaltyAwardMode, int? LoyaltyFixedPoints, long? LoyaltyIncrementMinor,
    int? LoyaltyPointsPerIncrement,
    IReadOnlyList<GiftRowInput> GiftItems,
    IReadOnlyList<SetPriceTargetInput> SetPriceTargets,
    IReadOnlyList<CombinationItemInput> CombinationItems,
    IReadOnlyList<string> ShippingMethods,
    IReadOnlyList<TierInput> Tiers,
    IReadOnlyList<BenefitCapInput> Caps,
    string? SetPriceScopeMode = null, string? SetPriceScopeBinding = null)
{
    /// <summary>Exact invariant readback of the repeat step.</summary>
    public string? RepeatStepExact => RepeatStep is { } step ? CampaignQuantity.ExactText(step) : null;
}

/// <summary>Authoring input for a typed Offer or Bundle gift row bound to a reference Offer.</summary>
public sealed record GiftRowInput(Guid RowId, string RowKind, Guid? OfferId, Guid? BundleId,
    long? BundleRevision, decimal Quantity)
{
    /// <summary>Exact invariant readback of the awarded quantity.</summary>
    public string QuantityExact => CampaignQuantity.ExactText(Quantity);
}

/// <summary>Authoring input for an explicit SetPrice unit target.</summary>
public sealed record SetPriceTargetInput(Guid TargetId, Guid? OfferId, long SpecialPriceMinor, string Currency,
    string? TargetKind = null, Guid? BundleId = null, long? BundleRevision = null);

/// <summary>Authoring input for one repeating-combination product requirement.</summary>
public sealed record CombinationItemInput(Guid CombinationItemId, Guid ProductId, int RequiredQuantity);

/// <summary>Authoring input for one tier and its components, gifts and caps.</summary>
public sealed record TierInput(Guid TierId, string Basis, decimal? QuantityFrom, decimal? QuantityTo,
    long? SpendFromMinor, long? SpendToMinor, IReadOnlyList<TierComponentInput> Components,
    IReadOnlyList<GiftRowInput> Gifts, IReadOnlyList<TierCapInput> Caps)
{
    /// <summary>Exact invariant readback of the inclusive lower bound.</summary>
    public string? QuantityFromExact => QuantityFrom is { } from ? CampaignQuantity.ExactText(from) : null;
    /// <summary>Exact invariant readback of the inclusive upper bound.</summary>
    public string? QuantityToExact => QuantityTo is { } to ? CampaignQuantity.ExactText(to) : null;
}

/// <summary>Authoring input for a per-tier percentage or fixed component.</summary>
public sealed record TierComponentInput(Guid ComponentId, string ComponentKind, int? PercentageBps,
    long? AmountMinor);

/// <summary>Authoring input for one per-benefit cap row.</summary>
public sealed record BenefitCapInput(Guid BenefitId, string Unit, long? CapAmount,
    decimal? QuantityAmount = null, short? QuantityPrecision = null)
{
    /// <summary>Exact invariant readback of the physical cap.</summary>
    public string? QuantityAmountExact => QuantityAmount is { } amount ? CampaignQuantity.ExactText(amount) : null;
}

/// <summary>Authoring input for one per-tier cap row.</summary>
public sealed record TierCapInput(Guid CapId, string TargetKind, Guid? ComponentId, Guid? TierGiftId,
    string Unit, long? CapAmount);

/// <summary>Authoring input for a campaign default or per-benefit override funding plan.</summary>
public sealed record FundingPlanInput(Guid PlanId, string PlanScope, Guid? BenefitId, string Mode,
    IReadOnlyList<FundingAllocationInput> Allocations);

/// <summary>Authoring input for one funding participant row.</summary>
public sealed record FundingAllocationInput(Guid AllocationId, string PartyType, Guid? PartyId, int? ShareBps);

/// <summary>Authoring input for limits version 2 and funder commitment caps.</summary>
public sealed record LimitsInput(string BudgetMode, long? BudgetCapMinor, int? MaxCampaignOrders,
    int? MaxUsesPerCustomer, string? PerCustomerPeriod, long? MaxMonetaryPerOrderMinor, string? ClaimPolicy,
    string? CouponCode, IReadOnlyList<FunderLimitInput> FunderLimits);

/// <summary>Authoring input for a funder commitment cap row.</summary>
public sealed record FunderLimitInput(Guid LimitId, string FunderKind, Guid? PartyId, long? CapMinor);
