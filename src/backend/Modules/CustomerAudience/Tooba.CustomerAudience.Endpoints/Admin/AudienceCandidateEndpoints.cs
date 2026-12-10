using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Presentation;
using Tooba.CustomerAudience.Application.Assignments.Queries;
using Tooba.CustomerAudience.Endpoints.Authorization;

namespace Tooba.CustomerAudience.Endpoints.Admin;

/// <summary>
/// Bounded candidate read over the Order-owned selection population for the assignment picker.
/// The authorized route resolves the selection scope; the browser never supplies it.
/// </summary>
internal static class AudienceCandidateEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/assignment-candidates/query", Query);
        group.MapPost("/assignment-candidates/hydrate", Hydrate);
    }

    private static async Task<IResult> Query(AudienceCandidateQueryBody body, AudienceAccess access,
        ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadAssignments, token);
        return api.From(await sender.Send(new ReadAudienceCandidatePageQuery(grant.Scope, body.Query), token));
    }

    private static async Task<IResult> Hydrate(AudienceCandidateHydrateBody body, AudienceAccess access,
        ISender sender, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadAssignments, token);
        return api.From(await sender.Send(new HydrateAudienceCandidatesQuery(grant.Scope, body.CustomerUserIds), token));
    }
}

/// <summary>A bounded candidate page request; paging and filters are evaluated only by Order.</summary>
public sealed record AudienceCandidateQueryBody(GridQueryRequest Query);

/// <summary>Resolves display data for at most one visible candidate page; identities are the only input.</summary>
public sealed record AudienceCandidateHydrateBody(IReadOnlyList<Guid> CustomerUserIds);
