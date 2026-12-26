using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Endpoints.Authoring;

/// <summary>Owner-scoped campaign customer targeting. Every operation resolves fresh server authority before dispatching CQRS.</summary>
internal static class CampaignCustomerEndpoints
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        MapRoutes(app.MapGroup("/v1/admin/promotion-campaigns/{campaignId:guid}/customer-targeting")
            .WithMetadata(new CampaignCustomerRouteAuthority(CampaignCustomerRouteOwner.Platform)));
        MapRoutes(app.MapGroup("/v1/admin/promotion-campaigns/{campaignId:guid}/seller/{sellerPartyId:guid}/customer-targeting")
            .WithMetadata(new CampaignCustomerRouteAuthority(CampaignCustomerRouteOwner.AdminSeller)));
        MapRoutes(app.MapGroup("/v1/seller/promotion-campaigns/{campaignId:guid}/customer-targeting")
            .WithMetadata(new CampaignCustomerRouteAuthority(CampaignCustomerRouteOwner.Seller)));
    }

    private static void MapRoutes(RouteGroupBuilder group)
    {
        group.MapGet("/tree", ReadTree);
        group.MapPut("/tree", SaveTree);
        group.MapGet("/committed/{side}/{criterionId:guid}", InspectCommitted);
        group.MapPost("/edit-sessions", Begin);
        group.MapPost("/matching/preview", Preview);
        var sessions = group.MapGroup("/edit-sessions/{sessionId:guid}");
        sessions.MapGet("", Get);
        sessions.MapPost("/candidates/query", Candidates);
        sessions.MapPost("/selected/query", Selected);
        sessions.MapPost("/probe", Probe);
        sessions.MapPost("/delta", Delta);
        sessions.MapPost("/select-all", SelectAll);
        sessions.MapPost("/clear", Clear);
        sessions.MapPost("/confirm", Confirm);
        sessions.MapPost("/cancel", Cancel);
    }

    private static async Task<IResult> ReadTree(Guid campaignId, ISender sender, CampaignCustomerAccess access,
        ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, false, ct);
        return api.From(await sender.Send(new ReadCampaignCustomerTargetTreeQuery(a.Scope, a.Grant), ct));
    }

    private static async Task<IResult> SaveTree(Guid campaignId, SaveCampaignCustomerTreeBody body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, true, ct);
        return api.From(await sender.Send(new SaveCampaignCustomerTargetTreeCommand(a.Scope, a.Grant,
            body.ExpectedCampaignRevision, body.Definition), ct));
    }

    private static async Task<IResult> InspectCommitted(Guid campaignId, string side, Guid criterionId, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, false, ct);
        return api.From(await sender.Send(new InspectCampaignCustomerCommittedSelectionQuery(a.Scope, a.Grant, side, criterionId), ct));
    }

    private static async Task<IResult> Begin(Guid campaignId, BeginCampaignCustomerSessionBody body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, true, ct);
        return api.From(await sender.Send(new BeginCampaignCustomerEditCommand(a.Scope, a.Grant, body.RequestId,
            body.Side, body.CriterionId, body.ExpectedCampaignRevision, body.ExpectedSetRevision, body.AllowDraftCriterion), ct));
    }

    private static async Task<IResult> Preview(Guid campaignId, GridQueryRequest body, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, false, ct);
        return api.From(await sender.Send(new PreviewCampaignCustomerMatchesQuery(a.Scope, a.Grant, body), ct));
    }

    private static async Task<IResult> Get(Guid campaignId, Guid sessionId, ISender sender,
        CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, false, ct);
        return api.From(await sender.Send(new GetCampaignCustomerEditQuery(a.Scope, a.Grant, sessionId), ct));
    }

    private static async Task<IResult> Candidates(Guid campaignId, Guid sessionId, CampaignCustomerPageBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, false, ct);
        return api.From(await sender.Send(new ReadCampaignCustomerCandidatesQuery(a.Scope, a.Grant, sessionId,
            body.ExpectedRevision, body.Query), ct));
    }

    private static async Task<IResult> Selected(Guid campaignId, Guid sessionId, CampaignCustomerPageBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, false, ct);
        return api.From(await sender.Send(new ReadSelectedCampaignCustomersQuery(a.Scope, a.Grant, sessionId,
            body.ExpectedRevision, body.Query), ct));
    }

    private static async Task<IResult> Probe(Guid campaignId, Guid sessionId, CampaignCustomerProbeBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, false, ct);
        return api.From(await sender.Send(new ProbeCampaignCustomerSelectionQuery(a.Scope, a.Grant, sessionId,
            body.ExpectedRevision, body.Ids), ct));
    }

    private static async Task<IResult> Delta(Guid campaignId, Guid sessionId, CampaignCustomerDeltaBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, true, ct);
        return api.From(await sender.Send(new ApplyCampaignCustomerDeltaCommand(a.Scope, a.Grant, sessionId,
            body.OperationId, body.ExpectedRevision, body.Add, body.Remove), ct));
    }

    private static async Task<IResult> SelectAll(Guid campaignId, Guid sessionId, CampaignCustomerSelectAllBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, true, ct);
        return api.From(await sender.Send(new SelectAllCampaignCustomersCommand(a.Scope, a.Grant, sessionId,
            body.ExpectedRevision, body.ExpectedMatchingCount, body.OperationId, body.ConfirmedFingerprint, body.Query), ct));
    }

    private static async Task<IResult> Clear(Guid campaignId, Guid sessionId, CampaignCustomerOperationBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, true, ct);
        return api.From(await sender.Send(new ClearCampaignCustomerSelectionCommand(a.Scope, a.Grant, sessionId,
            body.OperationId, body.ExpectedRevision), ct));
    }

    private static async Task<IResult> Confirm(Guid campaignId, Guid sessionId, CampaignCustomerRevisionBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, true, ct);
        return api.From(await sender.Send(new ConfirmCampaignCustomerEditCommand(a.Scope, a.Grant, sessionId, body.ExpectedRevision), ct));
    }

    private static async Task<IResult> Cancel(Guid campaignId, Guid sessionId, CampaignCustomerRevisionBody body,
        ISender sender, CampaignCustomerAccess access, ApiResponseFactory api, HttpContext http, CancellationToken ct)
    {
        var a = await access.RequireAsync(http, campaignId, true, ct);
        return api.From(await sender.Send(new CancelCampaignCustomerEditCommand(a.Scope, a.Grant, sessionId, body.ExpectedRevision), ct));
    }
}

// Wire models deliberately contain no authenticated scope, grant, actor, seller or market.
public sealed record SaveCampaignCustomerTreeBody(long ExpectedCampaignRevision, CampaignCustomerTreeDefinition Definition);
public sealed record BeginCampaignCustomerSessionBody(Guid RequestId, string Side, Guid CriterionId,
    long ExpectedCampaignRevision, long ExpectedSetRevision, bool AllowDraftCriterion = false);
public sealed record CampaignCustomerPageBody(long ExpectedRevision, GridQueryRequest Query);
public sealed record CampaignCustomerProbeBody(long ExpectedRevision, Guid[] Ids);
public sealed record CampaignCustomerDeltaBody(Guid OperationId, long ExpectedRevision, Guid[] Add, Guid[] Remove);
public sealed record CampaignCustomerSelectAllBody(Guid OperationId, long ExpectedRevision,
    int ExpectedMatchingCount, string ConfirmedFingerprint, GridQueryRequest Query);
public sealed record CampaignCustomerOperationBody(Guid OperationId, long ExpectedRevision);
public sealed record CampaignCustomerRevisionBody(long ExpectedRevision);
