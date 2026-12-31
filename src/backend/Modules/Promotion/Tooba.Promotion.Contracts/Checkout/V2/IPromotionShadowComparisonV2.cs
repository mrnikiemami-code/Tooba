using Tooba.BuildingBlocks.Results;

namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Internal diagnostic comparison only; never a checkout decision or authorization.</summary>
public enum PromotionShadowStatus
{
    /// <summary>مقایسه معتبر امکان‌پذیر نیست.</summary>
    NotComparable = 0,
    /// <summary>مقایسه تشخیصی با مبنای مشترک انجام شد.</summary>
    Compared
}
/// <summary>دلیل نتیجه مقایسه تشخیصی.</summary>
public enum PromotionShadowReason
{
    /// <summary>هیچ مورد ثبت نشده است.</summary>
    None = 0,
    /// <summary>داده معتبر مشترک موجود نیست.</summary>
    MissingVerifiedFacts,
    /// <summary>مبنای دو نتیجه یکسان نیست.</summary>
    BaselineMismatch,
    /// <summary>ثبت نتیجه پیشین نامعتبر است.</summary>
    InvalidCapture,
    /// <summary>سقف فنی منابع فرا رسیده است.</summary>
    ResourceLimit
}

/// <summary>ابعاد مستقل تفاوت مشاهده‌شده.</summary>
[Flags]
public enum PromotionShadowDifferences
{
    /// <summary>هیچ مورد ثبت نشده است.</summary>
    None = 0,
    /// <summary>تفاوت در تصمیم.</summary>
    Decision = 1,
    /// <summary>تفاوت در مبلغ.</summary>
    Amount = 2,
    /// <summary>تفاوت در تخصیص خطوط.</summary>
    LineAttribution = 4,
    /// <summary>تفاوت در رد مسیر قدیمی.</summary>
    LegacyRejection = 8,
    /// <summary>وجود بعد مزیت اضافی.</summary>
    AdditionalRewardDimension = 16
}

/// <summary>Observed differences on the same captured baseline. Schema0 lacks individual funding
/// shares and reversal routes; even zero observed differences cannot certify economic parity.</summary>
public sealed record PromotionShadowAssessment(PromotionShadowStatus Status, PromotionShadowReason Reason,
    PromotionShadowDifferences Differences = PromotionShadowDifferences.None)
{
    /// <summary>برابری تأمین مالی در مقایسه تشخیصی اثبات نشده است.</summary>
    public bool FundingParityProved => false;
}

/// <summary>درخواست مقایسه تشخیصی همان انتخاب و هویت پذیرش.</summary>
public sealed record ComparePromotionShadowRequest(ReservePromotionClaimRequest Selection,
    PromotionAcceptedReserveIdentity Expected)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ComparePromotionShadowRequest);
}

/// <summary>Server-only diagnostic owner/runner port. Reads owner-captured evidence, never reserves,
/// publishes, issues a coupon, switches the live path or performs a second schema0 evaluation.</summary>
public interface IPromotionShadowComparisonV2
{
    /// <summary>مقایسه تشخیصی شواهد مالک را بدون ایجاد تعهد انجام می‌دهد.</summary>
    Task<Result<PromotionShadowAssessment>> CompareAsync(ComparePromotionShadowRequest request, CancellationToken token);
}
