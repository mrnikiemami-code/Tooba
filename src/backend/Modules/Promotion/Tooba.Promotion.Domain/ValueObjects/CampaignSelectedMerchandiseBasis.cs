using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>نتیجه آماده‌سازی مبنای کالا؛ نه مجوز اعطای مزیت و نه پرداخت کل Checkout.</summary>
public enum CampaignSelectedMerchandiseStatus
{
    NotRequired = 0,
    MissingScope,
    MissingCurrency,
    MissingRounding,
    UnprovedPaidBasis,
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

    public CampaignPolicyScope Scope { get; }
    public Guid CartId { get; }
    public int CartVersion { get; }
    public DateTimeOffset EvaluatedAt { get; }
    public QuantityRoundingMode OwnerRounding { get; }
    public CampaignRewardPaidMoneyBasis Money { get; }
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
