using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.Storefront;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Order checks its own current store and market before returning a durable intent or receipt.
/// An authenticated actor may own checkouts in multiple stores; actor identity alone is not store scope.</summary>
internal static class OrderPromotionIntentScopeAuthority
{
    internal static bool Matches(OrderPromotionIntentScope? scope, CommerceContext? context, StoreCommerceContext? store) =>
        scope is not null && context is not null && store is not null && scope.StoreId != Guid.Empty
        && scope.DeploymentId == context.Edition.DeploymentId && scope.Edition == context.Edition.Edition.ToString()
        && scope.TenantId == context.Tenant?.TenantId.Value && store.MerchandisingStoreId == scope.StoreId
        && !string.IsNullOrWhiteSpace(context.DatabaseConnectionReference.Value)
        && (store.AllowedMarkets is { } allowed ? allowed.Contains(scope.Market)
            : string.Equals(store.Market, scope.Market, StringComparison.Ordinal))
        && (context.Edition.Edition switch
        {
            ToobaEdition.Marketplace => context.Tenant is null,
            ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } tenant
                && tenant.ConnectionReference == context.DatabaseConnectionReference,
            _ => false
        });
}
