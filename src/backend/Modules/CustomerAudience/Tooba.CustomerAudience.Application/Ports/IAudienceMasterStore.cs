using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Ports;

/// <summary>درگاه داخلی نوشتن مراجع؛ محدوده باید قبلاً در مرز مجوز پذیرفته شده باشد.</summary>
public interface IAudienceMasterStore
{
    /// <summary>ساخت مرجع فعال.</summary>
    Task<AudienceReference> CreateAsync(AudienceScope scope, AudienceReferenceKind kind, string code,
        IReadOnlyList<AudienceLabelValue> labels, CancellationToken token);
    /// <summary>تغییر ترجمه‌ها با نسخه مورد انتظار.</summary>
    Task<AudienceReference> RenameAsync(AudienceScope scope, AudienceReferenceKind kind, Guid id, long expectedRevision,
        IReadOnlyList<AudienceLabelValue> labels, CancellationToken token);
    /// <summary>بازنشسته کردن بدون حذف.</summary>
    Task<AudienceReference> RetireAsync(AudienceScope scope, AudienceReferenceKind kind, Guid id, long expectedRevision,
        CancellationToken token);
    /// <summary>فعال‌سازی دوباره مرجع بازنشسته با نسخه مورد انتظار.</summary>
    Task<AudienceReference> ReactivateAsync(AudienceScope scope, AudienceReferenceKind kind, Guid id, long expectedRevision,
        CancellationToken token);
}
