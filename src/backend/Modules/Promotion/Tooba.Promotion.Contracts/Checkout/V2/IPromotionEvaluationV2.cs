using System.Text.Json.Serialization;
using Tooba.BuildingBlocks.Results;

namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>درخواست درون‌پردازه‌ای بررسی نسخه سبد. هویت خریدار از نشست سرور گرفته می‌شود.</summary>
public sealed record CheckoutAssessmentRequest(Guid CartId, int ExpectedCartVersion,
    [property: JsonIgnore] string? GuestSecret = null)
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
    PolicyBlocked
}

/// <summary>نتیجه محدود بررسی سبد، فاقد اطلاعات کمپین، پیشنهاد قیمت یا شناسه تعهد.</summary>
public sealed record CheckoutAssessment(CheckoutAssessmentStatus Status);

/// <summary>مرز خواندنی ارزیابی نسخه دوم پروموشن برای مصرف‌کنندگان مجاز داخلی.</summary>
public interface IPromotionEvaluationV2
{
    /// <summary>بررسی سبد از مسیر احراز مالکیت واقعی و بدون ایجاد تعهد.</summary>
    Task<Result<CheckoutAssessment>> AssessCartAsync(CheckoutAssessmentRequest request, CancellationToken cancellationToken);
}
