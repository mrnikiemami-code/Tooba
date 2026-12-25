using System.Globalization;
using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Contracts.Errors;

namespace Tooba.Catalog.Application.Bundles.Queries;

/// <summary>Catalog-owned bounded reference search over latest or explicit immutable bundle revisions.</summary>
public sealed record BundleReferenceQuery(string? Search, int Page, int PageSize, Guid[]? IncludeIds,
    Guid? SellerPartyId = null, BundleReferenceRevisionKey[]? IncludeRevisions = null)
    : IRequest<Result<BundleReferencePage>>
{
    /// <summary>Parses an exact bundle-id@revision transport key; malformed keys fail handler validation.</summary>
    public static BundleReferenceRevisionKey ParseRevisionKey(string value)
    {
        var parts = (value ?? string.Empty).Split('@');
        return parts.Length == 2 && Guid.TryParseExact(parts[0], "D", out var id)
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
            ? new BundleReferenceRevisionKey(id, revision) : new BundleReferenceRevisionKey(Guid.Empty, 0);
    }
}

/// <summary>Exact immutable identity for a bounded historical bundle reference read.</summary>
public sealed record BundleReferenceRevisionKey(Guid BundleId, long BundleRevision);

/// <summary>One component of an immutable bundle revision reference row.</summary>
public sealed record BundleReferenceComponentRow(Guid OfferId, decimal Quantity, Guid SellerPartyId);

/// <summary>One immutable bundle revision reference row; IsPublishable describes the composition mode, not sale or stock.</summary>
public sealed record BundleReferenceRow(
    Guid Id,
    string Label,
    long BundleRevision,
    string CompositionMode,
    Guid SellerPartyId,
    string Currency,
    IReadOnlyList<BundleReferenceComponentRow>? Components = null,
    bool IsPublishable = false,
    string? CompositionFingerprint = null,
    string? GateCode = null);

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
            || request.SellerPartyId == Guid.Empty
            || request.IncludeIds is { Length: > 20 }
            || (request.IncludeRevisions is { } keys && (keys.Length is < 1 or > 20
                || request.IncludeIds is not null || request.Page != 1 || keys.Length > request.PageSize
                || !string.IsNullOrWhiteSpace(request.Search) || keys.Distinct().Count() != keys.Length
                || keys.Any(key => key is null || key.BundleId == Guid.Empty || key.BundleRevision < 1)))
            || request.IncludeIds?.Any(id => id == Guid.Empty) == true
            || (request.IncludeIds is not null
                && (request.Page != 1 || request.IncludeIds.Length > request.PageSize || request.IncludeIds.Distinct().Count() != request.IncludeIds.Length || !string.IsNullOrWhiteSpace(request.Search))))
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
