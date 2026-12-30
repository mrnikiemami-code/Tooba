using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact stable owner namespace; store identity is required, never guessed from Host or locale.</summary>
public sealed record CampaignPolicyScope(string DeploymentId, ToobaEdition Edition, string? TenantId,
    Guid StoreId, string Market)
{
    /// <summary>اعتبار ساختاری دامنه و هویت فروشگاه را بررسی می‌کند.</summary>
    public bool IsValid => !string.IsNullOrWhiteSpace(DeploymentId) && StoreId != Guid.Empty
        && !string.IsNullOrWhiteSpace(Market) && (Edition switch
        {
            ToobaEdition.Marketplace => TenantId is null,
            ToobaEdition.SingleStore => !string.IsNullOrWhiteSpace(TenantId),
            _ => false
        });
}

// These are the currently modelled rule choices. Unspecified is never an approved default.
// No production approval or configuration is supplied by this model.
/// <summary>دامنه رقابت بین نامزدهای پروموشن.</summary>
public enum CampaignCompetitionScope
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>رقابت در بخش مستقل یک ارز.</summary>
    CurrencyPartition = 1
}
/// <summary>هدف مصوب انتخاب کمپین.</summary>
public enum CampaignCompositionObjective
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>بیشترین کاهش مستقیم قابل‌پرداخت.</summary>
    MaximizeDirectPayableReduction = 1,
    /// <summary>اولین نامزد مجاز طبق ترتیب مصوب.</summary>
    FirstEligibleByApprovedOrder = 2
}
/// <summary>قاعده مصوب ترتیب انتخاب.</summary>
public enum CampaignCompositionPriority
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>بدون تقدم مصوب بین نامزدها.</summary>
    NoPriority = 1,
    /// <summary>ترتیب صریح و معتبر مالک.</summary>
    ExplicitOwnerOrder = 2
}
/// <summary>سیاست برخورد با تساوی نتیجه.</summary>
public enum CampaignCompositionTie
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>در تساوی با تعهدات متفاوت، تصمیم مسدود می‌شود.</summary>
    BlockDifferentCommitments = 1
}
/// <summary>تقدم مصوب مراحل قیمت.</summary>
public enum CampaignPricePrecedence
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>قیمت ثابت قبل از خانواده‌های تخفیف محاسبه می‌شود.</summary>
    SetPriceFirst = 1
}
/// <summary>سیاست همپوشانی مصرف مقدار.</summary>
public enum CampaignOverlapRule
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>مصرف مقدار مشترک کالا مجاز نیست.</summary>
    DisallowSharedQuantity = 1
}
/// <summary>خانواده‌های تخفیف کالایی.</summary>
public enum CampaignDiscountFamily
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>مزیت درصدی.</summary>
    Percentage = 1,
    /// <summary>مزیت با مبلغ ثابت.</summary>
    Fixed = 2,
    /// <summary>مزیت پلکانی.</summary>
    Tier = 3
}

// These are distinct owner choices, not consequences of DisallowSharedQuantity.
// Unspecified preserves fail-closed behavior of existing approvals.
/// <summary>قاعده استفاده از مقدار مصرف‌نشده.</summary>
public enum CampaignResidualQuantityRule
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>فقط دامنه دقیق مقدار مصرف‌نشده.</summary>
    ExactUnconsumedNativeScope = 1
}
/// <summary>قاعده مصرف مقدار در تخفیف پلکانی.</summary>
public enum CampaignTierConsumptionRule
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>تمام دامنه در دسترس با آستانه مانده اثبات‌شده.</summary>
    WholeAvailableScopeWithResidualThreshold = 1
}

/// <summary>Explicit approval to consume the entire proved arithmetic scope of a positive
/// standalone gift application (including repeating/capped sets), never a second tier application.</summary>
public enum CampaignGiftConsumptionRule
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>تمام دامنه موجود و اثبات‌شده.</summary>
    WholeAvailableScope = 1
}

