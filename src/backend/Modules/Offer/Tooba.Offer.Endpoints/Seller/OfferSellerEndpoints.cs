using MediatR;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks.Localization;
using Tooba.StoreContext.Contracts.Current;
using Tooba.Offer.Application.Offers.Commands.CreateOffer;
using Tooba.Offer.Application.Offers.Commands.DeleteOffer;
using Tooba.Offer.Application.Offers.Commands.SetOfferCapability;
using Tooba.Offer.Application.Offers.Commands.SetOfferInventory;
using Tooba.Offer.Application.Offers.Commands.SetOfferAllocation;
using Tooba.Offer.Application.Offers.Commands.SetOfferPrice;
using Tooba.Offer.Application.Offers.Commands.UpdateOffer;
using Tooba.Offer.Application.Offers.Queries.FindActiveOffer;
using Tooba.Offer.Application.Offers.Queries.GetAllowedOfferChannels;
using Tooba.Offer.Application.Offers.Queries.GetOfferCurrencies;
using Tooba.Offer.Application.Offers.Queries.GetOfferReturnPolicy;
using Tooba.Offer.Application.Offers.Queries.GetOffer;
using Tooba.Offer.Application.Offers.Queries.GetOfferHistory;
using Tooba.Offer.Application.Offers.Queries.GetOfferShippingMethods;
using Tooba.Offer.Application.Offers.Queries.ListSellerOffers;
using Tooba.Offer.Application.Offers.Queries.QueryOffers;
using Tooba.Offer.Application.Offers.Queries.References;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Errors;
using Tooba.Offer.Endpoints.Admin;
using Tooba.Offer.Endpoints.Errors;

namespace Tooba.Offer.Endpoints.Seller;

/// <summary>
/// Thin seller Offer HTTP routes — success/failure mapped through <see cref="ApiResponseFactory"/>.
/// </summary>
public static class OfferSellerEndpoints
{
    /// <summary>Maps Offer routes on the seller route group.</summary>
    public static void Map(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapGet("/offers", ListOffersAsync);
        group.MapPost("/offers/query", QueryOffersAsync);
        group.MapGet("/offers/references", ReferencesAsync);
        group.MapGet("/offers/allowed-channels", AllowedChannelsAsync);
        group.MapGet("/offers/currencies", CurrenciesAsync);
        group.MapGet("/offers/return-policy", ReturnPolicyAsync);
        group.MapGet("/offers/active-listing", FindActiveAsync);
        group.MapPost("/offers", CreateOfferAsync);
        group.MapGet("/offers/{offerId:guid}", GetOfferAsync);
        group.MapGet("/offers/{offerId:guid}/history", HistoryAsync);
        group.MapGet("/offers/{offerId:guid}/shipping-methods", ShippingMethodsAsync);
        group.MapPatch("/offers/{offerId:guid}", PatchOfferAsync);
        group.MapMethods("/offers/{offerId:guid}/price", ["POST", "PUT"], WriteOfferPriceAsync);
        group.MapMethods("/offers/{offerId:guid}/inventory", ["POST", "PUT"], WriteOfferInventoryAsync);
        group.MapMethods("/offers/{offerId:guid}/capability", ["POST", "PUT"], WriteOfferCapabilityAsync);
        group.MapMethods("/offers/{offerId:guid}/allocation", ["POST", "PUT"], WriteOfferAllocationAsync);
        group.MapMethods("/offers/{offerId:guid}/offered-quantity", ["POST", "PUT"], WriteOfferAllocationAsync);
        group.MapPost("/offers/{offerId:guid}/delete", DeleteOfferAsync);
        group.MapPost("/offers/delete-bulk", DeleteOffersBulkAsync);
    }

    private static async Task<IResult> ListOffersAsync(
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        IRequestLocaleResolver localeResolver,
        HttpContext context,
        CancellationToken token)
    {
        var (_, sellerId) = await authorizer.RequireAuthorizedAsync(context, token);
        var result = await sender.Send(new ListSellerOffersQuery(sellerId, localeResolver.ResolveRequestLocale(context).Name), token);
        return api.From(result);
    }

    private static async Task<IResult> QueryOffersAsync(
        GridQueryRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        IRequestLocaleResolver localeResolver,
        HttpContext context,
        CancellationToken token)
    {
        var (_, sellerId) = await authorizer.RequireAuthorizedAsync(context, token);
        var result = await sender.Send(new QuerySellerOffersQuery(sellerId, body, localeResolver.ResolveRequestLocale(context).Name), token);
        return api.From(result);
    }

