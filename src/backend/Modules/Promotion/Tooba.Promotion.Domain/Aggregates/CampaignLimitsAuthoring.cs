namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Limits version 2 single source persisted in promotion.campaign_limits: budget, general limits,
/// and claim policy/coupon code for one contract revision.
/// </summary>
public sealed class CampaignLimits
{
    private CampaignLimits() { }
    /// <summary>Owning contract revision (one limits row per revision).</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Limits version; always 2.</summary>
    public short LimitsVersion { get; private set; }
    /// <summary>limited | unlimited.</summary>
    public string BudgetMode { get; private set; } = "";
    /// <summary>Campaign-funded lifetime cap in minor units; 0 is explicit zero capacity, null when unlimited.</summary>
    public long? BudgetCapMinor { get; private set; }
    /// <summary>Maximum distinct orders acquiring a campaign grant.</summary>
    public int? MaxCampaignOrders { get; private set; }
    /// <summary>Maximum campaign-using orders per known customer per configured window.</summary>
    public int? MaxUsesPerCustomer { get; private set; }
    /// <summary>campaign | day | week | month.</summary>
    public string PerCustomerPeriod { get; private set; } = "campaign";
    /// <summary>Maximum monetary benefit per order in minor units.</summary>
    public long? MaxMonetaryPerOrderMinor { get; private set; }
    /// <summary>auto | code.</summary>
    public string ClaimPolicy { get; private set; } = "auto";
    /// <summary>Normalized uppercase coupon code when claim_policy=code.</summary>
    public string? CouponCode { get; private set; }
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
}

/// <summary>Single-source per-benefit cap row keyed by unit (money | count | points).</summary>
public sealed class CampaignBenefitCap
{
    private CampaignBenefitCap() { }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Capped benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>money | count | points.</summary>
    public string Unit { get; private set; } = "";
    /// <summary>Cap amount; null means unlimited, 0 means zero capacity.</summary>
    public long? CapAmount { get; private set; }
}

/// <summary>Per-tier component, gift-row or aggregate monetary cap row.</summary>
public sealed class CampaignTierCap
{
    private CampaignTierCap() { }
    /// <summary>Stable cap identity.</summary>
    public Guid CapId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning tier.</summary>
    public Guid TierId { get; private set; }
    /// <summary>component | gift_row | aggregate.</summary>
    public string TargetKind { get; private set; } = "";
    /// <summary>Target component when target_kind=component.</summary>
    public Guid? ComponentId { get; private set; }
    /// <summary>Target tier gift row when target_kind=gift_row.</summary>
    public Guid? TierGiftId { get; private set; }
    /// <summary>money | count | points.</summary>
    public string Unit { get; private set; } = "";
    /// <summary>Cap amount; null means unlimited, 0 means zero capacity.</summary>
    public long? CapAmount { get; private set; }
}

/// <summary>Funder commitment cap row for platform, seller default/exception or partner.</summary>
public sealed class CampaignFunderLimit
{
    private CampaignFunderLimit() { }
    /// <summary>Stable funder limit identity.</summary>
    public Guid LimitId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>platform | seller | partner.</summary>
    public string FunderKind { get; private set; } = "";
    /// <summary>Named party for seller exception or partner; null for platform and seller default.</summary>
    public Guid? PartyId { get; private set; }
    /// <summary>Maximum funded amount across the campaign in minor units.</summary>
    public long? CapMinor { get; private set; }
}
