using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application.Bundles.Commands;
using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Application.Bundles.Queries;
using Tooba.Catalog.Contracts.Errors;

namespace Tooba.Catalog.Endpoints.Seller;

/// <summary>
/// Seller-owned Catalog bundle composition HTTP. The authenticated seller panel actor is the
/// only authority for the owning seller Party; a submitted foreign seller identity is refused.
/// </summary>
public static class CatalogBundleSellerEndpoints
{
    /// <summary>Maps the seller-owned immutable bundle revision routes.</summary>
    public static void MapCatalogBundleSellerEndpoints(this IEndpointRouteBuilder app)
    {
        var seller = app.MapGroup("/v1/seller/catalog/bundles");
        seller.MapGet("/references", ReferencesAsync);
        seller.MapPost("/{bundleId:guid}/revisions", CreateRevisionAsync);
        seller.MapGet("/{bundleId:guid}/revisions/{bundleRevision:long}", GetRevisionAsync);
    }

    private static async Task<IResult> ReferencesAsync(string? search, int? page, int? pageSize,
        Guid[]? includeId, string[]? includeRevision, ISender sender, ApiResponseFactory api,
        ICatalogSellerAuthorizer auth, HttpContext http, CancellationToken token)
    {
        var (_, sellerPartyId) = await auth.RequireAuthorizedAsync(http, token);
        return api.From(await sender.Send(new BundleReferenceQuery(search, page ?? 1, pageSize ?? 20,
            http.Request.Query.ContainsKey("includeId") ? includeId : null, sellerPartyId,
            http.Request.Query.ContainsKey("includeRevision")
                ? (includeRevision ?? []).Select(BundleReferenceQuery.ParseRevisionKey).ToArray() : null), token));
    }

    private static async Task<IResult> CreateRevisionAsync(
        Guid bundleId,
        CreateBundleRevisionBody body,
        ISender sender,
        ApiResponseFactory api,
        ICatalogSellerAuthorizer auth,
        CatalogSellerMutationGuard mutationGuard,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var (actorUserId, sellerPartyId) = await auth.RequireAuthorizedAsync(http, cancellationToken);
        await mutationGuard.RequireAsync(actorUserId, sellerPartyId, cancellationToken);
        if (body.SellerPartyId != Guid.Empty && body.SellerPartyId != sellerPartyId)
        {
            return api.From(Invalid<BundleRevisionView>());
        }

        var components = body.Components ?? [];
        if (components.Any(c => c.SellerPartyId != Guid.Empty && c.SellerPartyId != sellerPartyId))
        {
            return api.From(Invalid<BundleRevisionView>());
        }

        var model = new BundleRevisionWriteModel(
            bundleId,
            body.BundleRevision,
            body.CompositionMode,
            sellerPartyId,
            body.Currency,
            body.CompositionFingerprint,
            components.Select(c => new BundleComponentWriteModel(c.OfferId, c.Quantity, sellerPartyId)).ToList());
        var result = await sender.Send(new CreateBundleRevisionCommand(model), cancellationToken);
        if (result.IsFailure)
        {
            return api.From(result);
        }

        return api.Created($"/v1/seller/catalog/bundles/{bundleId}/revisions/{result.Value.BundleRevision}", result);
    }

    private static async Task<IResult> GetRevisionAsync(
        Guid bundleId,
        long bundleRevision,
        ISender sender,
        ApiResponseFactory api,
        ICatalogSellerAuthorizer auth,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var (_, sellerPartyId) = await auth.RequireAuthorizedAsync(http, cancellationToken);
        var result = await sender.Send(new GetBundleRevisionQuery(bundleId, bundleRevision), cancellationToken);
        if (result.IsSuccess && result.Value.SellerPartyId != sellerPartyId)
        {
            return api.From(Invalid<BundleRevisionView>());
        }

        return api.From(result);
    }

    private static Result<T> Invalid<T>() =>
        Result.Failure<T>(new SemanticError(CatalogErrorCodes.ReferenceRequestInvalid));
}

/// <summary>POST body for creating one immutable bundle revision owned by the caller seller.</summary>
public sealed record CreateBundleRevisionBody(
    long BundleRevision,
    string CompositionMode,
    Guid SellerPartyId,
    string Currency,
    string? CompositionFingerprint,
    List<BundleComponentBody>? Components);

/// <summary>POST body component of a bundle revision.</summary>
public sealed record BundleComponentBody(
    Guid OfferId,
    decimal Quantity,
    Guid SellerPartyId);
