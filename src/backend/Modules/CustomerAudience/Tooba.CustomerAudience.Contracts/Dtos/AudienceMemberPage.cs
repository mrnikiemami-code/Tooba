namespace Tooba.CustomerAudience.Contracts.Dtos;

/// <summary>عضو جاری قابل دسترسی در محدوده؛ نسخه برای تغییر خوش‌بینانه و عنوان از مالک داده مشتری.</summary>
public sealed record AudienceMember(Guid CustomerUserId, string DisplayName, long Revision, DateTimeOffset AssignedAt);

/// <summary>صفحه اعضای جاریِ پذیرفته‌شده توسط Order؛ وضعیت مرجع برای نمایش گروه یا سطح بازنشسته.</summary>
public sealed record AudienceMemberPage(IReadOnlyList<AudienceMember> Rows, int TotalCount, int Page, int PageSize,
    bool ReferenceIsActive, long ReferenceRevision);
