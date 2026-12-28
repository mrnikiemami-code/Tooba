using System.Text.Json.Serialization;
using Tooba.BuildingBlocks.Results;

namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>انتخاب صریح متقاضی برای ارز همان سبد. این شناسه مجوز یا مدرک پرداخت نیست.</summary>
public sealed record CheckoutPaymentSelection(string Currency, Guid MethodId);

/// <summary>درخواست درون‌پردازه‌ای بررسی نسخه سبد. هویت خریدار از نشست سرور گرفته می‌شود.</summary>
public sealed record CheckoutAssessmentRequest(Guid CartId, int ExpectedCartVersion,
    [property: JsonIgnore] string? GuestSecret = null, CheckoutPaymentSelection? Payment = null,
    IReadOnlyList<CheckoutGiftSelection>? GiftSelections = null,
    long? ShippingSelectionRevision = null, Guid? ProtectedCouponReference = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(CheckoutAssessmentRequest);
}

/// <summary>وضعیت بررسی مقدماتی سبد. هیچ وضعیت این قرارداد مجوز رزرو نیست.</summary>
public enum CheckoutAssessmentStatus
{
    /// <summary>اطلاعات کافی برای تصمیم وجود ندارد.</summary>
    IncompleteFacts = 0,
    /// <summary>نسخه سبد تغییر کرده و بازخوانی لازم است.</summary>
    RepriceRequired,
    /// <summary>ارزیابی به سقف فنی منابع رسیده است.</summary>
    ResourceLimit,
    /// <summary>هیچ تصمیم مثبت یا نامعلوم در ارزیابی کامل وجود ندارد.</summary>
    NoEligible,
    /// <summary>محاسبات مستقل هنوز مجوز انتخاب و اجرای اقتصادی ندارند.</summary>
    PolicyBlocked,
    /// <summary>برای ادامه ارزیابی، انتخاب صریح یکی از گزینه‌های معتبر هدیه لازم است؛ مجوز دریافت نیست.</summary>
    ChoiceRequired
}

/// <summary>گزینه مجاز تشخیصی با هویت لازم برای انتخاب مجدد؛ بدون مبلغ، موجودی یا اطلاعات تامین‌کننده.</summary>
public sealed record CheckoutGiftChoiceOption(CheckoutGiftSelection Selection, string RowKind,
    Guid? OfferId, Guid? BundleId, long? BundleRevision);

/// <summary>یک انتخاب لازم برای همان نسخه سبد؛ تمامی گزینه‌ها متعلق به یک مزیت هستند.</summary>
public sealed record CheckoutGiftChoiceRequirement(Guid CartId, int CartVersion, string Currency,
    IReadOnlyList<CheckoutGiftChoiceOption> Options);

/// <summary>نتیجه محدود بررسی سبد؛ گزینه‌های هدیه فقط در ChoiceRequired و بدون ارزش یا تعهد اقتصادی هستند.</summary>
public sealed record CheckoutAssessment(CheckoutAssessmentStatus Status,
    IReadOnlyList<CheckoutGiftChoiceRequirement>? GiftChoices = null);

/// <summary>شناسه Offerهای مستقل در scope معتبر فروشگاه، حداکثر ۴۰ مورد یکتا.</summary>
public sealed record CardAssessmentRequest(IReadOnlyList<Guid> OfferIds);

/// <summary>وضعیت تشخیصی کارت، بدون استنتاج صلاحیت یا قیمت سبد.</summary>
public enum CardAssessmentStatus
{
    /// <summary>داده یا دسترسی کافی برای تصمیم درباره کارت وجود ندارد.</summary>
    IncompleteFacts = 0,
    /// <summary>در ارزیابی کارت هیچ تطابق مثبت یا نامعلوم وجود ندارد.</summary>
    NoEligible,
    /// <summary>تطابق مقدماتی وجود دارد، اجرای اقتصادی مجاز نیست.</summary>
    PolicyBlocked
}

/// <summary>فقط شناسه درخواست‌شده و وضعیت عمومی، بدون داده داخلی کمپین.</summary>
public sealed record CardAssessment(Guid OfferId, CardAssessmentStatus Status);

/// <summary>در ResourceLimited، کل دسته بدون نتیجه کارت رد می‌شود.</summary>
public sealed record CardBatchAssessment(bool ResourceLimited, IReadOnlyList<CardAssessment> Cards);

/// <summary>مرز خواندنی ارزیابی نسخه دوم پروموشن برای مصرف‌کنندگان مجاز داخلی.</summary>
public interface IPromotionEvaluationV2
{
    /// <summary>بررسی سبد از مسیر احراز مالکیت واقعی و بدون ایجاد تعهد.</summary>
    Task<Result<CheckoutAssessment>> AssessCartAsync(CheckoutAssessmentRequest request, CancellationToken cancellationToken);

    /// <summary>بررسی یک دسته از کارت‌ها، بدون سبد و بدون تعهد اقتصادی.</summary>
    Task<Result<CardBatchAssessment>> AssessCardsAsync(CardAssessmentRequest request, CancellationToken cancellationToken);
}
