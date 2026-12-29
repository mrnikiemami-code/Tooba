using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Economic execution requires explicit store provisioning; a legacy merchandising
// tenant alias or a caller-provided store id alone cannot authorize a financial grant.
internal static class CampaignEconomicScopeAuthority
{
    internal static bool Matches(CampaignPolicyScope? scope, CommerceContext? commerce, StoreCommerceContext? store) =>
        scope is { IsValid: true } && commerce is not null && store is not null
        && scope.DeploymentId == commerce.Edition.DeploymentId
        && scope.DeploymentId.Length <= 128
        && scope.Edition == commerce.Edition.Edition
        && scope.TenantId == commerce.Tenant?.TenantId.Value
        && (scope.TenantId is null || scope.TenantId.Length <= 128)
        && !string.IsNullOrWhiteSpace(commerce.DatabaseConnectionReference.Value)
        && store.MerchandisingStoreId == scope.StoreId
        && (store.AllowedMarkets is { } allowed
            ? allowed.Contains(scope.Market)
            : string.Equals(store.Market, scope.Market, StringComparison.Ordinal))
        && (commerce.Edition.Edition switch
        {
            ToobaEdition.Marketplace => commerce.Tenant is null,
            ToobaEdition.SingleStore => commerce.Tenant is { Status: TenantStatus.Active } tenant
                && tenant.ConnectionReference == commerce.DatabaseConnectionReference,
            _ => false
        });
    internal static bool MatchesStoredScope(CampaignEconomicPublicationRow publication, CampaignPolicyScope scope) =>
        publication.DeploymentId == scope.DeploymentId && publication.Edition == scope.Edition.ToString()
        && publication.TenantId == scope.TenantId && publication.StoreId == scope.StoreId
        && publication.Market == scope.Market;
}
