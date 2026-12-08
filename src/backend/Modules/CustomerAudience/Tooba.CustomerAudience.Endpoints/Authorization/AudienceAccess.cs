using Microsoft.AspNetCore.Http;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Observability.Tracing;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Security;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.Party.Contracts.Ports;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.CustomerAudience.Endpoints.Authorization;

internal enum AudienceRouteOwner { Platform, AdminSeller, Seller }
internal enum AudienceOperation { ReadMasters, ManageMasters, ReadAssignments, Assign }
internal sealed record AudienceRouteAuthority(AudienceRouteOwner Owner);
internal sealed record AuthorizedAudience(AudienceScope Scope, Guid Actor);

/// <summary>Fresh, independent audience authority. Request data never establishes actor, tenant or market.</summary>
internal sealed class AudienceAccess(IAdminPanelAccess admin, ISellerPanelAccess seller,
    IPlatformEffectiveAccessReader effectiveAccess, IAuthorizationService authorization,
    ICurrentEdition edition, ICurrentTenant tenant, ICurrentStoreCommerceContext commerce,
    ISellerReferenceLookup sellers, IModuleCallTracer tracer)
{
    internal static string[] Required(AudienceOperation operation) => operation switch
    {
        AudienceOperation.ReadMasters => ["customeraudience.view"],
        AudienceOperation.ManageMasters => ["customeraudience.view", "customeraudience.manage"],
        AudienceOperation.ReadAssignments => ["customeraudience.view", "order.view"],
        AudienceOperation.Assign => ["customeraudience.view", "customeraudience.assign", "order.view"],
        _ => throw Missing()
    };

    internal async Task<AuthorizedAudience> RequireAsync(HttpContext context, AudienceOperation operation, CancellationToken token)
    {
        var owner = context.GetEndpoint()?.Metadata.GetMetadata<AudienceRouteAuthority>()?.Owner ?? throw Missing();
        var installation = edition.Current?.Edition;
        string? tenantId = null;
        if (installation == ToobaEdition.SingleStore)
        {
            if (tenant.Current is not { Status: TenantStatus.Active } current
                || string.IsNullOrWhiteSpace(current.TenantId.Value)) throw Unavailable();
            if (owner != AudienceRouteOwner.Platform) throw Missing();
            tenantId = current.TenantId.Value;
        }
        else if (installation != ToobaEdition.Marketplace || tenant.Current is not null) throw Unavailable();

        Guid actor;
        Guid? callerSeller = null, targetSeller = null;
        switch (owner)
        {
            case AudienceRouteOwner.Seller:
                var resolved = await seller.RequireAuthorizedAsync(context.Request, token);
                actor = resolved.ActorUserId;
                callerSeller = targetSeller = resolved.SellerPartyId;
                if (callerSeller == Guid.Empty) throw Denied(true);
                break;
            case AudienceRouteOwner.Platform:
            case AudienceRouteOwner.AdminSeller:
                actor = await admin.RequireAuthorizedAsync(context.Request, token);
                if (owner == AudienceRouteOwner.AdminSeller)
                {
                    if (!Guid.TryParse(Convert.ToString(context.Request.RouteValues["sellerPartyId"]), out var id)
                        || id == Guid.Empty) throw Missing();
                    targetSeller = id;
                }
                break;
            default: throw Missing();
        }
        if (actor == Guid.Empty) throw Denied(callerSeller.HasValue);

        var required = Required(operation);
        IReadOnlyList<PlatformPermissionGrant> grants;
        using (var call = tracer.Begin("CustomerAudience", "AccessControl", "GetEffectivePermissions"))
        {
            try
            {
                grants = await effectiveAccess.GetEffectivePermissionsAsync(actor,
                    callerSeller.HasValue ? PlatformAccessOwnerKind.Seller : PlatformAccessOwnerKind.Platform, callerSeller, token);
                call.SetOk();
            }
            catch (Exception ex) { call.SetError(ex); throw; }
        }
        if (required.Any(permission => !HasGlobal(grants, permission))) throw Denied(callerSeller.HasValue);
        if (!callerSeller.HasValue)
        {
            foreach (var permission in required)
            {
                var decision = await authorization.CanAsync(new AuthorizationCheck
                {
                    Subject = AuthorizationSubject.ForUser(actor),
                    Resource = new AuthorizationResource { Type = AuthorizationObjectTypes.Permission, Id = permission },
                    Permission = AuthorizationRelations.Check,
                    CallContext = new AuthorizationCallContext { Edition = installation!.Value, TenantId = tenantId }
                }, token);
                if (decision.Kind == AuthorizationDecisionKind.Unavailable) throw Unavailable();
                if (decision.Kind != AuthorizationDecisionKind.Allow) throw Denied(false);
            }
        }
        var store = commerce.Current;
        var market = store?.Market;
        if (string.IsNullOrWhiteSpace(market) || market.Length > 16 || market != market.Trim()
            || (store!.AllowedMarkets is { } allowed && !allowed.Contains(market, StringComparer.Ordinal)))
            throw Unavailable();

        // The admin selector is not proof of seller identity. Do not disclose existence before authorization.
        if (owner == AudienceRouteOwner.AdminSeller)
        {
            var result = await sellers.ResolveAsync([targetSeller!.Value], token);
            if (result.IsFailure) throw Unavailable();
            if (result.Value.Count != 1 || result.Value[0] != targetSeller.Value) throw Missing();
        }
        return new(new AudienceScope(tenantId, market, targetSeller), actor);
    }

    private static bool HasGlobal(IReadOnlyList<PlatformPermissionGrant> grants, string permission) =>
        grants.Any(g => g.PermissionId == permission && !g.DeniedByCeiling
            && g.ScopeKind == PlatformAccessScopeKind.GlobalWithinOwner && g.ScopeResourceId is null);
    private static SemanticException Missing() => new(new SemanticError(CustomerAudienceErrorCodes.Missing));
    private static SemanticException Denied(bool seller) => new(new SemanticError(seller
        ? FoundationErrorCodes.SellerAuthorizationDenied : FoundationErrorCodes.AdminAuthorizationDenied));
    private static SemanticException Unavailable() => new(new SemanticError(FoundationErrorCodes.AdminAuthorizationUnavailable));
}
