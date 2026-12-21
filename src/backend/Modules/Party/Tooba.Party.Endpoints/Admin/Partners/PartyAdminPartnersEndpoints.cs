using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tooba.BuildingBlocks.Presentation;
using Tooba.BuildingBlocks.Security;
using Tooba.Party.Application.Admin.Partners.Queries;

namespace Tooba.Party.Endpoints.Admin.Partners;

/// <summary>
/// Admin commercial partner references HTTP — server-side paged search over the Party-owned
/// eligible partner registry via MediatR and ApiResponseFactory.
/// </summary>
public static class PartyAdminPartnersEndpoints
{
    /// <summary>Registers the bounded admin partner reference search route.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet("/v1/admin/partners/references", ReferencesAsync);
    }

    private static async Task<IResult> ReferencesAsync(string? search, int? page, int? pageSize, Guid[]? includeId,
        HttpRequest request, IAdminPanelAccess access, ISender sender, ApiResponseFactory api, CancellationToken token)
    {
        await access.RequireAuthorizedAsync(request, token);
        return api.From(await sender.Send(new SearchAdminPartnersQuery(search, page ?? 1, pageSize ?? 20,
            request.Query.ContainsKey("includeId") ? includeId : null), token));
    }
}
