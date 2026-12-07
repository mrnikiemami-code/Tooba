namespace Tooba.CustomerAudience.Contracts.Dtos;

/// <summary>نوع مرجع طبقه‌بندی تجاری مشتری؛ مستقل از نقش دسترسی.</summary>
public enum AudienceReferenceKind
{
    /// <summary>سطح عضویت؛ حداکثر یک سطح جاری در هر محدوده.</summary>
    MembershipLevel = 1,
    /// <summary>گروه مشتریان؛ عضویت چندگانه مجاز است.</summary>
    CustomerGroup = 2
}

/// <summary>محدوده دقیق و مورد تأیید مرز مجوز؛ tenant تهی فقط برای Marketplace و فروشنده تهی فقط برای پلتفرم.</summary>
public sealed record AudienceScope(string? TenantId, string Market, Guid? SellerPartyId);

/// <summary>عنوان به ازای شناسه واقعی Language Registry.</summary>
public sealed record AudienceLabelValue(Guid LanguageId, string Text);

/// <summary>مرجع کوچک قابل انتخاب؛ هیچ شناسه مشتری در این DTO وجود ندارد.</summary>
public sealed record AudienceReference(Guid Id, AudienceReferenceKind Kind, string Code,
    bool IsActive, long Revision, IReadOnlyList<AudienceLabelValue> Labels);

/// <summary>یک صفحه محدود از مراجع با شمارش دقیق.</summary>
public sealed record AudienceReferencePage(IReadOnlyList<AudienceReference> Rows, int TotalCount, int Page, int PageSize);
