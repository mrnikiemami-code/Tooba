namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>نتیجه مقدماتی یک قانون در ارز مشخص؛ null یعنی داده لازم اثبات نشده است.</summary>
public sealed record CampaignCartEligibilityDecision(string Currency, Guid RevisionId, Guid? PromotionId,
    Guid? VersionId, string TermsFingerprint, bool? Eligible, string Reason, IReadOnlyList<Guid> LineIds);

/// <summary>پیش‌نمایش داخلی ارزیابی در نسخه مشخص سبد، نه مجوز اعطای مزیت یا مبلغ تسویه.</summary>
public sealed record CampaignCartEligibilityPreview(Guid CartId, int CartVersion, DateTimeOffset EvaluatedAt,
    IReadOnlyList<CampaignCartEligibilityDecision> Decisions);

/// <summary>درز خواندن صلاحیت سبد؛ هویت کاربر فقط از principal معتبر برنامه می‌آید.</summary>
public interface ICampaignCartEligibilityReader
{
    /// <summary>پیش‌نمایش داخلی با احراز مالکیت از Cart؛ تاریخچه و سایر داده‌های تکمیل‌نشده مجوز اعطا نمی‌سازند.</summary>
    Task<CampaignCartEligibilityPreview> ReadAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CancellationToken token);
}
