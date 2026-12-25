using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Offer.Application.Offers.Commands.SetOfferPrice;
using Tooba.Offer.Application.Offers.Queries.GetBundlePrice;
using Tooba.Offer.Contracts.Errors;

namespace Tooba.Offer.Endpoints.Seller;

/// <summary>Seller price-authoring routes; Pricing remains the internal owner of amounts.</summary>
internal static class OfferBundlePriceSellerEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/offers/bundles/{bundleId:guid}/revisions/{revision:long}/price", AuthorAsync);
        group.MapPost("/offers/bundles/prices/{priceId:guid}/retire", RetireAsync);
        group.MapGet("/offers/bundles/prices/{priceId:guid}", ReadAsync);
    }

    private static async Task<IResult> AuthorAsync(Guid bundleId, long revision, BundlePriceBody body,
        ISender sender, IOfferSellerAuthorizer authorizer, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var (actor, seller) = await authorizer.RequireEditAsync(context, token);
        if (body.Amount is null || body.OperationId == Guid.Empty || body.ValidFrom is null || string.IsNullOrWhiteSpace(body.Currency))
            return api.FromFailure(new SemanticError(OfferErrorCodes.PriceAmountRequired));
        return api.From(await sender.Send(new SetBundleBasePriceCommand(bundleId, revision, seller, actor,
            body.OperationId, body.Currency, body.Amount.Value, body.ValidFrom.Value, body.ValidTo), token));
    }

    private static async Task<IResult> ReadAsync(Guid priceId, ISender sender, IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var (_, seller) = await authorizer.RequireAuthorizedAsync(context, token);
        return api.From(await sender.Send(new GetAuthoredBundlePriceQuery(priceId, seller), token));
    }

    private static async Task<IResult> RetireAsync(Guid priceId, ISender sender, IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var (actor, seller) = await authorizer.RequireEditAsync(context, token);
        return api.From(await sender.Send(new RetireBundleBasePriceCommand(priceId, seller, actor), token));
    }
}

/// <summary>Explicit full-bundle base-price amount. Owner, market and channel are never provided by the browser.</summary>
public sealed record BundlePriceBody(Guid OperationId, string Currency, decimal? Amount,
    DateTimeOffset? ValidFrom, DateTimeOffset? ValidTo);
