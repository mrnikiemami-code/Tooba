namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Typed S11 benefit row persisted in promotion.campaign_benefits. Covers the nine approved benefit
/// families as a single form and the tiered receipt form (form=tiered, family=null).
/// </summary>
public sealed class CampaignBenefit
{
    private CampaignBenefit() { }

    /// <summary>Stable benefit identity within the revision.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Deterministic ordering inside the revision.</summary>
    public int BenefitOrder { get; private set; }
    /// <summary>single | tiered.</summary>
    public string Form { get; private set; } = "";
    /// <summary>One of the nine approved families for single form; null for tiered form.</summary>
    public string? Family { get; private set; }
    /// <summary>quantity | spend for tiered form; null for single.</summary>
    public string? TierBasis { get; private set; }
    /// <summary>final | cumulative for tiered form; marginal stays gated.</summary>
    public string? TierMode { get; private set; }
    /// <summary>Authoritative aggregate quantity precision 0..9 for quantity-tiered benefits.</summary>
    public short? QuantityPrecision { get; private set; }
    /// <summary>once | repeating.</summary>
    public string? ReceiptMode { get; private set; }
    /// <summary>Completed eligible paid quantity per repetition when repeating.</summary>
    public decimal? RepeatStep { get; private set; }
    /// <summary>Optional repetition cap.</summary>
    public int? RepeatCap { get; private set; }
    /// <summary>PercentageOff rate in basis points 0..10000.</summary>
    public int? PercentageBps { get; private set; }
    /// <summary>FixedAmountOff amount in campaign currency minor units.</summary>
    public long? AmountMinor { get; private set; }
    /// <summary>total | per_unit | repeating_combination.</summary>
    public string? FixedMode { get; private set; }
    /// <summary>unit | bundle for SetPrice.</summary>
    public string? SetPriceVariant { get; private set; }
    /// <summary>Catalog-owned bundle identity for SetPrice bundle variant.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Immutable Catalog bundle revision.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>fixed_all_of | choose_n (choose_n stays gated).</summary>
    public string? BundleCompositionMode { get; private set; }
    /// <summary>Gated choose-N count.</summary>
    public int? ChooseNCount { get; private set; }
    /// <summary>Bundle special price in minor units.</summary>
    public long? BundlePriceMinor { get; private set; }
    /// <summary>GiftChoice fixed choose count (always 1).</summary>
    public int? ChooseCount { get; private set; }
    /// <summary>free | percentage | fixed.</summary>
    public string? ShippingDiscountKind { get; private set; }
    /// <summary>all_authorized | selected.</summary>
    public string? ShippingMethodScope { get; private set; }
    /// <summary>Shipping percentage rate in basis points.</summary>
    public int? ShippingPercentageBps { get; private set; }
    /// <summary>Shipping fixed amount in minor units.</summary>
    public long? ShippingAmountMinor { get; private set; }
    /// <summary>Cashback credit version (2).</summary>
    public short? CreditVersion { get; private set; }
    /// <summary>percentage | fixed for cashback.</summary>
    public string? CreditKind { get; private set; }
    /// <summary>Cashback percentage rate in basis points.</summary>
    public int? CreditPercentageBps { get; private set; }
    /// <summary>Cashback fixed amount in minor units.</summary>
    public long? CreditAmountMinor { get; private set; }
    /// <summary>never | days.</summary>
    public string? CreditExpiryKind { get; private set; }
    /// <summary>Credit expiry days measured from release.</summary>
    public int? CreditExpiryDays { get; private set; }
    /// <summary>LoyaltyPoints version (2).</summary>
    public short? LoyaltyVersion { get; private set; }
    /// <summary>fixed | per_spend_increment.</summary>
    public string? LoyaltyAwardMode { get; private set; }
    /// <summary>Fixed loyalty points awarded once.</summary>
    public int? LoyaltyFixedPoints { get; private set; }
    /// <summary>Spend increment in minor units for per_spend_increment mode.</summary>
    public long? LoyaltyIncrementMinor { get; private set; }
    /// <summary>Points per completed increment.</summary>
    public int? LoyaltyPointsPerIncrement { get; private set; }
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
}

/// <summary>Typed Offer or Bundle gift row persisted in promotion.campaign_benefit_gift_items.</summary>
public sealed class CampaignBenefitGiftItem
{
    private CampaignBenefitGiftItem() { }
    /// <summary>Stable gift row identity.</summary>
    public Guid GiftItemId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Row ordering inside the benefit.</summary>
    public int RowOrder { get; private set; }
    /// <summary>offer | bundle.</summary>
    public string RowKind { get; private set; } = "";
    /// <summary>Offer identity for row_kind=offer.</summary>
    public Guid? OfferId { get; private set; }
    /// <summary>Bundle identity for row_kind=bundle.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Immutable bundle revision for row_kind=bundle.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>Gift quantity (positive, trusted precision).</summary>
    public decimal Quantity { get; private set; }
    /// <summary>Authorized supplier Party when resolved.</summary>
    public Guid? SupplierPartyId { get; private set; }
}

