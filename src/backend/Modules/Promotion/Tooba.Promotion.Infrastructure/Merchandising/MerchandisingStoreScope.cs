using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Merchandising;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Merchandising;

// The same authority for the admin authoring path and the cart/eligibility pricing path.
// Marketplace has no TenantId and must not inherit the SingleStore development seed.
internal static class MerchandisingStoreScope
{
    internal static Guid? Resolve(CommerceContext? commerce, StoreCommerceContext? store)
    {
        if (commerce is null || string.IsNullOrWhiteSpace(commerce.Edition.DeploymentId)
            || string.IsNullOrWhiteSpace(commerce.DatabaseConnectionReference.Value))
            return null;
        if (commerce.Edition.Edition == ToobaEdition.Marketplace)
            return commerce.Tenant is null && store?.MerchandisingStoreId is Guid id && id != Guid.Empty ? id : null;
        if (commerce.Edition.Edition != ToobaEdition.SingleStore || commerce.Tenant is not { Status: TenantStatus.Active } tenant
            || tenant.ConnectionReference != commerce.DatabaseConnectionReference)
            return null;

        var tenantId = tenant.TenantId.Value;
        if (string.Equals(tenantId, "store-alpha", StringComparison.OrdinalIgnoreCase))
            return MerchandisingDevelopmentIds.StoreAlphaId;
        return Guid.TryParse(tenantId, out var parsed) && parsed != Guid.Empty ? parsed : null;
    }
}
