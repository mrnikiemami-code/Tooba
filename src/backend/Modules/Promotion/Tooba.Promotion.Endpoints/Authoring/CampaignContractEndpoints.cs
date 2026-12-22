using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Endpoints.Authoring;

/// <summary>Authorized S11 campaign contract authoring, reread and frozen lifecycle transitions.</summary>
internal static class CampaignContractEndpoints
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        MapOwner(app.MapGroup("/v1/admin/promotion-campaigns"), CampaignCustomerRouteOwner.Platform,
            "/{campaignId:guid}");
        MapOwner(app.MapGroup("/v1/admin/promotion-campaigns"), CampaignCustomerRouteOwner.AdminSeller,
            "/{campaignId:guid}/seller/{sellerPartyId:guid}");
        MapOwner(app.MapGroup("/v1/seller/promotion-campaigns"), CampaignCustomerRouteOwner.Seller,
            "/{campaignId:guid}");
    }

    private static void MapOwner(RouteGroupBuilder group, CampaignCustomerRouteOwner owner, string item)
    {
        group.MapGet(item + "/contract", Get).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPut(item + "/contract", Save).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(item + "/contract/transitions", Transition)
            .WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(item + "/contract/valuations/{valuationId:guid}/approval", ApproveValuation)
            .WithMetadata(new CampaignCustomerRouteAuthority(owner));
    }

    private static async Task<IResult> Get(Guid campaignId, ISender sender, CampaignCustomerAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        var scope = new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId);
        return api.From(await sender.Send(new GetCampaignContractQuery(scope), token));
    }

    private static async Task<IResult> Save(Guid campaignId, SaveCampaignContractDraftBody body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        var scope = new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId);
        return api.From(await sender.Send(new SaveCampaignContractDraftCommand(scope, body.ExpectedRevision,
            body.Name, body.EffectiveFrom, body.EffectiveTo, body.Market, body.Document), token));
    }

    private static async Task<IResult> Transition(Guid campaignId, TransitionCampaignContractBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        var scope = new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId);
        return api.From(await sender.Send(new TransitionCampaignContractCommand(scope, body.ExpectedRevision,
            body.RevisionId, body.NextStatus, body.Reason, null), token));
    }

    private static async Task<IResult> ApproveValuation(Guid campaignId, Guid valuationId,
        ApproveGiftValuationBody body, ISender sender, CampaignCustomerAccess access, ApiResponseFactory api,
        HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        var owner = context.GetEndpoint()?.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()?.Owner
            ?? CampaignCustomerRouteOwner.Platform;
        var scope = new PromotionCampaignScope(campaignId, authorized.Grant.SellerPartyId);
        var actor = owner == CampaignCustomerRouteOwner.Seller
            ? new GiftValuationApprovalActor(authorized.Grant.ActorUserId, true, authorized.Grant.SellerPartyId)
            : new GiftValuationApprovalActor(authorized.Grant.ActorUserId, false, null);
        var request = new GiftValuationApprovalRequest(body.ExpectedRevision, body.RevisionId, valuationId,
            body.BenefitId, body.Authority, body.Basis, body.AmountMinor, body.Currency, body.ValidityDays,
            body.AgreementRef);
        var result = await sender.Send(new ApproveCampaignGiftValuationCommand(scope, actor, request), token);
        if (result.IsFailure) return api.From(result);
        // A supplier of one gift does not acquire permission to read the platform campaign
        // document, funding or other suppliers. Existing campaign-owner clients retain their
        // snapshot response; an external supplier receives only a successful empty receipt.
        if (actor.SellerChannel && result.Value.SellerPartyId != actor.AuthenticatedSellerPartyId)
            return Results.NoContent();
        return api.From(result);
    }
}

/// <summary>Client-supplied contract draft body; authority and supplier facts are always server resolved.</summary>
public sealed record SaveCampaignContractDraftBody(long ExpectedRevision, string Name,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string? Market, CampaignContractDocument Document);

/// <summary>Client-supplied lifecycle transition request; actor identity is derived from the authenticated boundary.</summary>
public sealed record TransitionCampaignContractBody(long ExpectedRevision, Guid RevisionId, string NextStatus,
    string? Reason);

/// <summary>Client-supplied gift valuation approval body; authority and approving Party are server resolved.</summary>
public sealed record ApproveGiftValuationBody(long ExpectedRevision, Guid RevisionId, Guid BenefitId,
    string Authority, string Basis, long AmountMinor, string Currency, int? ValidityDays, string? AgreementRef);
