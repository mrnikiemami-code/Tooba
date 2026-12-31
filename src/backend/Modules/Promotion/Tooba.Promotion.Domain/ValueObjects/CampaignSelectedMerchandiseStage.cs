using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact server-side frozen terms and owner price proofs for one already verified candidate.
/// The snapshot payload must come from the existing final-fenced reader; this is not a transport DTO.</summary>
public sealed record CampaignSelectedMerchandiseCampaign(CampaignCompositionCandidate Candidate,
    CampaignRewardSnapshotTerms Terms, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof> SetPriceProofs,
    IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>? EconomicBundleProofs = null,
    string? PayloadHash = null, CampaignCouponBinding? Coupon = null);

/// <summary>وضعیت محاسبه مرحله کالا.</summary>
public enum CampaignSelectedMerchandiseStageStatus
{
    /// <summary>داده کافی برای نتیجه معتبر وجود ندارد.</summary>
    IncompleteFacts,
    /// <summary>قاعده یا تصمیم لازم مجاز یا اثبات نشده است.</summary>
    PolicyBlocked,
    /// <summary>سقف فنی منابع فرا رسیده است.</summary>
    ResourceLimit,
    /// <summary>داده و محاسبه مرحله آماده است؛ مجوز اجرا نیست.</summary>
    Prepared
}
/// <summary>دلیل نتیجه مرحله کالا.</summary>
public enum CampaignSelectedMerchandiseStageReason
{
    /// <summary>ورودی کامل و معتبر اثبات نشده است.</summary>
    UnprovedInput,
    /// <summary>سیاست مصوب غایب یا منقضی است.</summary>
    MissingOrStalePolicy,
    /// <summary>مدرک گیت ضروری موجود نیست.</summary>
    MissingGateEvidence,
    /// <summary>نامزدها با قواعد مجاز سازگار نیستند.</summary>
    IncompatibleCampaigns,
    /// <summary>ترتیب لازم در یک خانواده اثبات نشده است.</summary>
    SameFamilyOrderUnproved,
    /// <summary>مقدار باقیمانده قابل مصرف اثبات نشده است.</summary>
    ResidualQuantityUnproved,
    /// <summary>خانواده مزیت کالا در محاسبه پشتیبانی نمی‌شود.</summary>
    UnsupportedMerchandiseFamily,
    /// <summary>محاسبه معتبر اثبات نشده است.</summary>
    CalculationUnproved,
    /// <summary>مقدار و تخصیص آن اثبات نشده است.</summary>
    QuantityUnproved,
    /// <summary>بودجه فنی محاسبه مصرف شده است.</summary>
    ResourceExhausted,
    /// <summary>محاسبه کالا تکمیل شده است.</summary>
    MerchandisePrepared,
    /// <summary>قیود قطعی مصرف مقدار اثبات نشده است.</summary>
    InvariantClaimsUnproved
}
/// <summary>خانواده مزیت کالایی منتخب.</summary>
public enum CampaignSelectedMerchandiseFamily
{
    /// <summary>خانواده تعیین قیمت.</summary>
    SetPrice = 1,
    /// <summary>مزیت درصدی.</summary>
    Percentage,
    /// <summary>مزیت با مبلغ ثابت.</summary>
    Fixed,
    /// <summary>مزیت پلکانی.</summary>
    Tier
}
/// <summary>هویت یکتای مزیت در نامزد منتخب.</summary>
public sealed record CampaignSelectedBenefitId(CampaignCompositionCandidateId CandidateId, Guid BenefitId);

/// <summary>Actual per-step quantity allocation in native scaled units, not a pre-search invariant.
/// Offset denotes the exact next unconsumed interval of a homogeneous line/package.</summary>
public sealed record CampaignSelectedQuantitySlice(CampaignCompositionResourceKey Key, int Scale,
    long OffsetScaled, long QuantityScaled);

/// <summary>One fresh, reconciled merchandise step; exactly one proposal family is present.
/// Typed proposals use the actual arithmetic scope (possibly residual); Lines always use the full matched baseline.
/// A tier with gift intents still requires the later gift phase.</summary>
public sealed record CampaignSelectedMerchandiseStep(CampaignSelectedBenefitId Id,
    CampaignSelectedMerchandiseFamily Family, long DiscountMinor,
    IReadOnlyList<CampaignRewardGoodsLine> Lines, IReadOnlyList<CampaignSelectedQuantitySlice> QuantitySlices,
    CampaignRewardGoodsProposal? Cash = null, CampaignRewardSetPriceProposal? SetPrice = null,
    CampaignRewardTierProposal? Tier = null, CampaignRewardEconomicBundleProposal? EconomicBundle = null,
    CampaignSelectedMerchandiseScope? TierGiftArithmeticScope = null,
    CampaignSelectedMerchandiseScope? ArithmeticScope = null);

/// <summary>Only a completed merchandise stage. Not a full composition alternative:
/// gifts, shipment, deferred grants, order caps, cost/funding, capacity and final commitment are not established.</summary>
public sealed record CampaignSelectedMerchandisePreview(string MerchandiseFingerprint, string AuthorityBaselineFingerprint,
    CampaignPolicyIdentity Policy, IReadOnlyList<CampaignCompositionCandidateId> CandidateIds,
    long OriginalMinor, long RemainingMinor, IReadOnlyDictionary<Guid, long> RemainingByLine,
    IReadOnlyList<CampaignSelectedMerchandiseStep> Steps, IReadOnlyList<CampaignSelectedBenefitId> DeferredBenefits);

/// <summary>نتیجه مرحله مستقل محاسبه کالا.</summary>
public sealed record CampaignSelectedMerchandiseStageResult(CampaignSelectedMerchandiseStageStatus Status,
    CampaignSelectedMerchandiseStageReason Reason, CampaignSelectedMerchandisePreview? Preview = null);
