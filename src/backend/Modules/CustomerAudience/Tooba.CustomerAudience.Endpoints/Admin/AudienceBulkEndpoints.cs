using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Presentation;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Endpoints.Authorization;

namespace Tooba.CustomerAudience.Endpoints.Admin;

/// <summary>Prepared routes only. Explicit activation requires migration, authority and provider evidence.</summary>
internal static class AudienceBulkEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/assignments/bulk/preview", Preview);
        group.MapPost("/assignments/bulk/prepare", Prepare);
        group.MapPost("/assignments/bulk/commit", Commit);
        group.MapPost("/assignments/bulk/cancel", Cancel);
    }

    private static async Task<IResult> Preview(AudienceBulkPreviewBody body, ISender sender, AudienceAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.Assign, token);
        return api.From(await sender.Send(new PreviewAudienceBulkAssignmentQuery(grant.Scope, grant.Actor,
            body.Action, body.ReferenceId, body.Filter), token));
    }

    private static async Task<IResult> Prepare(AudienceBulkPrepareBody body, ISender sender, AudienceAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.Assign, token);
        return api.From(await sender.Send(new PrepareAudienceBulkCommand(grant.Scope, grant.Actor,
            body.Selection, body.Filter), token));
    }

    private static async Task<IResult> Commit(AudienceBulkCommitBody body, ISender sender, AudienceAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.Assign, token);
        return api.From(await sender.Send(new CommitAudienceBulkCommand(grant.Scope, grant.Actor,
            body.Selection, body.ExpectedRevision, body.Filter), token));
    }

    private static async Task<IResult> Cancel(AudienceBulkCancelBody body, ISender sender, AudienceAccess access,
        ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.Assign, token);
        return api.From(await sender.Send(new CancelAudienceBulkCommand(grant.Scope, grant.Actor,
            body.Selection, body.ExpectedRevision), token));
    }
}

/// <summary>Business filter only; no actor, market, tenant, seller or expiry from the browser.</summary>
public sealed record AudienceBulkPreviewBody(AudienceAssignmentAction Action, Guid? ReferenceId, GridQueryRequest Filter);
/// <summary>داده‌های آماده‌سازی انتخاب بدون هویت یا محدوده مالک.</summary>
public sealed record AudienceBulkPrepareBody(AudienceBulkSelection Selection, GridQueryRequest Filter);
/// <summary>داده‌های تأیید انتخاب با نسخه اولیه بدون هویت یا محدوده مالک.</summary>
public sealed record AudienceBulkCommitBody(AudienceBulkSelection Selection, long ExpectedRevision, GridQueryRequest Filter);
/// <summary>داده‌های لغو انتخاب با نسخه اولیه بدون هویت یا محدوده مالک.</summary>
public sealed record AudienceBulkCancelBody(AudienceBulkSelection Selection, long ExpectedRevision);