    private static async Task<IResult> ReferencesAsync(Guid[] includeId, ISender sender,
        IOfferSellerAuthorizer authorizer, IRequestLocaleResolver localeResolver,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var (_, sellerId) = await authorizer.RequireAuthorizedAsync(context, token);
        return api.From(await sender.Send(new GetOfferReferencesQuery(includeId,
            localeResolver.ResolveRequestLocale(context).Name, sellerId), token));
    }

    private static async Task<IResult> AllowedChannelsAsync(
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireAuthorizedAsync(context, token);
        return api.From(await sender.Send(new GetAllowedOfferChannelsQuery(), token));
    }


    private static async Task<IResult> ReturnPolicyAsync(
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireAuthorizedAsync(context, token);
        return api.From(await sender.Send(new GetOfferReturnPolicyQuery(), token));
    }

    private static async Task<IResult> CurrenciesAsync(
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireAuthorizedAsync(context, token);
        return api.From(await sender.Send(new GetOfferCurrenciesQuery(), token));
    }
    private static async Task<IResult> FindActiveAsync(
        Guid catalogVariantId,
        string? channel,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ICurrentStoreCommerceContext storeCommerce,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (_, sellerId) = await authorizer.RequireAuthorizedAsync(context, token);
        var resolved = OfferChannelRequestResolver.ResolveOptional(channel, storeCommerce.Current?.SalesChannel);
        var result = await sender.Send(
            new FindActiveOfferQuery(sellerId, catalogVariantId, resolved), token);
        // Explicit successful absence: do not let a nullable JSON body become an ambiguous empty response.
        return !result.IsFailure && result.Value is null ? api.From(Tooba.BuildingBlocks.Results.Result.Success()) : api.From(result);
    }

    private static async Task<IResult> CreateOfferAsync(
        SellerOfferCreateRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ICurrentStoreCommerceContext storeCommerce,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireCreateAsync(context, token);
        var channel = OfferChannelRequestResolver.ResolveRequired(body.Channel, storeCommerce.Current?.SalesChannel);
        var result = await sender.Send(new CreateOfferCommand(
            body.CatalogVariantId, sellerId, channel, body.SellerSku,
            body.Status, body.ReturnPolicyChoice, body.CustomReturnWindowDays, body.MinimumOrderQuantity, body.MaximumOrderQuantity, RequestId: body.RequestId, ActorUserId: actorUserId, GiftOnly: body.GiftOnly), token);
        if (result.IsFailure)
            return api.From(result);
        return api.Created($"/v1/seller/offers/{result.Value.OfferId}", result);
    }


    private static async Task<IResult> GetOfferAsync(
        Guid offerId,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        IRequestLocaleResolver localeResolver,
        HttpContext context,
        CancellationToken token)
    {
        var (_, sellerId) = await authorizer.RequireAuthorizedAsync(context, token);
        var result = await sender.Send(new GetOfferQuery(offerId, sellerId, localeResolver.ResolveRequestLocale(context).Name), token);
        return api.From(result);
    }

    private static async Task<IResult> ShippingMethodsAsync(
        Guid offerId, ISender sender, IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api, IRequestLocaleResolver localeResolver,
        HttpContext context, CancellationToken token)
    {
        var (_, sellerId) = await authorizer.RequireAuthorizedAsync(context, token);
        return api.From(await sender.Send(new GetOfferShippingMethodsQuery(
            offerId, localeResolver.ResolveRequestLocale(context).Name, SellerPartyId: sellerId), token));
    }

    private static async Task<IResult> HistoryAsync(
        Guid offerId,
        int? page,
        int? pageSize,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (_, sellerId) = await authorizer.RequireAuthorizedAsync(context, token);
        var result = await sender.Send(
            new GetOfferHistoryQuery(offerId, sellerId, page ?? 1, pageSize ?? 20), token);
        return api.From(result);
    }

    private static async Task<IResult> PatchOfferAsync(
        Guid offerId,
        SellerOfferPatchRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireEditAsync(context, token);
        var result = await sender.Send(new UpdateOfferCommand(
            offerId, sellerId, body.SellerSku, body.Status, body.ReturnPolicyChoice,
            body.CustomReturnWindowDays, body.MinimumOrderQuantity, body.MaximumOrderQuantity,
            body.ClearOrderQuantityLimits, body.ExpectedVersion ?? string.Empty, actorUserId), token);
        return api.From(result);
    }

