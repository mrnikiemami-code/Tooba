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

/// <summary>Bounded owner-authorized resolution for reopening reference criteria.</summary>
public sealed record ResolveAudienceReferencesQuery(AudienceScope Scope, AudienceReferenceKind Kind,
    IReadOnlyList<Guid> Ids) : IRequest<Result<IReadOnlyList<AudienceReference>>>;

/// <summary>Resolve references through the owner contract; retired items remain display facts.</summary>
public sealed class ResolveAudienceReferencesQueryHandler(ICustomerAudienceDirectory directory)
    : IRequestHandler<ResolveAudienceReferencesQuery, Result<IReadOnlyList<AudienceReference>>>
{
    /// <inheritdoc />
    public Task<Result<IReadOnlyList<AudienceReference>>> Handle(ResolveAudienceReferencesQuery r, CancellationToken token) =>
        AudienceOperation.ExecuteAsync(() => directory.ResolveAsync(r.Scope, r.Kind, r.Ids, activeOnly: false, token));
}
