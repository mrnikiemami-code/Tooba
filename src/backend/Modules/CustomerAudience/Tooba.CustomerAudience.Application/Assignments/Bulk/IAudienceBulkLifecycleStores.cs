using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Application.Assignments.Bulk;

/// <summary>لغو داخلی؛ هویت و مجوز جاری باید در مرز سرور احراز شوند.</summary>
public interface IAudienceBulkCancellationStore
{
    /// <summary>لغو انتخاب یا بازخوانی نتیجه لغو قبلی با همان هویت و نسخه اولیه.</summary>
    Task<AudienceBulkPreparation> CancelAsync(AudienceBulkIdentity identity, long expectedRevision,
        CancellationToken token);
}

/// <summary>نتیجه محدود پاک‌سازی یک عملیات؛ هیچ شناسه مشتری بازگردانده نمی‌شود.</summary>
public sealed record AudienceBulkExpiryResult(Guid OperationId, int RemovedRows, bool Transitioned);

/// <summary>درگاه خصوصی نگهداری؛ فقط برای فراخواننده مورد اعتماد با محدوده معتبر، نه مسیر عمومی.</summary>
public interface IAudienceBulkExpiryStore
{
    /// <summary>انقضای حداکثر یک عملیات یا ادامه پاک‌سازی آن؛ حذف حداکثر ۲۰۰ ردیف در محدوده دقیق؛ تهی یعنی کاری باقی نمانده.</summary>
    Task<AudienceBulkExpiryResult?> ExpireNextAsync(AudienceScope scope, CancellationToken token);
}
