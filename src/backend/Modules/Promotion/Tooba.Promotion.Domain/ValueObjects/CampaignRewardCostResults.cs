namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Per benefit, per dimension. Zero is known no cost (including a nonapplicable
/// dimension), null is unresolved. Never sum independent benefit vectors as a selected plan.</summary>
public sealed record CampaignRewardCostVector(long? MerchandiseMinor, long? ShippingMinor,
    long? GiftCostMinor, long? DeferredCreditMinor, long? LoyaltyPoints)
{
    /// <summary>نشان می‌دهد ارزش پولی حداقل یک بعد هنوز احراز نشده است.</summary>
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

/// <summary>وضعیت تأمین مالی پیشنهادی.</summary>
public enum CampaignRewardFundingStatus
{
    /// <summary>شواهد لازم برای تأمین مالی کافی نیست.</summary>
    Blocked,
    /// <summary>مزیت صفر نیازمند تأمین مالی نیست.</summary>
    NotRequiredForZeroAward,
    /// <summary>تأمین مالی محاسبه شده اما هنوز نهایی نیست.</summary>
    Provisional
}

/// <summary>Platform is the edition-specific role (null party ID by canonical contract),
/// not an inferred gift supplier. Seller and partner require actual nonempty party IDs.
/// Limit is authored metadata, never live remaining. Multiple rows for the same provider
/// must be combined once by S14 before enforcing its lifetime cap.</summary>
public sealed record CampaignRewardProvisionalFundingShare(CampaignRewardCostDimension Dimension,
    Guid PlanId, Guid AllocationId, int AllocationOrder, string PartyType, Guid? ProviderPartyId,
    Guid AttributedSellerPartyId, long Minor, CampaignRewardFunderLimitMatch Limit,
    Guid? GiftRowId = null, Guid? EffectiveCommitmentId = null, Guid? FrozenShareId = null);

/// <summary>نتیجه تأمین مالی موقت همراه با سهم‌ها و گیت‌های لازم.</summary>
public sealed record CampaignRewardProvisionalFunding(CampaignRewardFundingStatus Status, string Reason,
    Guid? PlanId, bool Marketplace, IReadOnlyList<CampaignRewardProvisionalFundingShare> Shares,
    IReadOnlyList<string> ExecutionGates);

/// <summary>One provisional independent benefit vector, never an admitted plan or combined
/// award. Positive points have no monetary cost estimate. S14 reconciles composition and claims.</summary>
public sealed record CampaignRewardCostProposal(CampaignRewardScopeStamp Scope, Guid BenefitId,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardCostVector Vector,
    IReadOnlyList<CampaignRewardCostPortion> Portions, CampaignRewardProvisionalFunding Funding)
{
    /// <summary>پیشنهاد مستقل نیازمند ترکیب و احراز نهایی است.</summary>
    public bool RequiresComposition => true;
}
