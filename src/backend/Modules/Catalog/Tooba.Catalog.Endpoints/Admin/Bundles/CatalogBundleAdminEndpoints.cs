using MediatR;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Catalog.Application.Bundles.Commands;
using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Application.Bundles.Queries;
using Tooba.Catalog.Endpoints.Admin;

namespace Tooba.Catalog.Endpoints.Admin.Bundles;

/// <summary>Admin Catalog bundle composition HTTP — Catalog-owned via MediatR + ApiResponseFactory.</summary>
public static class CatalogBundleAdminEndpoints
{
    /// <summary>Maps immutable bundle revision routes.</summary>
    public static void MapCatalogBundleAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/v1/admin/catalog/bundles");
        admin.MapPost("/{bundleId:guid}/revisions", CreateRevisionAsync);
        admin.MapGet("/{bundleId:guid}/revisions/{bundleRevision:long}", GetRevisionAsync);
    }

    private static async Task<IResult> CreateRevisionAsync(
        Guid bundleId,
        CreateBundleRevisionBody body,
        ISender sender,
        ApiResponseFactory api,
        ICatalogAdminAuthorizer auth,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        await auth.RequireAuthorizedAsync(http, cancellationToken);
        var model = new BundleRevisionWriteModel(
            bundleId,
            body.BundleRevision,
            body.CompositionMode,
            body.SellerPartyId,
            body.Currency,
            body.CompositionFingerprint,
            (body.Components ?? []).Select(c => new BundleComponentWriteModel(c.OfferId, c.Quantity, c.SellerPartyId)).ToList());
        var result = await sender.Send(new CreateBundleRevisionCommand(model), cancellationToken);
        if (result.IsFailure)
        {
            return api.From(result);
        }

        return api.Created($"/v1/admin/catalog/bundles/{bundleId}/revisions/{result.Value.BundleRevision}", result);
    }

    private static async Task<IResult> GetRevisionAsync(
        Guid bundleId,
        long bundleRevision,
        ISender sender,
        ApiResponseFactory api,
        ICatalogAdminAuthorizer auth,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        await auth.RequireAuthorizedAsync(http, cancellationToken);
        return api.From(await sender.Send(new GetBundleRevisionQuery(bundleId, bundleRevision), cancellationToken));
    }
}

/// <summary>POST body for creating one immutable bundle revision.</summary>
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
