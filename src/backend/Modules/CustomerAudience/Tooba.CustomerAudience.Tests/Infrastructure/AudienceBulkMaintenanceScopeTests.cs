using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Infrastructure.Maintenance;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed class AudienceBulkMaintenanceScopeTests
{
    [Fact]
    public void Worker_scope_is_bound_to_active_tenant_and_connection()
    {
        var tenant = new TenantContext(new("tenant-a"), TenantStatus.Active, new("db-a"),
            null, null, null, "host", null);
        var valid = new CommerceContext(new(ToobaEdition.SingleStore, "test"), tenant, new("db-a"), "trace");
        Assert.Equal("tenant-a", AudienceBulkMaintenanceScope.RequireTenantKey(valid));
        Assert.Throws<ContractOperationException>(() => AudienceBulkMaintenanceScope.RequireTenantKey(valid with
            { DatabaseConnectionReference = new("db-b") }));
        Assert.Throws<ContractOperationException>(() => AudienceBulkMaintenanceScope.RequireTenantKey(valid with
            { Tenant = tenant with { Status = TenantStatus.Disabled } }));
        Assert.Throws<ContractOperationException>(() => AudienceBulkMaintenanceScope.RequireTenantKey(valid with { Tenant = null }));
    }

    [Fact]
    public void Marketplace_requires_no_tenant_and_a_resolved_connection()
    {
        var valid = new CommerceContext(new(ToobaEdition.Marketplace, "test"), null, new("market-db"), "trace");
        Assert.Equal("", AudienceBulkMaintenanceScope.RequireTenantKey(valid));
        Assert.Throws<ContractOperationException>(() => AudienceBulkMaintenanceScope.RequireTenantKey(null));
        Assert.Throws<ContractOperationException>(() => AudienceBulkMaintenanceScope.RequireTenantKey(valid with
            { DatabaseConnectionReference = new("") }));
        Assert.Throws<ContractOperationException>(() => AudienceBulkMaintenanceScope.RequireTenantKey(valid with
            { Edition = new(ToobaEdition.Unset, "test") }));
        Assert.Throws<ContractOperationException>(() => AudienceBulkMaintenanceScope.RequireTenantKey(valid with
            { Tenant = new(new("tenant-a"), TenantStatus.Active, new("market-db"), null, null, null, "host", null) }));
    }
}
