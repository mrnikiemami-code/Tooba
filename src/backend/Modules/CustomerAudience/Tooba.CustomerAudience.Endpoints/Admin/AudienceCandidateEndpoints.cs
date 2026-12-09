using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks.Results;
using Tooba.CustomerAudience.Application.Assignments.Ports;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Endpoints.Authorization;
using Tooba.Order.Contracts.Admin;

namespace Tooba.CustomerAudience.Endpoints.Admin;

/// <summary>
/// Bounded candidate read over the Order-owned selection population for the assignment picker.
/// The Host resolves the route owner into the Order selection scope; the browser never supplies it.
/// </summary>
internal static class AudienceCandidateEndpoints
{
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/assignment-candidates/query", Query);
        group.MapPost("/assignment-candidates/hydrate", Hydrate);
    }

    private static async Task<IResult> Query(AudienceCandidateQueryBody body, AudienceAccess access,
        IAudienceCandidateDirectory candidates, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadAssignments, token);
        if (body.Query is null) return api.FromFailure(new SemanticError(CustomerAudienceErrorCodes.Invalid));
        try
        {
            var scope = new AdminCustomerSelectionScope(grant.Scope.SellerPartyId, grant.Scope.Market);
            return api.From(Result.Success(await candidates.ReadCandidatePageAsync(body.Query, scope, token)));
        }
        catch (ArgumentException) { return api.FromFailure(new SemanticError(CustomerAudienceErrorCodes.Invalid)); }
    }

    private static async Task<IResult> Hydrate(AudienceCandidateHydrateBody body, AudienceAccess access,
        IAudienceCandidateDirectory candidates, ApiResponseFactory api, HttpContext context, CancellationToken token)
    {
        var grant = await access.RequireAsync(context, AudienceOperation.ReadAssignments, token);
        if (body.CustomerUserIds is not { Count: >= 1 and <= 20 } ids || ids.Any(x => x == Guid.Empty)
            || ids.Distinct().Count() != ids.Count) return api.FromFailure(new SemanticError(CustomerAudienceErrorCodes.Invalid));
        try
        {
            var scope = new AdminCustomerSelectionScope(grant.Scope.SellerPartyId, grant.Scope.Market);
            return api.From(Result.Success(await candidates.ReadByUserIdsAsync(ids, scope, token)));
        }
        catch (ArgumentException) { return api.FromFailure(new SemanticError(CustomerAudienceErrorCodes.Invalid)); }
    }
}

/// <summary>A bounded candidate page request; paging and filters are evaluated only by Order.</summary>
public sealed record AudienceCandidateQueryBody(GridQueryRequest Query);

/// <summary>Resolves display data for at most one visible candidate page; identities are the only input.</summary>
public sealed record AudienceCandidateHydrateBody(IReadOnlyList<Guid> CustomerUserIds);
