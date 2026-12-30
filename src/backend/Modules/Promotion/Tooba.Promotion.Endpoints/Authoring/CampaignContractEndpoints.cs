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
        group.MapPut(item + "/contract/workspace", SaveWorkspace).WithMetadata(new CampaignCustomerRouteAuthority(owner));
        group.MapPost(item + "/contract/transitions", Transition)
            .WithMetadata(new CampaignCustomerRouteAuthority(owner));
        if (owner != CampaignCustomerRouteOwner.Seller)
            group.MapPost(item + "/simulate", Simulate).WithMetadata(new CampaignCustomerRouteAuthority(owner));
    }

    private static async Task<IResult> Get(Guid campaignId, ISender sender, CampaignCustomerAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token, Guid? revisionId = null)
    {
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        return api.From(await sender.Send(new GetCampaignContractQuery(authorized.Scope.Campaign, revisionId), token));
    }

    private static async Task<IResult> Simulate(Guid campaignId, CampaignSimulatorRequest body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        context.Response.Headers.CacheControl = "no-store";
        var authorized = await access.RequireAsync(context, campaignId, false, token);
        return api.From(await sender.Send(new SimulatePromotionCampaignQuery(authorized.Scope, body), token));
    }

    private static async Task<IResult> Save(Guid campaignId, SaveCampaignContractDraftBody body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        return api.From(await sender.Send(new SaveCampaignContractDraftCommand(authorized.Scope.Campaign,
            body.ExpectedRevision, body.Name, body.EffectiveFrom, body.EffectiveTo, body.Market, body.Document,
            body.Profile), token));
    }

    private static async Task<IResult> SaveWorkspace(Guid campaignId, CampaignWorkspaceSaveInput body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        return api.From(await sender.Send(new SaveCampaignWorkspaceCommand(authorized.Scope, authorized.Grant, body), token));
    }

    private static async Task<IResult> Transition(Guid campaignId, TransitionCampaignContractBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext context,
        CancellationToken token)
    {
        var authorized = await access.RequireAsync(context, campaignId, true, token);
        return api.From(await sender.Send(new TransitionCampaignContractCommand(authorized.Scope.Campaign,
            body.ExpectedRevision, body.RevisionId, body.NextStatus, body.Reason, null), token));
    }
}

/// <summary>Client-supplied contract draft body; authority and supplier facts are always server resolved.</summary>
public sealed record SaveCampaignContractDraftBody(long ExpectedRevision, string Name,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, string? Market, CampaignContractDocument Document,
    CampaignContractProfile? Profile = null);

/// <summary>Client-supplied lifecycle transition request; actor identity is derived from the authenticated boundary.</summary>
public sealed record TransitionCampaignContractBody(long ExpectedRevision, Guid RevisionId, string NextStatus,
    string? Reason);
