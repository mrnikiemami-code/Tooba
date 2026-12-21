using MediatR;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Localization;
using Tooba.StoreContext.Contracts.Current;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Offer.Application.Offers.Commands.CreateOffer;
using Tooba.Offer.Application.Offers.Commands.DeleteOffer;
using Tooba.Offer.Application.Offers.Commands.SetOfferInventory;
using Tooba.Offer.Application.Offers.Commands.SetOfferAllocation;
using Tooba.Offer.Application.Offers.Commands.SetOfferPrice;
using Tooba.Offer.Application.Offers.Commands.UpdateOffer;
using Tooba.Offer.Application.Offers.Queries.FindActiveOffer;
using Tooba.Offer.Application.Offers.Queries.GetAllowedOfferChannels;
using Tooba.Offer.Application.Offers.Queries.GetOfferCurrencies;
using Tooba.Offer.Application.Offers.Queries.References;
using Tooba.Offer.Application.Offers.Queries.GetOfferReturnPolicy;
using Tooba.Offer.Application.Offers.Queries.GetOfferCreationCapabilities;
using Tooba.Offer.Application.Offers.Queries.GetOffer;
using Tooba.Offer.Application.Offers.Queries.GetOfferHistory;
using Tooba.Offer.Application.Offers.Queries.QueryOffers;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Errors;
using Tooba.Offer.Endpoints.Errors;

#pragma warning disable CS1591
namespace Tooba.Offer.Endpoints.Admin;

