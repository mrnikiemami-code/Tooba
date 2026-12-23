using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Endpoints.Admin;
using Tooba.Promotion.Endpoints.Seller;

namespace Tooba.Promotion.Endpoints.Authoring;

/// <summary>Thin module-owned HTTP boundary for versioned Promotion drafts and selection edit sessions.</summary>
public static class PromotionAuthoringEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        MapAdmin(app);
        MapSeller(app);
    }

    private static void MapAdmin(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/v1/admin/promotions");
        g.MapPost("/authoring-drafts", async (CreatePromotionAuthoringDraftBody body, ISender sender,
            IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            await auth.RequireAuthorizedAsync(context, token);
            return await CreateDraft(sender, api, body.SellerPartyId, body.Name, body.EffectiveFrom, body.EffectiveTo,
                "/v1/admin/promotions", token);
        });
        g.MapGet("/{id:guid}/authoring-draft", async (Guid id, ISender sender, IPromotionAdminAuthorizer auth,
            ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            await auth.RequireAuthorizedAsync(context, token);
            return await GetDraft(sender, api, new PromotionMembershipScope(id, null), token);
        });
        g.MapPost("/{id:guid}/authoring-draft/nodes", async (Guid id, AppendPromotionConditionNodeBody body,
            ISender sender, IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            await auth.RequireAuthorizedAsync(context, token);
            return await AppendNode(sender, api, new PromotionMembershipScope(id, null), body, token);
        });
        g.MapGet("/{id:guid}/authoring-draft/nodes/{parentId:guid}", async (Guid id, Guid parentId,
            Guid versionId, int? page, int? pageSize, ISender sender, IPromotionAdminAuthorizer auth,
            ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            await auth.RequireAuthorizedAsync(context, token);
            return await ReadNodes(sender, api, new PromotionMembershipScope(id, null), versionId, parentId,
                page ?? 1, pageSize ?? 20, token);
        });
        g.MapPut("/{id:guid}/authoring-draft/nodes", async (Guid id, ReplacePromotionConditionTreeBody body,
            ISender sender, IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            await auth.RequireAuthorizedAsync(context, token);
            return await ReplaceTree(sender, api, new PromotionMembershipScope(id, null), body, token);
        });
        g.MapGet("/{id:guid}/authoring-draft/node/{nodeId:guid}", async (Guid id, Guid nodeId, Guid versionId,
            ISender sender, IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            await auth.RequireAuthorizedAsync(context, token);
            return api.From(await sender.Send(new GetPromotionConditionNodeQuery(
                new PromotionMembershipScope(id, null), versionId, nodeId), token));
        });
        MapAdminSelectionRoutes(g);
    }

    private static void MapSeller(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/v1/seller/promotions");
        g.MapPost("/authoring-drafts", async (CreatePromotionAuthoringDraftBody body, ISender sender,
            IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
            return await CreateDraft(sender, api, sellerId, body.Name, body.EffectiveFrom, body.EffectiveTo,
                "/v1/seller/promotions", token);
        });
        g.MapGet("/{id:guid}/authoring-draft", async (Guid id, ISender sender, IPromotionSellerAuthorizer auth,
            ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
            return await GetDraft(sender, api, new PromotionMembershipScope(id, sellerId), token);
        });
        g.MapPost("/{id:guid}/authoring-draft/nodes", async (Guid id, AppendPromotionConditionNodeBody body,
            ISender sender, IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
            return await AppendNode(sender, api, new PromotionMembershipScope(id, sellerId), body, token);
        });
        g.MapGet("/{id:guid}/authoring-draft/nodes/{parentId:guid}", async (Guid id, Guid parentId,
            Guid versionId, int? page, int? pageSize, ISender sender, IPromotionSellerAuthorizer auth,
            ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
            return await ReadNodes(sender, api, new PromotionMembershipScope(id, sellerId), versionId, parentId,
                page ?? 1, pageSize ?? 20, token);
        });
        g.MapPut("/{id:guid}/authoring-draft/nodes", async (Guid id, ReplacePromotionConditionTreeBody body,
            ISender sender, IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
            return await ReplaceTree(sender, api, new PromotionMembershipScope(id, sellerId), body, token);
        });
        g.MapGet("/{id:guid}/authoring-draft/node/{nodeId:guid}", async (Guid id, Guid nodeId, Guid versionId,
            ISender sender, IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
        {
            var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
            return api.From(await sender.Send(new GetPromotionConditionNodeQuery(
                new PromotionMembershipScope(id, sellerId), versionId, nodeId), token));
        });
        MapSellerSelectionRoutes(g);
    }

    private static void MapAdminSelectionRoutes(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/authoring-draft/selection-sets/{selectionSetId:guid}/members",
            async (Guid id, Guid selectionSetId, Guid versionId, Guid? afterReferenceId, int? pageSize,
                ISender sender, IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new ReadPromotionMembershipQuery(
                    new PromotionMembershipScope(id, null), versionId, selectionSetId, afterReferenceId,
                    pageSize ?? 20), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-sets/{selectionSetId:guid}/edit-sessions",
            async (Guid id, Guid selectionSetId, BeginPromotionSelectionEditBody body, ISender sender,
                IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new BeginPromotionSelectionEditCommand(
                    new PromotionMembershipScope(id, null), body.VersionId, selectionSetId,
                    body.ExpectedVersionRevision, body.ExpectedSetRevision), token));
            });
        MapAdminSessionRoutes(g);
    }

    private static void MapSellerSelectionRoutes(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/authoring-draft/selection-sets/{selectionSetId:guid}/members",
            async (Guid id, Guid selectionSetId, Guid versionId, Guid? afterReferenceId, int? pageSize,
                ISender sender, IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new ReadPromotionMembershipQuery(
                    new PromotionMembershipScope(id, sellerId), versionId, selectionSetId, afterReferenceId,
                    pageSize ?? 20), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-sets/{selectionSetId:guid}/edit-sessions",
            async (Guid id, Guid selectionSetId, BeginPromotionSelectionEditBody body, ISender sender,
                IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new BeginPromotionSelectionEditCommand(
                    new PromotionMembershipScope(id, sellerId), body.VersionId, selectionSetId,
                    body.ExpectedVersionRevision, body.ExpectedSetRevision), token));
            });
        MapSellerSessionRoutes(g);
    }

    private static void MapAdminSessionRoutes(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}",
            async (Guid id, Guid sessionId, ISender sender, IPromotionAdminAuthorizer auth,
                ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new GetPromotionSelectionEditSessionQuery(
                    new PromotionMembershipScope(id, null), sessionId), token));
            });
        g.MapGet("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/members",
            async (Guid id, Guid sessionId, Guid? afterReferenceId, int? pageSize, ISender sender,
                IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new ReadPromotionSelectionEditPageQuery(
                    new PromotionMembershipScope(id, null), sessionId, afterReferenceId, pageSize ?? 20), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/members/probe",
            async (Guid id, Guid sessionId, PromotionSelectionProbeBody body, ISender sender,
                IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new ProbePromotionSelectionEditQuery(
                    new PromotionMembershipScope(id, null), sessionId, body.Ids), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/members/delta",
            async (Guid id, Guid sessionId, PromotionSelectionDeltaBody body, ISender sender,
                IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new ApplyPromotionSelectionEditDeltaCommand(
                    new PromotionMembershipScope(id, null), sessionId, body.ExpectedSessionRevision,
                    body.Locale, body.Add, body.Remove), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/confirm",
            async (Guid id, Guid sessionId, PromotionSelectionSessionRevisionBody body, ISender sender,
                IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new ConfirmPromotionSelectionEditCommand(
                    new PromotionMembershipScope(id, null), sessionId, body.ExpectedSessionRevision), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/cancel",
            async (Guid id, Guid sessionId, PromotionSelectionSessionRevisionBody body, ISender sender,
                IPromotionAdminAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                await auth.RequireAuthorizedAsync(context, token);
                return api.From(await sender.Send(new CancelPromotionSelectionEditCommand(
                    new PromotionMembershipScope(id, null), sessionId, body.ExpectedSessionRevision), token));
            });
    }

    private static void MapSellerSessionRoutes(RouteGroupBuilder g)
    {
        g.MapGet("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}",
            async (Guid id, Guid sessionId, ISender sender, IPromotionSellerAuthorizer auth,
                ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new GetPromotionSelectionEditSessionQuery(
                    new PromotionMembershipScope(id, sellerId), sessionId), token));
            });
        g.MapGet("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/members",
            async (Guid id, Guid sessionId, Guid? afterReferenceId, int? pageSize, ISender sender,
                IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new ReadPromotionSelectionEditPageQuery(
                    new PromotionMembershipScope(id, sellerId), sessionId, afterReferenceId, pageSize ?? 20), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/members/probe",
            async (Guid id, Guid sessionId, PromotionSelectionProbeBody body, ISender sender,
                IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new ProbePromotionSelectionEditQuery(
                    new PromotionMembershipScope(id, sellerId), sessionId, body.Ids), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/members/delta",
            async (Guid id, Guid sessionId, PromotionSelectionDeltaBody body, ISender sender,
                IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new ApplyPromotionSelectionEditDeltaCommand(
                    new PromotionMembershipScope(id, sellerId), sessionId, body.ExpectedSessionRevision,
                    body.Locale, body.Add, body.Remove), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/confirm",
            async (Guid id, Guid sessionId, PromotionSelectionSessionRevisionBody body, ISender sender,
                IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new ConfirmPromotionSelectionEditCommand(
                    new PromotionMembershipScope(id, sellerId), sessionId, body.ExpectedSessionRevision), token));
            });
        g.MapPost("/{id:guid}/authoring-draft/selection-edit-sessions/{sessionId:guid}/cancel",
            async (Guid id, Guid sessionId, PromotionSelectionSessionRevisionBody body, ISender sender,
                IPromotionSellerAuthorizer auth, ApiResponseFactory api, HttpContext context, CancellationToken token) =>
            {
                var sellerId = await auth.RequireSellerPartyIdAsync(context, token);
                return api.From(await sender.Send(new CancelPromotionSelectionEditCommand(
                    new PromotionMembershipScope(id, sellerId), sessionId, body.ExpectedSessionRevision), token));
            });
    }

    private static async Task<IResult> CreateDraft(ISender sender, ApiResponseFactory api, Guid? sellerId,
        string name, DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo, string route, CancellationToken token)
    {
        var result = await sender.Send(new CreatePromotionAuthoringDraftCommand(sellerId, name, effectiveFrom, effectiveTo), token);
        return result.IsFailure ? api.From(result) : api.Created($"{route}/{result.Value.PromotionId}/authoring-draft", result);
    }

    private static async Task<IResult> GetDraft(ISender sender, ApiResponseFactory api, PromotionMembershipScope scope,
        CancellationToken token) =>
        api.From(await sender.Send(new GetPromotionAuthoringDraftQuery(scope), token));

    private static async Task<IResult> AppendNode(ISender sender, ApiResponseFactory api, PromotionMembershipScope scope,
        AppendPromotionConditionNodeBody body, CancellationToken token) =>
        api.From(await sender.Send(new AppendPromotionConditionNodeCommand(scope, body.VersionId,
            body.ParentId, body.ExpectedRevision, body.Input), token));

    private static async Task<IResult> ReadNodes(ISender sender, ApiResponseFactory api, PromotionMembershipScope scope,
        Guid versionId, Guid parentId, int page, int pageSize, CancellationToken token) =>
        api.From(await sender.Send(new ReadPromotionConditionNodesQuery(scope, versionId, parentId, page, pageSize), token));

    private static async Task<IResult> ReplaceTree(ISender sender, ApiResponseFactory api, PromotionMembershipScope scope,
        ReplacePromotionConditionTreeBody body, CancellationToken token) =>
        api.From(await sender.Send(new ReplacePromotionConditionTreeCommand(scope, body.VersionId,
            body.ExpectedRevision, new PromotionConditionReplacementInput(body.Locale, body.Root)), token));
}

public sealed record CreatePromotionAuthoringDraftBody(string Name, DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo, Guid? SellerPartyId = null);
public sealed record AppendPromotionConditionNodeBody(Guid VersionId, Guid ParentId, long ExpectedRevision,
    PromotionConditionNodeInput Input);
public sealed record ReplacePromotionConditionTreeBody(Guid VersionId, long ExpectedRevision, string Locale,
    PromotionConditionReplacementNode Root);
public sealed record BeginPromotionSelectionEditBody(Guid VersionId, long ExpectedVersionRevision, long ExpectedSetRevision);
public sealed record PromotionSelectionProbeBody(Guid[] Ids);
public sealed record PromotionSelectionDeltaBody(long ExpectedSessionRevision, string Locale, Guid[] Add, Guid[] Remove);
public sealed record PromotionSelectionSessionRevisionBody(long ExpectedSessionRevision);
