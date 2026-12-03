using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Contracts.Errors;

namespace Tooba.Catalog.Application.References;

/// <summary>Catalog-owned bounded reference search or exact-ID reread. No commercial mutations.</summary>
public sealed record CatalogReferenceQuery(string Kind, string Locale, string? Search, int Page, int PageSize, Guid[]? IncludeIds)
    : IRequest<Result<CatalogReferencePage>>;
/// <summary>Stable catalog reference and human-readable presentation.</summary>
public sealed record CatalogReferenceRow(Guid Id, string Label, Guid? ParentId = null);
/// <summary>Exact page and count, scoped to the requested catalog reference kind.</summary>
public sealed record CatalogReferencePage(IReadOnlyList<CatalogReferenceRow> Items, int TotalCount);
/// <summary>Read port owned by Catalog.</summary>
public interface ICatalogReferenceReader
{
    /// <summary>Queries one bounded page, or a bounded exact-ID set.</summary>
    Task<CatalogReferencePage> QueryAsync(CatalogReferenceQuery request, CancellationToken token);
}
/// <summary>Validates the bounded contract before persistence access.</summary>
public sealed class CatalogReferenceHandler(ICatalogReferenceReader reader) : IRequestHandler<CatalogReferenceQuery, Result<CatalogReferencePage>>
{
    /// <inheritdoc />
    public async Task<Result<CatalogReferencePage>> Handle(CatalogReferenceQuery request, CancellationToken token)
    {
        if (request.Kind is not ("brand" or "category" or "product" or "variant")
            || string.IsNullOrWhiteSpace(request.Locale) || request.Locale.Length > 32
            || request.Page is < 1 or > 100000 || request.PageSize is < 1 or > 20
            || request.Search?.Length > 200
            || request.IncludeIds is { Length: > 20 }
            || request.IncludeIds?.Any(id => id == Guid.Empty) == true
            || (request.IncludeIds is not null && (request.Page != 1 || request.IncludeIds.Length > request.PageSize || !string.IsNullOrWhiteSpace(request.Search))))
            return Result.Failure<CatalogReferencePage>(new SemanticError(CatalogErrorCodes.ReferenceRequestInvalid));
        return Result.Success(await reader.QueryAsync(request, token));
    }
}
