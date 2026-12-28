namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Per benefit, per dimension. Zero is known no cost (including a nonapplicable
/// dimension), null is unresolved. Never sum independent benefit vectors as a selected plan.</summary>
public sealed record CampaignRewardCostVector(long? MerchandiseMinor, long? ShippingMinor,
    long? GiftCostMinor, long? DeferredCreditMinor, long? LoyaltyPoints)
{
    /// <summary>True when monetary evidence is missing or points lack valuation.</summary>
    public bool MonetaryValuationUnproved => MerchandiseMinor is null || ShippingMinor is null
        || GiftCostMinor is null || DeferredCreditMinor is null || LoyaltyPoints is null or > 0;
}

/// <summary>Actual attributed monetary portion of an independent proposal. SellerPartyId
/// is the selling seller for merchandise, proved shipment attribution for shipping,
/// and the authorized supplier for gift cost. Gift and shipping retain exact owner evidence.</summary>
public sealed record CampaignRewardCostPortion(CampaignRewardCostDimension Dimension, long Minor,
    Guid SellerPartyId, Guid? LineId = null, Guid? PriceId = null, Guid? TierId = null,
    Guid? ComponentId = null, CampaignRewardShippingCharge? Shipping = null,
    CampaignRewardGiftAwardRow? Gift = null);

/// <summary>Provisional funding outcomes.</summary>
public enum CampaignRewardFundingStatus
{
    /// <summary>Required authority is unresolved.</summary>
    Blocked,
    /// <summary>Known zero award needs no funding.</summary>
    NotRequiredForZeroAward,
    /// <summary>Exact provisional shares are available but not admitted.</summary>
    Provisional,
}

/// <summary>Platform is the edition-specific role (null party ID by canonical contract),
/// not an inferred gift supplier. Seller and partner require actual nonempty party IDs.
/// Limit is authored metadata, never live remaining. Multiple rows for the same provider
/// must be combined once by S14 before enforcing its lifetime cap.</summary>
public sealed record CampaignRewardProvisionalFundingShare(CampaignRewardCostDimension Dimension,
    Guid PlanId, Guid AllocationId, int AllocationOrder, string PartyType, Guid? ProviderPartyId,
    Guid AttributedSellerPartyId, long Minor, CampaignRewardFunderLimitMatch Limit,
    Guid? GiftRowId = null, Guid? EffectiveCommitmentId = null, Guid? FrozenShareId = null);

/// <summary>Provisional funding status, attributed shares and unresolved execution gates.</summary>
public sealed record CampaignRewardProvisionalFunding(CampaignRewardFundingStatus Status, string Reason,
    Guid? PlanId, bool Marketplace, IReadOnlyList<CampaignRewardProvisionalFundingShare> Shares,
    IReadOnlyList<string> ExecutionGates);

/// <summary>One provisional independent benefit vector, never an admitted plan or combined
/// award. Positive points have no monetary cost estimate. S14 reconciles composition and claims.</summary>
public sealed record CampaignRewardCostProposal(CampaignRewardScopeStamp Scope, Guid BenefitId,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardCostVector Vector,
    IReadOnlyList<CampaignRewardCostPortion> Portions, CampaignRewardProvisionalFunding Funding)
{
    /// <summary>True because the independent proposal is not an admitted selected plan.</summary>
    public bool RequiresComposition => true;
}
