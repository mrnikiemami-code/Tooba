using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>نتیجه آماده‌سازی مبنای کالا؛ نه مجوز اعطای مزیت و نه پرداخت کل Checkout.</summary>
public enum CampaignSelectedMerchandiseStatus
{
    /// <summary>تهیه مبنای کالا لازم نیست.</summary>
    NotRequired = 0,
    /// <summary>دامنه معتبر در دسترس نیست.</summary>
    MissingScope,
    /// <summary>ارز معتبر در دسترس نیست.</summary>
    MissingCurrency,
    /// <summary>قاعده مصوب گردکردن در دسترس نیست.</summary>
    MissingRounding,
    /// <summary>مبنای پولی خطوط خرید اثبات نشده است.</summary>
    UnprovedPaidBasis,
    /// <summary>داده و محاسبه مرحله آماده است؛ مجوز اجرا نیست.</summary>
    Prepared
}

/// <summary>یک مبنای پولی منجمد برای تمام خطوط خرید یک بخش ارزی.
/// Fingerprint فقط ماده مالی کالا را bind می‌کند؛ quote ارسال، Tax، ظرفیت، policy و تعهد نهایی در آن نیستند.</summary>
public sealed class CampaignSelectedMerchandiseBasis
{
    internal CampaignSelectedMerchandiseBasis(CampaignPolicyScope scope, Guid cartId, int cartVersion,
        DateTimeOffset evaluatedAt, QuantityRoundingMode ownerRounding,
        CampaignRewardPaidMoneyBasis money, string merchandiseFingerprint, string stableMaterialFingerprint)
    {
        Scope = scope;
        CartId = cartId;
        CartVersion = cartVersion;
        EvaluatedAt = evaluatedAt;
        OwnerRounding = ownerRounding;
        Money = money;
        MerchandiseFingerprint = merchandiseFingerprint;
        StableMaterialFingerprint = stableMaterialFingerprint;
    }

    /// <summary>دامنه دقیق مالک و فروشگاه.</summary>
    public CampaignPolicyScope Scope { get; }
    /// <summary>شناسه سبد در همان دامنه مالک.</summary>
    public Guid CartId { get; }
    /// <summary>نسخه دقیق سبد.</summary>
    public int CartVersion { get; }
    /// <summary>زمان معتبر ارزیابی از مالک.</summary>
    public DateTimeOffset EvaluatedAt { get; }
    /// <summary>قاعده گردکردن مقدار از مالک.</summary>
    public QuantityRoundingMode OwnerRounding { get; }
    /// <summary>مبنای پولی کامل خطوط خرید.</summary>
    public CampaignRewardPaidMoneyBasis Money { get; }
    /// <summary>اثر انگشت مبنای کالایی.</summary>
    public string MerchandiseFingerprint { get; }
    /// <summary>Canonical paid price/quantity material without evaluation time. Acceptance must still bind owner validity.</summary>
    internal string StableMaterialFingerprint { get; }
}

/// <summary>Prepared تنها وضعیت دارای مبنای مالی کالاست؛ نبود داده به‌معنای صفر نیست.</summary>
public sealed record CampaignSelectedMerchandisePreparation(CampaignSelectedMerchandiseStatus Status,
    CampaignSelectedMerchandiseBasis? Basis = null);

/// <summary>نمای یک نامزد از همان مبنای کامل، با مبلغ مانده مستند به وضعیت محاسبه فعلی.
/// Original دوباره گرد نمی‌شود و هیچ خط غیرمشمول وارد scope نمی‌شود.</summary>
public sealed record CampaignSelectedMerchandiseScope(CampaignCompositionCandidateId CandidateId,
    string MerchandiseFingerprint, CampaignRewardPaidMoneyBasis Original,
    IReadOnlyDictionary<Guid, long> RemainingByLine, long TotalRemainingMinor);
