using Microsoft.AspNetCore.Http;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Observability.Tracing;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Endpoints.Authoring;

internal enum CampaignCustomerRouteOwner { Platform, AdminSeller, Seller }

internal sealed record CampaignCustomerRouteAuthority(CampaignCustomerRouteOwner Owner);

/// <summary>Fresh whole-owner Promotion and Order permission checks, using the platform's existing authority.</summary>
internal sealed class CampaignCustomerAccess(IAdminPanelAccess admin, ISellerPanelAccess seller,
    IPlatformEffectiveAccessReader effectiveAccess, IAuthorizationService authorization, ICurrentEdition edition, ICurrentTenant tenant,
    ICurrentStoreCommerceContext commerce, IModuleCallTracer tracer)
{
    internal async Task<AuthorizedCampaignCustomerAccess> RequireAsync(HttpContext context, Guid campaignId,
        bool mutate, CancellationToken token)
    {
        var authority = context.GetEndpoint()?.Metadata.GetMetadata<CampaignCustomerRouteAuthority>()
            ?? throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        Guid? requestedSeller = null;
        if (authority.Owner == CampaignCustomerRouteOwner.AdminSeller)
        {
            // Resource selector only; actual ownership is independently enforced by every owning CQRS operation.
            if (!Guid.TryParse(Convert.ToString(context.Request.RouteValues["sellerPartyId"]), out var parsed) || parsed == Guid.Empty)
                throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
            requestedSeller = parsed;
        }
        return await RequireOwnerAsync(context, campaignId, authority.Owner, requestedSeller, mutate, token);
    }

    internal async Task<AuthorizedCampaignCustomerAccess> RequireOwnerAsync(HttpContext context, Guid campaignId,
        CampaignCustomerRouteOwner owner, Guid? requestedSeller, bool mutate, CancellationToken token)
    {
        if (campaignId == Guid.Empty) throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        var resolved = await RequireAuthorityAsync(context, owner, requestedSeller, mutate, token);
        return new(new CampaignCustomerEditScope(
                new PromotionCampaignScope(campaignId, resolved.CallerSellerId, resolved.OwnerSellerId),
                resolved.ActorUserId),
            new CampaignCustomerDirectoryGrant(resolved.ActorUserId, campaignId, resolved.OwnerSellerId, resolved.Market));
    }

    // Collection operations authorize the owner without fabricating a campaign identity.
    internal async Task<AuthorizedCampaignOwner> RequireAuthorityAsync(HttpContext context, CampaignCustomerRouteOwner owner,
        Guid? requestedSeller, bool mutate, CancellationToken token)
    {
        if (owner is not (CampaignCustomerRouteOwner.Platform or CampaignCustomerRouteOwner.AdminSeller or CampaignCustomerRouteOwner.Seller))
            throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));

        var installation = edition.Current?.Edition;
        if (installation == ToobaEdition.SingleStore)
        {
            if (tenant.Current is not { Status: TenantStatus.Active } current || string.IsNullOrWhiteSpace(current.TenantId.Value))
                throw Unavailable();
            if (owner != CampaignCustomerRouteOwner.Platform)
                throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        }
        else if (installation != ToobaEdition.Marketplace || tenant.Current is not null)
            throw Unavailable();

        Guid actor;
        Guid? callerSeller = null;
        Guid? populationSeller = null;
        if (owner == CampaignCustomerRouteOwner.Seller)
        {
            var resolved = await seller.RequireAuthorizedAsync(context.Request, token);
            actor = resolved.ActorUserId;
            callerSeller = populationSeller = resolved.SellerPartyId;
            if (populationSeller == Guid.Empty) throw Denied(true);
        }
        else
        {
            actor = await admin.RequireAuthorizedAsync(context.Request, token);
            if (owner == CampaignCustomerRouteOwner.AdminSeller)
                populationSeller = requestedSeller is { } id && id != Guid.Empty ? id
                    : throw new SemanticException(new SemanticError(PromotionErrorCodes.Missing));
        }
        if (actor == Guid.Empty) throw Denied(callerSeller.HasValue);

        string[] required = mutate ? ["promotion.view", "order.view", "promotion.manage"] : ["promotion.view", "order.view"];
        var grants = await ReadGrantsAsync(actor, callerSeller, token);
        if (required.Any(permission => !HasGlobal(grants, permission)))
            throw Denied(callerSeller.HasValue);
        // Admin enforcement also uses the canonical permission service, as Shipping does.
        // Seller effective access already applies owner delegation ceilings.
        if (callerSeller is null)
        {
            var callContext = new AuthorizationCallContext
            {
                Edition = installation!.Value,
                TenantId = tenant.Current?.TenantId.Value.Trim(),
            };
            foreach (var permission in required)
                await RequireAdminPermissionAsync(actor, permission, callContext, token);
        }

        // Seller-owned audiences are restricted to the effective authorized control-plane market.
        // The market is not a header/body authority and the owner-wide Order grant is mandatory.
        var market = populationSeller.HasValue ? ResolveMarket() : null;
        return new(actor, callerSeller, populationSeller, market);
    }

    private async Task RequireAdminPermissionAsync(Guid actor, string permission, AuthorizationCallContext callContext,
        CancellationToken token)
    {
        var decision = await authorization.CanAsync(new AuthorizationCheck
        {
            Subject = AuthorizationSubject.ForUser(actor),
            Resource = new AuthorizationResource { Type = AuthorizationObjectTypes.Permission, Id = permission },
            Permission = AuthorizationRelations.Check,
            CallContext = callContext,
        }, token);
        if (decision.Kind == AuthorizationDecisionKind.Unavailable) throw Unavailable();
        if (decision.Kind != AuthorizationDecisionKind.Allow) throw Denied(false);
    }

    private async Task<IReadOnlyList<PlatformPermissionGrant>> ReadGrantsAsync(Guid actor, Guid? sellerId, CancellationToken token)
    {
        using var call = tracer.Begin("Promotion", "AccessControl", "GetEffectivePermissions");
        try
        {
            var result = await effectiveAccess.GetEffectivePermissionsAsync(actor,
                sellerId.HasValue ? PlatformAccessOwnerKind.Seller : PlatformAccessOwnerKind.Platform, sellerId, token);
            call.SetOk();
            return result;
        }
        catch (Exception ex)
        {
            call.SetError(ex);
            throw;
        }
    }

    private string ResolveMarket()
    {
        var context = commerce.Current;
        var market = context?.Market;
        if (string.IsNullOrWhiteSpace(market) || market.Length > 16 || market != market.Trim()
            || (context!.AllowedMarkets is { } allowed && !allowed.Contains(market, StringComparer.Ordinal)))
            throw Unavailable();
        return market;
    }

    private static bool HasGlobal(IReadOnlyList<PlatformPermissionGrant> grants, string permission) =>
        grants.Any(g => g.PermissionId == permission && !g.DeniedByCeiling
            && g.ScopeKind == PlatformAccessScopeKind.GlobalWithinOwner && g.ScopeResourceId is null);

    private static SemanticException Denied(bool seller) =>
        new(new SemanticError(seller ? FoundationErrorCodes.SellerAuthorizationDenied : FoundationErrorCodes.AdminAuthorizationDenied));
    private static SemanticException Unavailable() => new(new SemanticError(FoundationErrorCodes.AdminAuthorizationUnavailable));
}

internal sealed record AuthorizedCampaignCustomerAccess(CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant);

internal sealed record AuthorizedCampaignOwner(Guid ActorUserId, Guid? CallerSellerId, Guid? OwnerSellerId, string? Market);
