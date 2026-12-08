using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Infrastructure.Maintenance;

// System maintenance authority is database/tenant-bound, not a user grant.
// Stored private operation keys cover historical markets and sellers without impersonation.
internal static class AudienceBulkMaintenanceScope
{
    internal static string RequireTenantKey(CommerceContext? current)
    {
        if (current is not null && !string.IsNullOrWhiteSpace(current.DatabaseConnectionReference.Value))
        {
            if (current.Edition.Edition == ToobaEdition.Marketplace && current.Tenant is null) return "";
            if (current.Edition.Edition == ToobaEdition.SingleStore
                && current.Tenant is { Status: TenantStatus.Active } tenant
                && !string.IsNullOrWhiteSpace(tenant.TenantId.Value)
                && tenant.TenantId.Value.Length <= 128 && tenant.TenantId.Value == tenant.TenantId.Value.Trim()
                && tenant.ConnectionReference == current.DatabaseConnectionReference)
                return tenant.TenantId.Value;
        }
        throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
    }
}
