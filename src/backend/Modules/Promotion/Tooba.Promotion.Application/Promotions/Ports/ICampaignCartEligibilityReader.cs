namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>خط خرید اثبات‌شده در یک تصمیم مثبت؛ قیمت قبل از این کمپین و بدون مالیات است.</summary>
public sealed record CampaignEligiblePurchase(Guid LineId, Guid SellerId, Guid? OfferId, Guid? VariantId,
    Guid? ProductId, Guid? BundleId, long? BundleRevision, decimal Quantity, decimal? UnitPrice,
    decimal? MerchandiseAmount, Guid? PriceId, Guid? MerchandisingCampaignId, decimal? UnitGrams,
    string? BundleCompositionFingerprint = null, int? PriceCurrencyScale = null);

/// <summary>اندازه و نتیجه خود شرط تعدادی؛ حتی یک شرط نامنطبق در OR نباید به عنوان شرط مثبت مصرف شود.</summary>
public sealed record CampaignEligibilityQuantity(Guid NodeId, string Fact, Guid? ProductId,
    decimal Actual, decimal Required, decimal? Upper, bool Passed);

/// <summary>Stable source identities shared between the eligibility reader and its consumers.</summary>
public static class CampaignSelectionAuthorities
{
    public const string Shipping = "order.shipping-selection";
    public const string Payment = "payment.selectable-method";
}

/// <summary>ارجاع غیرشخصی به نسخه واقعی یک fact مالک؛ در نبود نسخه، شناسه ساختگی تولید نمی‌شود.</summary>
public sealed record CampaignEligibilitySourceVersion(Guid NodeId, string Authority, string Reference, string? Version);

/// <summary>نتیجه مقدماتی یک قانون در ارز مشخص؛ null یعنی داده لازم اثبات نشده است.</summary>
public sealed record CampaignCartEligibilityDecision(string Currency, Guid CampaignId, Guid RevisionId,
    long CampaignRevision, Guid? PromotionId, Guid? VersionId, int? RuleVersion,
    string TermsFingerprint, bool? Eligible, string Reason, IReadOnlyList<Guid> LineIds,
    IReadOnlyList<CampaignEligiblePurchase> Purchases, IReadOnlyList<CampaignEligibilityQuantity> Quantities,
    IReadOnlyList<CampaignEligibilitySourceVersion> SourceVersions);

/// <summary>پیش‌نمایش داخلی ارزیابی در نسخه مشخص سبد؛ مبلغ تسویه یا مجوز اجرای اقتصادی نیست.</summary>
public sealed record CampaignCartEligibilityPreview(Guid CartId, int CartVersion, DateTimeOffset EvaluatedAt,
    string Market, string Channel, IReadOnlyList<CampaignCartEligibilityDecision> Decisions);

/// <summary>نتیجه مستقلی برای یک Offer روی کارت؛ بدون LineId، مقدار یا مجوز اعطای پاداش سبد.</summary>
public sealed record CampaignCardEligibility(Guid OfferId, string? Reason,
    IReadOnlyList<CampaignCartEligibilityDecision> Decisions);

/// <summary>ارزیابی مستقل کارت‌ها در ارز نمایشی معتبر فروشگاه؛ سبد خرید نیست.</summary>
public sealed record CampaignCardEligibilityPreview(string Market, string Currency, string Channel,
    DateTimeOffset EvaluatedAt, IReadOnlyList<CampaignCardEligibility> Cards);

/// <summary>انتخاب صریح جریان داخلی سرور برای همین نسخه و ارز سبد؛ انتخاب ذخیره‌شده یا مجوز پرداخت نیست.</summary>
public sealed record CampaignSelectedPaymentMethod(Guid CartId, int CartVersion, string Currency, Guid MethodId);

/// <summary>درز خواندن صلاحیت؛ هویت کاربر فقط از principal معتبر برنامه می‌آید.</summary>
public interface ICampaignCartEligibilityReader
{
    /// <summary>پیش‌نمایش داخلی سبد با احراز مالکیت از Cart.</summary>
    Task<CampaignCartEligibilityPreview> ReadAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CancellationToken token, CampaignSelectedPaymentMethod? selectedPayment = null);

    /// <summary>حداکثر ۴۰ Offer مستقل، از scope فروشگاه و مرجع واقعی Offer.</summary>
    Task<CampaignCardEligibilityPreview> ReadCardsAsync(IReadOnlyList<Guid> offerIds, Guid? authenticatedUserId,
        CancellationToken token);
}
