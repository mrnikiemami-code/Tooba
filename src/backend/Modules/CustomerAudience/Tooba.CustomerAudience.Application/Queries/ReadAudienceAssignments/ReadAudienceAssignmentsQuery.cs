using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Ports;

namespace Tooba.CustomerAudience.Application.Queries.ReadAudienceAssignments;

/// <summary>خواندن تاریخچه طبقه‌بندی مشتری مجاز.</summary>
public sealed record ReadAudienceAssignmentsQuery(AudienceScope Scope, Guid CustomerUserId, bool CurrentOnly,
    int Page, int PageSize) : IRequest<Result<AudienceAssignmentPage>>;

/// <summary>اجرای صفحه تاریخچه توسط مالک داده.</summary>
public sealed class ReadAudienceAssignmentsQueryHandler(ICustomerAudienceAssignments directory)
    : IRequestHandler<ReadAudienceAssignmentsQuery, Result<AudienceAssignmentPage>>
{
    /// <inheritdoc />
    public Task<Result<AudienceAssignmentPage>> Handle(ReadAudienceAssignmentsQuery r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => directory.ReadAsync(r.Scope, r.CustomerUserId, r.CurrentOnly, r.Page, r.PageSize, token));
}
