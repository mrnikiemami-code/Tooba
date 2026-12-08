using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Assignments.Ports;

/// <summary>پورت خصوصی خواندن اعضای یک مرجع در محدوده دقیق؛ بدون دسترسی مستقیم به داده سایر ماژول‌ها.</summary>
public interface IAudienceMemberDirectory
{
    Task<AudienceMemberPage> ListAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId,
        string? search, int page, int pageSize, CancellationToken token);
}
