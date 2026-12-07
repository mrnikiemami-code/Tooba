using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Contracts.Ports;

/// <summary>خواندن طبقه‌بندی یک مشتری با محدوده مجاز و صفحات کوچک؛ بدون افشای جمعیت گروه.</summary>
public interface ICustomerAudienceAssignments
{
    /// <summary>خواندن صفحه جاری یا تاریخچه؛ حداکثر ۲۰ ردیف و نسخه طبقه‌بندی.</summary>
    Task<AudienceAssignmentPage> ReadAsync(AudienceScope scope, Guid customerUserId, bool currentOnly,
        int page, int pageSize, CancellationToken token);
}
