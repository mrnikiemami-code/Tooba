using Tooba.BuildingBlocks;

namespace Tooba.Promotion.Infrastructure.Directories;

internal static class EligibilityCommerceScope
{
    internal static CommerceContext Require(ICurrentCommerceContext commerce)
    {
        var context = commerce.Current;
        if (context is null || string.IsNullOrWhiteSpace(context.Edition.DeploymentId)
            || string.IsNullOrWhiteSpace(context.DatabaseConnectionReference.Value) || !ValidOwner(context))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.EligibilityCommerceContextUnresolved);
        return context;
    }

    private static bool ValidOwner(CommerceContext context) => context.Edition.Edition switch
    {
        ToobaEdition.Marketplace => context.Tenant is null,
        ToobaEdition.SingleStore => context.Tenant is { Status: TenantStatus.Active } tenant
            && !string.IsNullOrWhiteSpace(tenant.TenantId.Value)
            && tenant.ConnectionReference == context.DatabaseConnectionReference,
        _ => false
    };
}
