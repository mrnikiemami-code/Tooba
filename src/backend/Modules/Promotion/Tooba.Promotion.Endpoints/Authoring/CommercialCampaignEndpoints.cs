using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Endpoints.Authoring;

/// <summary>Actual commercial draft identity, not a merchandising or standalone promotion ID.</summary>
internal static class CommercialCampaignEndpoints
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        MapOwner(app.MapGroup("/v1/admin/promotion-campaigns"), CampaignCustomerRouteOwner.Platform,
            "/{campaignId:guid}", "");
        MapOwner(app.MapGroup("/v1/admin/promotion-campaigns"), CampaignCustomerRouteOwner.AdminSeller,
            "/{campaignId:guid}/seller/{sellerPartyId:guid}", "/seller/{sellerPartyId:guid}");
        MapOwner(app.MapGroup("/v1/seller/promotion-campaigns"), CampaignCustomerRouteOwner.Seller,
            "/{campaignId:guid}", "");
    }

    private static void MapOwner(RouteGroupBuilder group, CampaignCustomerRouteOwner owner, string item, string collection)
    {
        group.MapGet(collection, List).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(collection, Create).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapGet(item, Read).WithMetadata(new CampaignCustomerRouteAuthority(owner));
    }

    private static async Task<AuthorizedCampaignOwner> RequireCollectionAsync(HttpContext context,
        CampaignCustomerAccess access, bool mutate, CancellationToken token)
    {
        var owner = context.GetEndpoint()?.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner
            ?? throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        Guid? requestedSeller = null;
        if (owner == CampaignCustomerRouteOwner.AdminSeller)
        {
            if (!Guid.TryParse(Convert.ToString(context.Request.RouteValues["sellerPartyId"]), out var seller) || seller == Guid.Empty)
                throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
            requestedSeller = seller;
        }
        return await access.RequireAuthorityAsync(context, owner, requestedSeller, mutate, token);
    }

    private static async Task<IResult> List(int? page, int? pageSize, ISender sender, CampaignCustomerAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await RequireCollectionAsync(context, access, false, token);
        return api.From(await sender.Send(new ListPromotionCampaignDraftsQuery(authorized.OwnerSellerId, page ?? 1, pageSize ?? 20), token));
    }

    private static async Task<IResult> Create(CreateCommercialCampaignBody body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await RequireCollectionAsync(context, access, true, token);
        if (body.CreationId == Guid.Empty)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.CampaignValidation));
        var result = await sender.Send(new CreatePromotionCampaignDraftCommand(authorized.OwnerSellerId,
            body.Name, body.EffectiveFrom, body.EffectiveTo, body.CreationId), token);
        if (result.IsFailure) return api.From(result);
        if (result.Value.SellerPartyId != authorized.OwnerSellerId || result.Value.CampaignId != body.CreationId)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        var owner = context.GetEndpoint()!.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()!.Owner;
        var path = (owner == CampaignCustomerRouteOwner.Seller ? "/v1/seller" : "/v1/admin")
            + "/promotion-campaigns/" + result.Value.CampaignId.ToString("D")
            + (owner == CampaignCustomerRouteOwner.AdminSeller ? "/seller/" + authorized.OwnerSellerId!.Value.ToString("D") : "");
        return api.Created(path, result);
    }

    private static async Task<IResult> Read(Guid campaignId, ISender sender, CampaignCustomerAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        var result = await sender.Send(new GetPromotionCampaignDraftQuery(new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId)), token);
        if (result.IsFailure) return api.From(result);
        if (result.Value.SellerPartyId != authorized.Grant.SellerPartyId)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        return api.From(result);
    }
}

// Creation identity is an opaque retry key, never an authority claim. Seller and market come from the authenticated boundary.
public sealed record CreateCommercialCampaignBody(string Name, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, Guid CreationId = default);
