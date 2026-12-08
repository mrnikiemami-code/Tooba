using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Assignments.Queries;

/// <summary>خواندن اعضای جاری یک گروه یا سطح با جستجوی مالک داده مشتری.</summary>
public sealed record ListAudienceMembersQuery(AudienceScope Scope, AudienceReferenceKind Kind, Guid ReferenceId,
    string? Search, int Page, int PageSize) : IRequest<Result<AudienceMemberPage>>;

public sealed class ListAudienceMembersQueryHandler(IAudienceMemberDirectory directory)
    : IRequestHandler<ListAudienceMembersQuery, Result<AudienceMemberPage>>
{
    public Task<Result<AudienceMemberPage>> Handle(ListAudienceMembersQuery r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => directory.ListAsync(r.Scope, r.Kind, r.ReferenceId, r.Search, r.Page, r.PageSize, token));
}
