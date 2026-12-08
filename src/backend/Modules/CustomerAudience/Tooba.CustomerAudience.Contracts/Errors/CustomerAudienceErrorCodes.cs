namespace Tooba.CustomerAudience.Contracts.Errors;

/// <summary>کدهای معنایی پایدار متعلق به طبقه‌بندی مشتری.</summary>
public static class CustomerAudienceErrorCodes
{
    /// <summary>ورودی یا محدوده نامعتبر.</summary>
    public const string Invalid = "customer-audience.invalid";
    /// <summary>مرجع در محدوده مجاز یافت نشد.</summary>
    public const string Missing = "customer-audience.missing";
    /// <summary>کد تکراری یا نسخه قدیمی.</summary>
    public const string Conflict = "customer-audience.conflict";
    /// <summary>مرجع بازنشسته است.</summary>
    public const string Retired = "customer-audience.retired";
    /// <summary>زبان در Registry معتبر نیست.</summary>
    public const string LanguageInvalid = "customer-audience.language_invalid";
    /// <summary>عدم دسترسی موقت؛ نتیجه عملیات باید با همان شناسه بازخوانی شود.</summary>
    public const string Unavailable = "customer-audience.unavailable";
}
