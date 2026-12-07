using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Composition;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Ports;

namespace Tooba.CustomerAudience.Application.Queries.ListAudienceReferences;

/// <summary>خواندن صفحه محدود مرجع در محدوده تأیید شده.</summary>
public sealed record ListAudienceReferencesQuery(AudienceScope Scope, AudienceReferenceKind Kind, bool ActiveOnly,
    string? Search, int Page, int PageSize) : IRequest<Result<AudienceReferencePage>>;

/// <summary>اجرای خواندن از قرارداد مالک مرجع.</summary>
public sealed class ListAudienceReferencesQueryHandler(ICustomerAudienceDirectory directory)
    : IRequestHandler<ListAudienceReferencesQuery, Result<AudienceReferencePage>>
{
    /// <inheritdoc />
    public Task<Result<AudienceReferencePage>> Handle(ListAudienceReferencesQuery r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => directory.ListAsync(r.Scope, r.Kind, r.ActiveOnly, r.Search, r.Page, r.PageSize, token));
}