    private static async Task<IResult> WriteOfferPriceAsync(
        Guid offerId,
        SellerOfferPriceWriteRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireEditAsync(context, token);
        if ((!body.Retire && body.Amount is null) || (body.Retire && (body.Amount is not null || string.IsNullOrWhiteSpace(body.Currency))))
            return api.FromFailure(new SemanticError(OfferErrorCodes.PriceAmountRequired));
        var result = await sender.Send(new SetOfferPriceCommand(
            offerId, sellerId, body.Amount ?? 0m, body.Currency, body.Market, body.ExpectedVersion, actorUserId, body.OperationId ?? Guid.Empty, Retire: body.Retire), token);
        return api.From(result);
    }

    private static async Task<IResult> WriteOfferCapabilityAsync(
        Guid offerId,
        SellerOfferCapabilityWriteRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireEditAsync(context, token);
        var result = await sender.Send(new SetOfferCapabilityCommand(
            offerId, sellerId, body.SaleCapable, body.GiftCapable, actorUserId), token);
        return api.From(result);
    }

    private static async Task<IResult> WriteOfferAllocationAsync(
        Guid offerId,
        SellerOfferAllocationWriteRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireEditAsync(context, token);
        var result = await sender.Send(new SetOfferAllocationCommand(
            offerId, sellerId, body.Quantity, body.ExpectedVersion, actorUserId, body.OperationId ?? Guid.Empty), token);
        return api.From(result);
    }

    private static async Task<IResult> WriteOfferInventoryAsync(
        Guid offerId,
        SellerOfferInventoryWriteRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireEditAsync(context, token);
        var result = await sender.Send(new SetOfferInventoryCommand(
            offerId, sellerId, body.OnHand, body.Reason, body.StockItemId, body.ExpectedVersion, actorUserId, body.OperationId ?? Guid.Empty, false), token);
        return api.From(result);
    }
    private static async Task<IResult> DeleteOfferAsync(
        Guid offerId,
        OfferDeleteHttpRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        IIdGenerator ids,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireEditAsync(context, token);
        if (!TryParseVersion(body.ExpectedVersion, out var version))
            throw new SemanticException(
                new SemanticError(OfferErrorCodes.DeletionRequestInvalid));
        var result = await sender.Send(new DeleteOfferCommand(
            offerId, sellerId, version, body.OperationId ?? ids.NewId(), actorUserId), token);
        if (result.IsFailure) return api.From(result);
        return api.From(Result.Success(new OfferDeleteHttpResult(offerId, result.Value.Replayed ? "replayed" : "deleted", null,
            result.Value.OperationId.ToString())));
    }

    private static async Task<IResult> DeleteOffersBulkAsync(
        OfferBulkDeleteHttpRequest body,
        ISender sender,
        IOfferSellerAuthorizer authorizer,
        ApiResponseFactory api,
        IIdGenerator ids,
        HttpContext context,
        CancellationToken token)
    {
        var (actorUserId, sellerId) = await authorizer.RequireEditAsync(context, token);
        var items = body.Items ?? [];
        if (items.Count == 0 || items.Count > 100)
            throw new SemanticException(
                new SemanticError(OfferErrorCodes.DeletionRequestInvalid));
        var results = new List<OfferDeleteHttpResult>(items.Count);
        foreach (var item in items.GroupBy(x => x.OfferId).Select(group => group.First()))
        {
            var operationId = item.OperationId ?? ids.NewId();
            if (item.OfferId == Guid.Empty || operationId == Guid.Empty || !TryParseVersion(item.ExpectedVersion, out var version))
            {
                results.Add(new OfferDeleteHttpResult(item.OfferId, "invalid", OfferErrorCodes.DeletionRequestInvalid, operationId.ToString()));
                continue;
            }
            var result = await sender.Send(new DeleteOfferCommand(item.OfferId, sellerId, version, operationId, actorUserId), token);
            results.Add(result.IsSuccess
                ? new OfferDeleteHttpResult(item.OfferId, result.Value.Replayed ? "replayed" : "deleted", null, operationId.ToString())
                : new OfferDeleteHttpResult(item.OfferId, "failed", result.Errors.Count > 0 ? result.Errors[0].Code : null, operationId.ToString()));
        }
        return api.From(Result.Success(new OfferBulkDeleteHttpResponse(results)));
    }

    private static bool TryParseVersion(string? raw, out DateTimeOffset value) =>
        DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value)
        && value != default;
}



