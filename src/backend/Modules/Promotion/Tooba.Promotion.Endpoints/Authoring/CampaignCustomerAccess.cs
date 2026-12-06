using Microsoft.AspNetCore.Http;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Endpoints.Admin;

namespace Tooba.Promotion.Endpoints.Authoring;

/// <summary>
/// Re-resolves campaign and customer-directory access on every request.
/// This first route supports platform campaigns only. The owning store independently checks actual campaign ownership.
/// </summary>
internal sealed class CampaignCustomerAccess(IPromotionAdminAuthorizer promotion, IAdminPanelAccess directory)
{
    internal async Task<AuthorizedCampaignCustomerAccess> RequirePlatformAsync(HttpContext context, Guid campaignId,
        CancellationToken token)
    {
        await promotion.RequireAuthorizedAsync(context, token);
        // This is the same neutral panel boundary used by Order's current admin customers endpoint.
        // Do not accept actor, seller or market from the body or reuse a previous request's authorization.
        var actor = await directory.RequireAuthorizedAsync(context.Request, token);
        if (actor == Guid.Empty || campaignId == Guid.Empty)
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));

        return new(new CampaignCustomerEditScope(new PromotionCampaignScope(campaignId, null), actor),
            new CampaignCustomerDirectoryGrant(actor, campaignId, null, null));
    }
}

internal sealed record AuthorizedCampaignCustomerAccess(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant);
