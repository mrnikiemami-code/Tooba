namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>نتیجه بازیابی فقط snapshot؛ هیچ تغییر lifecycle یا مجوز اجرای اقتصادی نیست.</summary>
public sealed record CampaignEligibilityRecoveryResult(Guid CampaignId, Guid RevisionId, string Status)
{
    /// <summary>Optional precise authoring action; never a grant of eligibility.</summary>
    public string? Reason { get; init; }
}

/// <summary>فرمان داخلی تک‌نسخه‌ای برای مالک احرازشده؛ بدون endpoint یا بازیابی خودکار.</summary>
public interface ICampaignEligibilityRecovery
{
    Task<CampaignEligibilityRecoveryResult> RecoverAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, Guid revisionId, long expectedCampaignRevision, CancellationToken token);
}
