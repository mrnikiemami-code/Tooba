using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Contracts.Errors;

namespace Tooba.Catalog.Application.Bundles.Queries;

/// <summary>Catalog-owned bounded reference search over the latest immutable revision of each bundle.</summary>
public sealed record BundleReferenceQuery(string? Search, int Page, int PageSize, Guid[]? IncludeIds)
    : IRequest<Result<BundleReferencePage>>;

/// <summary>One component of a latest bundle revision reference row.</summary>
public sealed record BundleReferenceComponentRow(Guid OfferId, decimal Quantity, Guid SellerPartyId);

/// <summary>One latest bundle revision reference row.</summary>
public sealed record BundleReferenceRow(
    Guid Id,
    string Label,
    long BundleRevision,
    string CompositionMode,
    Guid SellerPartyId,
    string Currency,
    IReadOnlyList<BundleReferenceComponentRow>? Components = null,
    bool IsPublishable = false);

/// <summary>Exact page and total count for bundle reference search.</summary>
public sealed record BundleReferencePage(IReadOnlyList<BundleReferenceRow> Items, int TotalCount);

/// <summary>Validates the bounded contract before persistence access.</summary>
public sealed class SearchBundleReferencesHandler(IBundleReferencesReader reader)
    : IRequestHandler<BundleReferenceQuery, Result<BundleReferencePage>>
{
    /// <inheritdoc />
    public async Task<Result<BundleReferencePage>> Handle(BundleReferenceQuery request, CancellationToken token)
    {
        if (request.Page is < 1 or > 100000 || request.PageSize is < 1 or > 20
            || request.Search?.Length > 200
            || request.IncludeIds is { Length: > 20 }
            || request.IncludeIds?.Any(id => id == Guid.Empty) == true
            || (request.IncludeIds is not null
                && (request.Page != 1 || request.IncludeIds.Length > request.PageSize || !string.IsNullOrWhiteSpace(request.Search))))
        {
            return Result.Failure<BundleReferencePage>(new SemanticError(CatalogErrorCodes.ReferenceRequestInvalid));
        }

        return Result.Success(await reader.QueryAsync(request, token));
    }
}

/// <summary>Read port owned by Catalog for bundle reference search.</summary>
public interface IBundleReferencesReader
{
    /// <summary>Queries one bounded page, or a bounded exact-ID set.</summary>
    Task<BundleReferencePage> QueryAsync(BundleReferenceQuery request, CancellationToken token);
}