/// <summary>Allow preserving all direct awards and reducing only a single percentage credit
/// when the aggregate order cap is exceeded. Not a general monetary priority or a default.</summary>
public enum CampaignCreditOrderCapRule
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>حفظ مزایای مستقیم و کاهش تنها یک اعتبار درصدی.</summary>
    PreserveDirectThenSinglePercentageCredit = 1
}

/// <summary>Explicit owner approval for one baseline replay in the existing phase order.
/// Each capped campaign must have at most one monetary demand per phase; no ID priority.
/// Only percentage-only applications are divisible, and ceilings are never redistributed.</summary>
public enum CampaignDirectOrderCapRule
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>تنها یک مزیت پولی در هر مرحله برای بازمحاسبه سقف.</summary>
    UniqueMonetaryBenefitPerPhase = 1
}

/// <summary>Explicit typed parameters requiring an owner approval. No default commercial values.</summary>
public sealed record CampaignCompositionRules(CampaignCompetitionScope CompetitionScope, int MaximumStack,
    CampaignCompositionObjective Objective, CampaignCompositionPriority Priority, CampaignCompositionTie Tie,
    CampaignPricePrecedence PricePrecedence, CampaignOverlapRule Overlap, long PayableFloorMinor,
    IReadOnlyList<CampaignDiscountFamily> MerchandiseOrder,
    CampaignResidualQuantityRule ResidualQuantity = CampaignResidualQuantityRule.Unspecified,
    CampaignTierConsumptionRule TierConsumption = CampaignTierConsumptionRule.Unspecified,
    CampaignGiftConsumptionRule GiftConsumption = CampaignGiftConsumptionRule.Unspecified,
    CampaignCreditOrderCapRule CreditOrderCap = CampaignCreditOrderCapRule.Unspecified,
    CampaignDirectOrderCapRule DirectOrderCap = CampaignDirectOrderCapRule.Unspecified);

/// <summary>A versioned owner approval identity and exact scope, supplied by the future server policy catalog.</summary>
public sealed record CampaignPolicyIdentity(long Version, string Fingerprint);

/// <summary>Versioned immutable snapshot. Created only via validation and explicit canonical fingerprinting.</summary>
public sealed class CampaignCompositionPolicySnapshot
{
    internal CampaignCompositionPolicySnapshot(long version, CampaignPolicyScope scope, string approvalReference,
        DateTimeOffset effectiveFrom, DateTimeOffset effectiveTo, CampaignCompositionRules rules, string fingerprint)
    {
        Version = version;
        Scope = scope;
        ApprovalReference = approvalReference;
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        Rules = rules;
        Fingerprint = fingerprint;
    }

    /// <summary>نسخه معتبر و تغییرناپذیر ماده مربوط.</summary>
    public long Version { get; }
    /// <summary>دامنه دقیق مالک و فروشگاه.</summary>
    public CampaignPolicyScope Scope { get; }
    /// <summary>مرجع مصوبه معتبر مالک.</summary>
    public string ApprovalReference { get; }
    /// <summary>ابتدای بازه اعتبار، شامل مرز.</summary>
    public DateTimeOffset EffectiveFrom { get; }
    /// <summary>انتهای بازه اعتبار، خارج از مرز.</summary>
    public DateTimeOffset EffectiveTo { get; }
    /// <summary>قواعد نوع‌دار و مصوب انتخاب.</summary>
    public CampaignCompositionRules Rules { get; }
    /// <summary>اثر انگشت قطعی و نسخه‌دار ماده.</summary>
    public string Fingerprint { get; }
    /// <summary>هویت دقیق نسخه و اثر انگشت سیاست.</summary>
    public CampaignPolicyIdentity Identity => new(Version, Fingerprint);

    /// <summary>اعتبار سیاست را در دامنه و زمان داده‌شده بررسی می‌کند.</summary>
    public bool IsCurrent(CampaignPolicyIdentity? current, CampaignPolicyScope scope, DateTimeOffset now) =>
        current is not null && current.Version == Version && current.Fingerprint == Fingerprint
        && Scope == scope && now >= EffectiveFrom && now < EffectiveTo;
}
