using MediatR;
using Tooba.Catalog.Application.Bundles.Queries;
using Tooba.Catalog.Application.References;
using Tooba.BuildingBlocks.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Catalog.Application.Seller.Queries;

#pragma warning disable CS1591
namespace Tooba.Catalog.Endpoints.Admin;

/// <summary>Admin published Catalog variant picker for the AdminShell Offer create form.</summary>
public static class CatalogOfferPickerAdminEndpoints
{
    public static void MapCatalogOfferPickerAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/v1/admin/catalog");
        group.MapGet("/variants", ListVariantsAsync);
        group.MapGet("/references/{kind}", ReferencesAsync);
        group.MapGet("/bundles/references", BundleReferencesAsync);
        group.MapGet("/products", ListProductsAsync);
        group.MapGet("/products/{productId:guid}/variants", ListProductVariantsAsync);
    }

    private static async Task<IResult> ReferencesAsync(
        string kind, string? search, int? page, int? pageSize, Guid[]? includeId,
        ISender sender, ApiResponseFactory api, ICatalogAdminAuthorizer auth,
        IRequestLocaleResolver locales, HttpContext http, CancellationToken token)
    {
        await auth.RequireAuthorizedAsync(http, token);
        return api.From(await sender.Send(new CatalogReferenceQuery(kind, locales.ResolveRequestLocale(http).Name,
            search, page ?? 1, pageSize ?? 20, http.Request.Query.ContainsKey("includeId") ? includeId : null), token));
    }

    private static async Task<IResult> BundleReferencesAsync(
        string? search, int? page, int? pageSize, Guid[]? includeId, string[]? includeRevision,
        ISender sender, ApiResponseFactory api, ICatalogAdminAuthorizer auth,
        HttpContext http, CancellationToken token)
    {
        await auth.RequireAuthorizedAsync(http, token);
        return api.From(await sender.Send(
            new BundleReferenceQuery(
                search, page ?? 1, pageSize ?? 20, http.Request.Query.ContainsKey("includeId") ? includeId : null,
                IncludeRevisions: http.Request.Query.ContainsKey("includeRevision")
                    ? (includeRevision ?? []).Select(BundleReferenceQuery.ParseRevisionKey).ToArray() : null),
            token));
    }

    private static async Task<IResult> ListProductsAsync(
        string? search,
        int? page,
        int? pageSize,
        string? locale,
        ISender sender,
        ApiResponseFactory api,
        ICatalogAdminAuthorizer auth,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        await auth.RequireAuthorizedAsync(http, cancellationToken);
        return api.From(await sender.Send(
            new SearchPublishedProductsQuery(null, search, page ?? 1, pageSize ?? 20, locale),
            cancellationToken));
    }

    private static async Task<IResult> ListProductVariantsAsync(
        Guid productId,
        string? locale,
        ISender sender,
        ApiResponseFactory api,
        ICatalogAdminAuthorizer auth,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        await auth.RequireAuthorizedAsync(http, cancellationToken);
        return api.From(await sender.Send(
            new ListPublishedProductVariantsQuery(productId, null, locale),
            cancellationToken));
    }

    private static async Task<IResult> ListVariantsAsync(
        string? search,
        int? page,
        int? pageSize,
        ISender sender,
        ApiResponseFactory api,
        ICatalogAdminAuthorizer auth,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        await auth.RequireAuthorizedAsync(http, cancellationToken);
        return api.From(await sender.Send(
            new SearchPublishedCatalogVariantsQuery(null, search, page ?? 1, pageSize ?? 20),
            cancellationToken));
    }
}