/// <summary>Admin-managed Offer create/read/edit on the existing admin prefix.</summary>
public static class OfferAdminEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.MapPost("/offers/query", QueryAsync);
        group.MapGet("/offers/allowed-channels", AllowedChannelsAsync);
        group.MapGet("/offers/currencies", CurrenciesAsync);
        group.MapGet("/offers/effective-market", EffectiveMarketAsync);
        group.MapGet("/offers/market-references", MarketReferencesAsync);
        group.MapGet("/offers/references", ReferencesAsync);
        group.MapGet("/offers/return-policy", ReturnPolicyAsync);
        group.MapGet("/offers/creation-capabilities", CreationCapabilitiesAsync);
        group.MapGet("/offers/active-listing", FindActiveAsync);
        group.MapPost("/offers", CreateAsync);
        group.MapGet("/offers/{offerId:guid}", GetAsync);
        group.MapGet("/offers/{offerId:guid}/history", HistoryAsync);
        group.MapPatch("/offers/{offerId:guid}", PatchAsync);
        group.MapMethods("/offers/{offerId:guid}/price", ["POST", "PUT"], PriceAsync);
        group.MapMethods("/offers/{offerId:guid}/inventory", ["POST", "PUT"], InventoryAsync);
        group.MapMethods("/offers/{offerId:guid}/allocation", ["POST", "PUT"], AllocationAsync);
        group.MapMethods("/offers/{offerId:guid}/offered-quantity", ["POST", "PUT"], AllocationAsync);
        group.MapPost("/offers/{offerId:guid}/delete", DeleteAsync);
        group.MapPost("/offers/delete-bulk", DeleteBulkAsync);
    }

    private static async Task<IResult> DeleteAsync(
        Guid offerId,
        OfferDeleteHttpRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        IIdGenerator ids,
        HttpContext context,
        CancellationToken token)
    {
        var actorUserId = await authorizer.RequireEditAsync(context, token);
        var owner = await SellerOfAsync(sender, offerId, token);
        var sellerId = owner.IsSuccess ? owner.Value : body.SellerPartyId;
        if (sellerId is not Guid resolvedSeller || resolvedSeller == Guid.Empty)
            return owner.IsFailure ? api.From(owner) : api.From(Result.Failure<OfferDeleteHttpResult>(new SemanticError(OfferErrorCodes.NotFound)));
        if (!TryParseVersion(body.ExpectedVersion, out var version))
            throw new SemanticException(
                new SemanticError(OfferErrorCodes.DeletionRequestInvalid));
        var result = await sender.Send(new DeleteOfferCommand(
            offerId, resolvedSeller, version, body.OperationId ?? ids.NewId(), actorUserId), token);
        if (result.IsFailure) return api.From(result);
        return api.From(Result.Success(new OfferDeleteHttpResult(offerId, result.Value.Replayed ? "replayed" : "deleted", null,
            result.Value.OperationId.ToString())));
    }

    private static async Task<IResult> DeleteBulkAsync(
        OfferBulkDeleteHttpRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        IIdGenerator ids,
        HttpContext context,
        CancellationToken token)
    {
        var actorUserId = await authorizer.RequireEditAsync(context, token);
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
            var owner = await SellerOfAsync(sender, item.OfferId, token);
            var sellerId = owner.IsSuccess ? owner.Value : item.SellerPartyId;
            if (sellerId is not Guid resolvedSeller || resolvedSeller == Guid.Empty)
            {
                results.Add(new OfferDeleteHttpResult(item.OfferId, "not_found", OfferErrorCodes.NotFound, operationId.ToString()));
                continue;
            }
            var result = await sender.Send(new DeleteOfferCommand(item.OfferId, resolvedSeller, version, operationId, actorUserId), token);
            results.Add(result.IsSuccess
                ? new OfferDeleteHttpResult(item.OfferId, result.Value.Replayed ? "replayed" : "deleted", null, operationId.ToString())
                : new OfferDeleteHttpResult(item.OfferId, "failed", result.Errors.Count > 0 ? result.Errors[0].Code : null, operationId.ToString()));
        }
        return api.From(Result.Success(new OfferBulkDeleteHttpResponse(results)));
    }

    private static bool TryParseVersion(string? raw, out DateTimeOffset value) =>
        DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value)
        && value != default;

    private static async Task<IResult> QueryAsync(
        GridQueryRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        IRequestLocaleResolver localeResolver,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new QueryAdminOffersQuery(body, localeResolver.ResolveRequestLocale(context).Name), token));
    }

    private static async Task<IResult> AllowedChannelsAsync(
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new GetAllowedOfferChannelsQuery(), token));
    }


    private static async Task<IResult> CreationCapabilitiesAsync(
        ISender sender, IOfferAdminAuthorizer authorizer, IOfferFulfillmentAdminAuthorizer fulfillmentAuthorizer,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        await authorizer.RequireEditAsync(context, token);
        await fulfillmentAuthorizer.RequireManageAsync(context, token);
        return api.From(await sender.Send(new GetOfferCreationCapabilitiesQuery(), token));
    }

    private static async Task<IResult> ReturnPolicyAsync(
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new GetOfferReturnPolicyQuery(), token));
    }

    private static async Task<IResult> MarketReferencesAsync(
        string? search, int? page, int? pageSize, string[]? includeCode, ISender sender,
        IOfferAdminAuthorizer authorizer, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new GetAllowedMarketReferencesQuery(search, page ?? 1, pageSize ?? 20,
            context.Request.Query.ContainsKey("includeCode") ? includeCode : null), token));
    }

    private static async Task<IResult> EffectiveMarketAsync(ISender sender, IOfferAdminAuthorizer authorizer, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new GetEffectiveMarketQuery(), token));
    }

    private static async Task<IResult> ReferencesAsync(Guid[] includeId, ISender sender, IOfferAdminAuthorizer authorizer, IRequestLocaleResolver locales, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new GetOfferReferencesQuery(includeId, locales.ResolveRequestLocale(context).Name), token));
    }

    private static async Task<IResult> CurrenciesAsync(
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new GetOfferCurrenciesQuery(), token));
    }
    private static async Task<IResult> FindActiveAsync(
        Guid sellerPartyId,
        Guid catalogVariantId,
        string? channel,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ICurrentStoreCommerceContext storeCommerce,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        var resolved = OfferChannelRequestResolver.ResolveOptional(channel, storeCommerce.Current?.SalesChannel);
        var result = await sender.Send(
            new FindActiveOfferQuery(sellerPartyId, catalogVariantId, resolved), token);
        // Explicit successful absence: do not let a nullable JSON body become an ambiguous empty response.
        return !result.IsFailure && result.Value is null ? api.From(Tooba.BuildingBlocks.Results.Result.Success()) : api.From(result);
    }

    private static async Task<IResult> CreateAsync(
        AdminOfferCreateRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ICurrentStoreCommerceContext storeCommerce,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var actorUserId = await authorizer.RequireCreateAsync(context, token);
        var channel = OfferChannelRequestResolver.ResolveRequired(body.Channel, storeCommerce.Current?.SalesChannel);
        var result = await sender.Send(new CreateOfferCommand(
            body.CatalogVariantId,
            body.SellerPartyId,
            channel,
            body.SellerSku,
            body.Status,
            body.ReturnPolicyChoice,
            body.CustomReturnWindowDays,
            body.MinimumOrderQuantity,
            body.MaximumOrderQuantity,
            RequestId: body.RequestId,
            ActorUserId: actorUserId, AdminSurface: true, GiftOnly: body.GiftOnly), token);
        if (result.IsFailure) return api.From(result);
        return api.Created($"/v1/admin/offers/{result.Value.OfferId}", result);
    }


    private static async Task<IResult> GetAsync(
        Guid offerId,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        IRequestLocaleResolver localeResolver,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(new GetOfferForAdminQuery(offerId, localeResolver.ResolveRequestLocale(context).Name), token));
    }

    private static async Task<IResult> HistoryAsync(
        Guid offerId,
        int? page,
        int? pageSize,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        await authorizer.RequireViewAsync(context, token);
        return api.From(await sender.Send(
            new GetOfferHistoryQuery(offerId, null, page ?? 1, pageSize ?? 20), token));
    }

    private static async Task<IResult> PatchAsync(
        Guid offerId,
        SellerOfferPatchRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var actorUserId = await authorizer.RequireEditAsync(context, token);
        var owner = await SellerOfAsync(sender, offerId, token);
        if (owner.IsFailure) return api.From(owner);
        var result = await sender.Send(new UpdateOfferCommand(
            offerId, owner.Value, body.SellerSku, body.Status, body.ReturnPolicyChoice,
            body.CustomReturnWindowDays, body.MinimumOrderQuantity, body.MaximumOrderQuantity,
            body.ClearOrderQuantityLimits, body.ExpectedVersion ?? string.Empty, actorUserId, true), token);
        return api.From(result);
    }

    private static async Task<IResult> PriceAsync(
        Guid offerId,
        SellerOfferPriceWriteRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var actorUserId = await authorizer.RequireEditAsync(context, token);
        var owner = await SellerOfAsync(sender, offerId, token);
        if (owner.IsFailure) return api.From(owner);
        if ((!body.Retire && body.Amount is null) || (body.Retire && (body.Amount is not null || string.IsNullOrWhiteSpace(body.Currency))))
            return api.FromFailure(new SemanticError(OfferErrorCodes.PriceAmountRequired));
        var result = await sender.Send(new SetOfferPriceCommand(
            offerId, owner.Value, body.Amount ?? 0m, body.Currency, body.Market, body.ExpectedVersion, actorUserId, body.OperationId ?? Guid.Empty, true, body.Retire), token);
        return api.From(result);
    }

    private static async Task<IResult> AllocationAsync(
        Guid offerId,
        SellerOfferAllocationWriteRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var actorUserId = await authorizer.RequireEditAsync(context, token);
        var owner = await SellerOfAsync(sender, offerId, token);
        if (owner.IsFailure) return api.From(owner);
        return api.From(await sender.Send(new SetOfferAllocationCommand(
            offerId, owner.Value, body.Quantity, body.ExpectedVersion, actorUserId, body.OperationId ?? Guid.Empty, true), token));
    }

    private static async Task<IResult> InventoryAsync(
        Guid offerId,
        SellerOfferInventoryWriteRequest body,
        ISender sender,
        IOfferAdminAuthorizer authorizer,
        ApiResponseFactory api,
        HttpContext context,
        CancellationToken token)
    {
        var actorUserId = await authorizer.RequireEditAsync(context, token);
        var owner = await SellerOfAsync(sender, offerId, token);
        if (owner.IsFailure) return api.From(owner);
        var result = await sender.Send(new SetOfferInventoryCommand(
            offerId, owner.Value, body.OnHand, body.Reason, body.StockItemId, body.ExpectedVersion, actorUserId, body.OperationId ?? Guid.Empty, true), token);
        return api.From(result);
    }

    private static async Task<Tooba.BuildingBlocks.Results.Result<Guid>> SellerOfAsync(
        ISender sender,
        Guid offerId,
        CancellationToken token)
    {
        var detail = await sender.Send(new GetOfferForAdminQuery(offerId), token);
        if (detail.IsFailure) return Tooba.BuildingBlocks.Results.Result<Guid>.Failure(detail.Errors);
        return Tooba.BuildingBlocks.Results.Result<Guid>.Success(detail.Value.SellerPartyId);
    }
}

