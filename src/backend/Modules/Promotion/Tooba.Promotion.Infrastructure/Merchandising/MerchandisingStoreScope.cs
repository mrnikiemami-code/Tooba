using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Merchandising;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Merchandising;

// The same authority for admin, cart/eligibility and storefront consumers.
// Marketplace has no TenantId and must not inherit the SingleStore development seed.
internal sealed class MerchandisingStoreScope(ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce)
    : IMerchandisingStoreScope
{
    public Guid? ResolveStoreId() => Resolve(commerce.Current, storeCommerce.Current);

    internal static Guid? Resolve(CommerceContext? commerce, StoreCommerceContext? store)
    {
        if (commerce is null || string.IsNullOrWhiteSpace(commerce.Edition.DeploymentId)
            || string.IsNullOrWhiteSpace(commerce.DatabaseConnectionReference.Value))
            return null;
        if (commerce.Edition.Edition == ToobaEdition.Marketplace)
            return commerce.Tenant is null && store?.MerchandisingStoreId is Guid id && id != Guid.Empty ? id : null;
        if (commerce.Edition.Edition != ToobaEdition.SingleStore || commerce.Tenant is not { Status: TenantStatus.Active } tenant
            || tenant.ConnectionReference != commerce.DatabaseConnectionReference || string.IsNullOrWhiteSpace(tenant.TenantId.Value))
            return null;

        // The host resolves StoreCommerce from this tenant's own control-plane record,
        // never the deployment defaults or the request host. Explicit binding wins.
        if (store?.MerchandisingStoreId is Guid configured)
            return configured != Guid.Empty ? configured : null;

        // Preserve already provisioned legacy SingleStore identities only when no binding was supplied.
        var tenantId = tenant.TenantId.Value;
        if (string.Equals(tenantId, "store-alpha", StringComparison.OrdinalIgnoreCase))
            return MerchandisingDevelopmentIds.StoreAlphaId;
        return Guid.TryParse(tenantId, out var parsed) && parsed != Guid.Empty ? parsed : null;
    }
}
