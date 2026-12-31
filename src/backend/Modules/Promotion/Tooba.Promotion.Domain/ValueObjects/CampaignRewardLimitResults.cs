namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Independent dimensions. Only merchandise, shipping and deferred credit
/// count toward the per-order monetary cap. Gift cost is a separate funded expense;
/// points have no admitted monetary valuation.</summary>
public enum CampaignRewardCostDimension
{
    /// <summary>تخفیف مستقیم کالا.</summary>
    Merchandise,
    /// <summary>تخفیف هزینه ارسال.</summary>
    Shipping,
    /// <summary>اعتبار پولی مؤخر.</summary>
    DeferredCredit,
    /// <summary>هزینه تأمین هدیه.</summary>
    GiftCost,
    /// <summary>امتیاز وفاداری بدون فرض ارزش پولی.</summary>
    LoyaltyPoints
}

/// <summary>Authored limits copied from the exact immutable terms. No usage counters,
/// consumed/reserved balance, remaining capacity, coupon text or claim authorization.</summary>
public sealed record CampaignRewardLimitMetadata(string BudgetMode, long? BudgetCapMinor,
    int? MaxCampaignOrders, int? MaxUsesPerCustomer, string? PerCustomerPeriod,
    long? MaxMonetaryPerOrderMinor, IReadOnlyList<FunderLimitInput> FunderLimits);

/// <summary>پیشنهاد محدودیت‌های تألیفی در محدوده نسخه معتبر.</summary>
public sealed record CampaignRewardLimitProposal(CampaignRewardScopeStamp Scope,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardLimitMetadata? Limits,
    IReadOnlyList<string> ExecutionGates);

/// <summary>A matched authored funder row, not remaining capacity. No row differs
/// from an explicit unlimited override (LimitId present and CapMinor null).</summary>
public sealed record CampaignRewardFunderLimitMatch(Guid? LimitId, long? CapMinor);

/// <summary>One selected-plan monetary dimension of a frozen benefit. This does not
/// carry a client-controlled divisibility flag; the policy derives protection from terms.</summary>
public sealed record CampaignRewardOrderCapDemand(Guid BenefitId, CampaignRewardCostDimension Dimension, long RequestedMinor);

/// <summary>نوع اثبات سیاست سقف سفارش.</summary>
public enum CampaignRewardOrderCapPolicyKind
{
    /// <summary>سیاست هنوز اثبات نشده است.</summary>
    Unproved,
    /// <summary>ترتیب طرح منتخب توسط مالک مجاز احراز شده است.</summary>
    AuthorizedSelectedOrder
}

/// <summary>Future S14 server-only composition handoff. OrderedDemands is the exact
/// chosen plan order, not benefit enumeration/preview order. No winner selection here.</summary>
public sealed record CampaignRewardOrderCapSelection(CampaignRewardScopeStamp Scope, Guid SelectedPlanId,
    string SelectedPlanFingerprint, CampaignRewardOrderCapPolicyKind Policy,
    IReadOnlyList<CampaignRewardOrderCapDemand> OrderedDemands);

/// <summary>وضعیت محاسبه سقف سفارش.</summary>
public enum CampaignRewardOrderCapStatus
{
    /// <summary>داده یا ورودی نامعتبر است.</summary>
    Invalid,
    /// <summary>طرح ترکیبی منتخب هنوز لازم است.</summary>
    RequiresComposition,
    /// <summary>مبلغ درخواست‌شده در محدوده سقف است.</summary>
    WithinCap,
    /// <summary>بازمحاسبه طبق سقف لازم است.</summary>
    RequiresRecalculation
}

/// <summary>An allowed ceiling for full recomputation of this selected outcome. Not
/// an awarded line, changed special price, revised quantity, or funding claim.</summary>
public sealed record CampaignRewardOrderCapAllowance(Guid BenefitId, CampaignRewardCostDimension Dimension,
    long RequestedMinor, long CeilingMinor);

/// <summary>نتیجه کنترل سقف سفارش برای طرح انتخاب‌شده با حدود بازحساب.</summary>
public sealed record CampaignRewardOrderCapProposal(CampaignRewardScopeStamp Scope, Guid? SelectedPlanId,
    string? SelectedPlanFingerprint, CampaignRewardOrderCapStatus Status, string Reason, long? OrderCapMinor,
    long? RequestedMinor, IReadOnlyList<CampaignRewardOrderCapAllowance> Allowances, IReadOnlyList<string> ExecutionGates);
