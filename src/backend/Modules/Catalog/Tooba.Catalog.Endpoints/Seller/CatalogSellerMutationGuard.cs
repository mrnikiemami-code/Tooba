using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Security;

namespace Tooba.Catalog.Endpoints.Seller;

/// <summary>Server-side write capability enforcement for seller-owned Catalog mutation endpoints.</summary>
internal sealed class CatalogSellerMutationGuard(IPlatformEffectiveAccessReader effectiveAccess)
{
    private static readonly string[] MutationPermissions = ["product.create", "product.edit"];

    internal async Task RequireAsync(Guid actorUserId, Guid sellerPartyId, CancellationToken cancellationToken)
    {
        var grants = await effectiveAccess.GetEffectivePermissionsAsync(actorUserId,
            PlatformAccessOwnerKind.Seller, sellerPartyId, cancellationToken);
        var allowed = grants.Any(grant =>
            MutationPermissions.Contains(grant.PermissionId, StringComparer.Ordinal)
            && !grant.DeniedByCeiling
            && grant.ScopeKind == PlatformAccessScopeKind.GlobalWithinOwner
            && grant.ScopeResourceId is null);
        if (!allowed)
            throw new SemanticException(new SemanticError(FoundationErrorCodes.SellerAuthorizationDenied));
    }
}
