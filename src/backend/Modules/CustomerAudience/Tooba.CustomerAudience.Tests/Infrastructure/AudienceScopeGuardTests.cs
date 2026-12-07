using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed class AudienceScopeGuardTests
{
    private sealed class Commerce : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; set; }
    }

    private sealed class Store : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; set; }
    }

    [Fact]
    public void Market_and_edition_must_match_actual_context_not_caller_assertion()
    {
        var commerce = new Commerce { Current = new(new(ToobaEdition.Marketplace, "test"), null, new("db"), "trace") };
        var store = new Store { Current = new("IR", "IRR", "web") { AllowedMarkets = ["IR"] } };
        var guard = new AudienceScopeGuard(commerce, store);
        var scope = new AudienceScope(null, "IR", Guid.NewGuid());
        guard.Require(scope, AudienceReferenceKind.CustomerGroup);
        Assert.Throws<ContractOperationException>(() => guard.Require(scope with { Market = "US" }, AudienceReferenceKind.CustomerGroup));
        Assert.Throws<ContractOperationException>(() => guard.Require(scope with { TenantId = "foreign" }, AudienceReferenceKind.CustomerGroup));
        commerce.Current = null;
        Assert.Throws<ContractOperationException>(() => guard.Require(scope, AudienceReferenceKind.CustomerGroup));
    }

    [Fact]
    public void Single_store_rejects_seller_scope_and_foreign_tenant()
    {
        var tenant = new TenantContext(new("tenant-1"), TenantStatus.Active, new("db"), null, null, null, "host", null);
        var commerce = new Commerce { Current = new(new(ToobaEdition.SingleStore, "test"), tenant, new("db"), "trace") };
        var guard = new AudienceScopeGuard(commerce, new Store { Current = new("IR", "IRR", "web") });
        var scope = new AudienceScope("tenant-1", "IR", null);
        guard.Require(scope, AudienceReferenceKind.MembershipLevel);
        Assert.Throws<ContractOperationException>(() => guard.Require(scope with { SellerPartyId = Guid.NewGuid() }, AudienceReferenceKind.MembershipLevel));
        Assert.Throws<ContractOperationException>(() => guard.Require(scope with { TenantId = "tenant-2" }, AudienceReferenceKind.MembershipLevel));
    }
}