/// <summary>Explicit Offer special-price target for SetPrice unit variant.</summary>
public sealed class CampaignBenefitSetPriceTarget
{
    private CampaignBenefitSetPriceTarget() { }
    /// <summary>Stable target identity.</summary>
    public Guid TargetId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning SetPrice benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Explicit priceable Offer identity.</summary>
    public Guid OfferId { get; private set; }
    /// <summary>Special price strictly below current price in minor units.</summary>
    public long SpecialPriceMinor { get; private set; }
    /// <summary>ISO 4217 currency of the special price.</summary>
    public string Currency { get; private set; } = "";
    /// <summary>Target ordering inside the benefit.</summary>
    public int TargetOrder { get; private set; }
}

/// <summary>Configured eligible product quantity for repeating-combination FixedAmountOff.</summary>
public sealed class CampaignBenefitCombinationItem
{
    private CampaignBenefitCombinationItem() { }
    /// <summary>Stable combination row identity.</summary>
    public Guid CombinationItemId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning FixedAmountOff benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Eligible Catalog product identity.</summary>
    public Guid ProductId { get; private set; }
    /// <summary>Required quantity per complete composition.</summary>
    public int RequiredQuantity { get; private set; }
    /// <summary>Row ordering inside the benefit.</summary>
    public int ItemOrder { get; private set; }
}

/// <summary>Selected shipping method code for shipping_discount with selected scope.</summary>
public sealed class CampaignBenefitShippingMethod
{
    private CampaignBenefitShippingMethod() { }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning ShippingDiscount benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Authoritative shipping method code.</summary>
    public string MethodCode { get; private set; } = "";
    /// <summary>Method ordering inside the benefit.</summary>
    public int MethodOrder { get; private set; }
}

/// <summary>Inclusive quantity or spend tier bound to a tiered benefit.</summary>
public sealed class CampaignBenefitTier
{
    private CampaignBenefitTier() { }
    /// <summary>Stable tier identity.</summary>
    public Guid TierId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning tiered benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>quantity | spend.</summary>
    public string Basis { get; private set; } = "";
    /// <summary>Tier ordering inside the benefit.</summary>
    public int TierOrder { get; private set; }
    /// <summary>Inclusive quantity lower bound.</summary>
    public decimal? QuantityFrom { get; private set; }
    /// <summary>Inclusive quantity upper bound.</summary>
    public decimal? QuantityTo { get; private set; }
    /// <summary>Inclusive spend lower bound in minor units.</summary>
    public long? SpendFromMinor { get; private set; }
    /// <summary>Inclusive spend upper bound in minor units.</summary>
    public long? SpendToMinor { get; private set; }
}

/// <summary>Per-tier percentage or fixed monetary component (max one of each per tier).</summary>
public sealed class CampaignBenefitTierComponent
{
    private CampaignBenefitTierComponent() { }
    /// <summary>Stable component identity.</summary>
    public Guid ComponentId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning tier.</summary>
    public Guid TierId { get; private set; }
    /// <summary>percentage | fixed.</summary>
    public string ComponentKind { get; private set; } = "";
    /// <summary>Percentage rate in basis points when component_kind=percentage.</summary>
    public int? PercentageBps { get; private set; }
    /// <summary>Fixed amount in minor units when component_kind=fixed.</summary>
    public long? AmountMinor { get; private set; }
    /// <summary>Component ordering inside the tier.</summary>
    public int ComponentOrder { get; private set; }
}

/// <summary>Per-tier typed gift row persisted in promotion.campaign_benefit_tier_gifts.</summary>
public sealed class CampaignBenefitTierGift
{
    private CampaignBenefitTierGift() { }
    /// <summary>Stable tier gift identity.</summary>
    public Guid TierGiftId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning tier.</summary>
    public Guid TierId { get; private set; }
    /// <summary>Gift ordering inside the tier.</summary>
    public int GiftOrder { get; private set; }
    /// <summary>offer | bundle.</summary>
    public string RowKind { get; private set; } = "";
    /// <summary>Offer identity for row_kind=offer.</summary>
    public Guid? OfferId { get; private set; }
    /// <summary>Bundle identity for row_kind=bundle.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Immutable bundle revision for row_kind=bundle.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>Gift quantity (positive, trusted precision).</summary>
    public decimal Quantity { get; private set; }
}
