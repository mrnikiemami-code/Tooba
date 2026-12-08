using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Application.Assignments.Bulk;

/// <summary>خلاصه آماده‌سازی؛ بدون شناسه‌های مشتریان یا مجوز مستقل.</summary>
public sealed record AudienceBulkPreparation(Guid OperationId, AudienceBulkOperationStatus Status,
    long Revision, DateTimeOffset ExpiresAt, int MatchedCount);

/// <summary>درگاه داخلی آماده‌سازی؛ فراخواننده باید مجوز جاری را بررسی و زمان انقضا را از سیاست سرور تعیین کند.</summary>
public interface IAudienceBulkPreparationStore
{
    /// <summary>ثبت دقیق انتخاب مورد تأیید، یا بازخوانی وضعیت همان هویت بدون ثبت مجدد.</summary>
    Task<AudienceBulkPreparation> PrepareAsync(PreviewAudienceBulkAssignmentQuery request, Guid operationId,
        AudienceBulkPreview expected, DateTimeOffset expiresAt, CancellationToken token);
}
