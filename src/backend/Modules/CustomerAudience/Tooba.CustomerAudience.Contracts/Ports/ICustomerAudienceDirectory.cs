using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Contracts.Ports;

/// <summary>قرارداد خواندن مراجع؛ مصرف‌کننده باید محدوده مجاز را از مرز معتبر دریافت کند.</summary>
public interface ICustomerAudienceDirectory
{
    /// <summary>صفحه‌بندی مراجع فعال یا تاریخی؛ حداکثر ۲۰ ردیف.</summary>
    Task<AudienceReferencePage> ListAsync(AudienceScope scope, AudienceReferenceKind kind, bool activeOnly,
        string? search, int page, int pageSize, CancellationToken token);

    /// <summary>پذیرش اتمیک حداکثر ۲۰۰ شناسه متمایز از نوع و محدوده دقیق؛ بدون نتیجه ناقص.</summary>
    Task<IReadOnlyList<AudienceReference>> ResolveAsync(AudienceScope scope, AudienceReferenceKind kind,
        IReadOnlyList<Guid> ids, bool activeOnly, CancellationToken token);
}
