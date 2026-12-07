namespace Tooba.CustomerAudience.Contracts.Dtos;

/// <summary>نوع تغییر انتساب مشتری؛ سطح جاری و گروه چندگانه رفتار مستقل دارند.</summary>
public enum AudienceAssignmentAction
{
    /// <summary>جایگزینی سطح جاری.</summary>
    SetLevel = 1,
    /// <summary>پایان سطح جاری.</summary>
    ClearLevel = 2,
    /// <summary>افزودن به یک گروه.</summary>
    AddGroup = 3,
    /// <summary>پایان عضویت در یک گروه.</summary>
    RemoveGroup = 4
}

/// <summary>نسخه مورد انتظار طبقه‌بندی مشتری در محدوده؛ صفر یعنی هنوز هیچ تغییری ثبت نشده.</summary>
public sealed record AudienceCustomerRevision(Guid CustomerUserId, long Revision);

/// <summary>رسید محدود تغییر گروهی؛ نسخه جدید هر مشتری و شمار تغییرهای واقعی.</summary>
public sealed record AudienceAssignmentReceipt(IReadOnlyList<AudienceCustomerRevision> Customers, int ChangedCount);

/// <summary>ردیف تاریخچه متعلق به یک مشتری؛ بازه پایان باز است و مقدار تهی یعنی جاری.</summary>
public sealed record AudienceAssignment(Guid Id, Guid ReferenceId, AudienceReferenceKind Kind, DateTimeOffset From,
    DateTimeOffset? To, Guid AssignedBy, Guid? EndedBy);

/// <summary>صفحه تاریخچه یک مشتری همراه نسخه فعلی طبقه‌بندی.</summary>
public sealed record AudienceAssignmentPage(IReadOnlyList<AudienceAssignment> Rows, long Revision, int TotalCount, int Page, int PageSize);
