using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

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

    /// <summary>Creates the limits version 2 row satisfying every frozen check constraint.</summary>
    public static CampaignLimits Create(Guid revisionId, LimitsInput input, DateTimeOffset now)
    {
        if (revisionId == Guid.Empty || input is null) throw Invalid();
        if (input.BudgetMode is not ("limited" or "unlimited")) throw Invalid();
        if (input.BudgetMode == "unlimited" ? input.BudgetCapMinor is not null : input.BudgetCapMinor is < 0)
            throw Invalid();
        if (input.MaxCampaignOrders is < 0 || input.MaxUsesPerCustomer is < 0
            || input.MaxMonetaryPerOrderMinor is < 0)
            throw Invalid();
        var period = string.IsNullOrEmpty(input.PerCustomerPeriod) ? "campaign" : input.PerCustomerPeriod;
        if (period is not ("campaign" or "day" or "week" or "month")) throw Invalid();
        var claim = string.IsNullOrEmpty(input.ClaimPolicy) ? "auto" : input.ClaimPolicy;
        if (claim is not ("auto" or "code")) throw Invalid();
        var coupon = CampaignContractRules.NormalizeCouponCode(input.CouponCode);
        if (claim == "auto" && coupon is not null) throw Invalid();
        if (claim == "code" && (coupon is null || coupon.Length > 64 || coupon.Any(char.IsWhiteSpace)))
            throw Invalid();
        return new CampaignLimits
        {
            RevisionId = revisionId, LimitsVersion = 2, BudgetMode = input.BudgetMode,
            BudgetCapMinor = input.BudgetCapMinor, MaxCampaignOrders = input.MaxCampaignOrders,
            MaxUsesPerCustomer = input.MaxUsesPerCustomer, PerCustomerPeriod = period,
            MaxMonetaryPerOrderMinor = input.MaxMonetaryPerOrderMinor, ClaimPolicy = claim, CouponCode = coupon,
            CreatedAt = now, UpdatedAt = now,
        };
    }

    private static ContractOperationException Invalid() =>
        new(PromotionErrorCodes.CampaignValidation);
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
    /// <summary>Physical quantity only; never a money or count amount.</summary>
    public decimal? QuantityAmount { get; private set; }
    /// <summary>Declared exact physical scale, revalidated against the paid scope on save/confirm.</summary>
    public short? QuantityPrecision { get; private set; }

    /// <summary>Creates one per-benefit cap row.</summary>
    public static CampaignBenefitCap Create(Guid revisionId, BenefitCapInput input)
    {
        if (revisionId == Guid.Empty || input.BenefitId == Guid.Empty
            || !CampaignContractRules.IsValidBenefitCapShape(input))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitCap
        {
            RevisionId = revisionId, BenefitId = input.BenefitId, Unit = input.Unit, CapAmount = input.CapAmount,
            QuantityAmount = input.QuantityAmount, QuantityPrecision = input.QuantityPrecision,
        };
    }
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

    /// <summary>Creates one per-tier cap row with the frozen target/unit shape.</summary>
    public static CampaignTierCap Create(Guid revisionId, Guid tierId, TierCapInput input)
    {
        if (revisionId == Guid.Empty || tierId == Guid.Empty || input.CapId == Guid.Empty
            || input.CapAmount is < 0 || input.ComponentId == Guid.Empty || input.TierGiftId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var component = input.TargetKind == "component" && input.ComponentId is not null
            && input.TierGiftId is null && input.Unit == "money";
        var giftRow = input.TargetKind == "gift_row" && input.TierGiftId is not null
            && input.ComponentId is null && input.Unit == "count";
        var aggregate = input.TargetKind == "aggregate" && input.ComponentId is null
            && input.TierGiftId is null && input.Unit == "money";
        if (!component && !giftRow && !aggregate)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignTierCap
        {
            CapId = input.CapId, RevisionId = revisionId, TierId = tierId, TargetKind = input.TargetKind,
            ComponentId = input.ComponentId, TierGiftId = input.TierGiftId, Unit = input.Unit,
            CapAmount = input.CapAmount,
        };
    }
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

    /// <summary>Creates one funder commitment cap row.</summary>
    public static CampaignFunderLimit Create(Guid revisionId, FunderLimitInput input)
    {
        if (revisionId == Guid.Empty || input.LimitId == Guid.Empty || input.PartyId == Guid.Empty
            || input.FunderKind is not ("platform" or "seller" or "partner") || input.CapMinor is < 0)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.FunderKind == "platform" && input.PartyId is not null)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.FunderKind == "partner" && input.PartyId is null)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignFunderLimit
        {
            LimitId = input.LimitId, RevisionId = revisionId, FunderKind = input.FunderKind,
            PartyId = input.PartyId, CapMinor = input.CapMinor,
        };
    }
}
