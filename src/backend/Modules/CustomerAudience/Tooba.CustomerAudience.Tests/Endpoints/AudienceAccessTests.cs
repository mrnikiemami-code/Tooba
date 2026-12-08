using Microsoft.AspNetCore.Http;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Observability.Tracing;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Endpoints.Authorization;
using Tooba.Party.Contracts.Ports;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Endpoints;

public sealed class AudienceAccessTests
{
    [Fact]
    public async Task Platform_permissions_are_independent_and_rechecked_after_revocation()
    {
        var h = new Harness();
        var grant = await h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.Assign);
        Assert.Equal(h.Admin.Actor, grant.Actor);
        Assert.Null(grant.Scope.SellerPartyId);
        Assert.Equal("IR", grant.Scope.Market);
        Assert.Null(grant.Scope.TenantId);
        Assert.Equal(PlatformAccessOwnerKind.Platform, h.Grants.Owner);
        h.Grants.Values = [Global("customeraudience.view"), Global("order.view")];
        await h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadAssignments);
        await Denied(h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.Assign), FoundationErrorCodes.AdminAuthorizationDenied);
        await Denied(h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ManageMasters), FoundationErrorCodes.AdminAuthorizationDenied);
        h.Grants.Values = [Global("customeraudience.view"), Global("customeraudience.manage")];
        await h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ManageMasters);
        await Denied(h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadAssignments), FoundationErrorCodes.AdminAuthorizationDenied);
        h.Authority.Decision = AuthorizationDecision.Deny();
        await Denied(h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadMasters), FoundationErrorCodes.AdminAuthorizationDenied);
        h.Authority.Decision = AuthorizationDecision.Unavailable("test");
        await Denied(h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadMasters), FoundationErrorCodes.AdminAuthorizationUnavailable);
        h.Authority.Decision = AuthorizationDecision.Allow();
        await h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadMasters);
        Assert.Equal(0, h.Seller.Calls);
        Assert.Equal(0, h.Lookup.Calls);
        Assert.All(h.Authority.Checks, check =>
        {
            Assert.Equal(ToobaEdition.Marketplace, check.CallContext.Edition);
            Assert.Null(check.CallContext.TenantId);
        });
    }

    [Fact]
    public async Task Seller_uses_authenticated_owner_and_whole_owner_grants_only()
    {
        var h = new Harness();
        var grant = await h.Resolve(AudienceRouteOwner.Seller, AudienceOperation.Assign, Guid.NewGuid());
        Assert.Equal(h.Seller.Actor, grant.Actor);
        Assert.Equal(h.Seller.Seller, grant.Scope.SellerPartyId);
        Assert.Equal("IR", grant.Scope.Market);
        Assert.Equal(PlatformAccessOwnerKind.Seller, h.Grants.Owner);
        Assert.Equal(h.Seller.Seller, h.Grants.Seller);
        Assert.Empty(h.Authority.Checks);
        Assert.Equal(0, h.Admin.Calls);
        Assert.Equal(0, h.Lookup.Calls);

        h.Grants.Values = [Global("customeraudience.view"), Global("customeraudience.assign"),
            new("order.view", PlatformAccessScopeKind.Category, Guid.NewGuid(), false)];
        await Denied(h.Resolve(AudienceRouteOwner.Seller, AudienceOperation.Assign), FoundationErrorCodes.SellerAuthorizationDenied);
        h.Grants.Values = [Global("customeraudience.view"), Global("order.view"),
            new("customeraudience.assign", PlatformAccessScopeKind.GlobalWithinOwner, null, true)];
        await Denied(h.Resolve(AudienceRouteOwner.Seller, AudienceOperation.Assign), FoundationErrorCodes.SellerAuthorizationDenied);
        h.Grants.Values = [Global("customeraudience.view")];
        h.Commerce.Current = new StoreCommerceContext("TR", null, null) { AllowedMarkets = ["IR"] };
        await Denied(h.Resolve(AudienceRouteOwner.Seller, AudienceOperation.ReadMasters), FoundationErrorCodes.AdminAuthorizationUnavailable);
        h.Commerce.Current = null;
        await Denied(h.Resolve(AudienceRouteOwner.Seller, AudienceOperation.ReadMasters), FoundationErrorCodes.AdminAuthorizationUnavailable);
    }

    [Fact]
    public async Task Admin_seller_selector_requires_platform_authority_before_party_lookup()
    {
        var h = new Harness();
        var target = Guid.NewGuid();
        h.Lookup.Values = [target];
        var grant = await h.Resolve(AudienceRouteOwner.AdminSeller, AudienceOperation.ManageMasters, target);
        Assert.Equal(h.Admin.Actor, grant.Actor);
        Assert.Equal(target, grant.Scope.SellerPartyId);
        Assert.Equal(PlatformAccessOwnerKind.Platform, h.Grants.Owner);
        Assert.Null(h.Grants.Seller);
        Assert.Equal(new[] { target }, h.Lookup.LastIds);
        Assert.Equal(1, h.Lookup.Calls);
        h.Grants.Values = [Global("customeraudience.view")];
        await Denied(h.Resolve(AudienceRouteOwner.AdminSeller, AudienceOperation.ManageMasters, target), FoundationErrorCodes.AdminAuthorizationDenied);
        Assert.Equal(1, h.Lookup.Calls);
        h.Lookup.Values = [];
        await Denied(h.Resolve(AudienceRouteOwner.AdminSeller, AudienceOperation.ReadMasters, target), CustomerAudienceErrorCodes.Missing);
        h.Lookup.Values = [Guid.NewGuid()];
        await Denied(h.Resolve(AudienceRouteOwner.AdminSeller, AudienceOperation.ReadMasters, target), CustomerAudienceErrorCodes.Missing);
        h.Lookup.Fail = true;
        await Denied(h.Resolve(AudienceRouteOwner.AdminSeller, AudienceOperation.ReadMasters, target), FoundationErrorCodes.AdminAuthorizationUnavailable);
        await Denied(h.Resolve(AudienceRouteOwner.AdminSeller, AudienceOperation.ReadMasters, Guid.Empty), CustomerAudienceErrorCodes.Missing);
        Assert.Equal(0, h.Seller.Calls);
    }

    [Fact]
    public async Task Single_store_requires_active_tenant_and_rejects_seller_routes()
    {
        var h = new Harness();
        h.Edition.Current = new EditionContext(ToobaEdition.SingleStore, "test");
        await Denied(h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadMasters), FoundationErrorCodes.AdminAuthorizationUnavailable);
        h.Tenant.Current = new TenantContext(new TenantId("test-store"), TenantStatus.Active,
            new ConnectionReference("test-db"), "Test", null, null, "test.local", null);
        var grant = await h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadMasters);
        Assert.Equal("test-store", grant.Scope.TenantId);
        Assert.Null(grant.Scope.SellerPartyId);
        Assert.Equal("test-store", Assert.Single(h.Authority.Checks).CallContext.TenantId);
        await Denied(h.Resolve(AudienceRouteOwner.Seller, AudienceOperation.ReadMasters), CustomerAudienceErrorCodes.Missing);
        await Denied(h.Resolve(AudienceRouteOwner.AdminSeller, AudienceOperation.ReadMasters, Guid.NewGuid()), CustomerAudienceErrorCodes.Missing);
        Assert.Equal(0, h.Seller.Calls);
        Assert.Equal(0, h.Lookup.Calls);
        h.Edition.Current = new EditionContext(ToobaEdition.Marketplace, "test");
        await Denied(h.Resolve(AudienceRouteOwner.Platform, AudienceOperation.ReadMasters), FoundationErrorCodes.AdminAuthorizationUnavailable);
    }

    private static async Task Denied(Task<AuthorizedAudience> task, string code) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<SemanticException>(async () => { await task; })).Error.Code);

    private static PlatformPermissionGrant Global(string id) => new(id, PlatformAccessScopeKind.GlobalWithinOwner, null, false);

    private sealed class Harness
    {
        public readonly AdminGate Admin = new();
        public readonly SellerGate Seller = new();
        public readonly GrantReader Grants = new();
        public readonly AuthorityGate Authority = new();
        public readonly EditionStub Edition = new();
        public readonly TenantStub Tenant = new();
        public readonly CommerceStub Commerce = new();
        public readonly SellerLookup Lookup = new();

        public Task<AuthorizedAudience> Resolve(AudienceRouteOwner owner, AudienceOperation operation, Guid? target = null)
        {
            var http = new DefaultHttpContext();
            http.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new AudienceRouteAuthority(owner)), "test"));
            if (target.HasValue) http.Request.RouteValues["sellerPartyId"] = target.Value.ToString("D");
            http.Request.QueryString = new QueryString("?market=TR&sellerPartyId=" + Guid.NewGuid());
            http.Request.Headers["X-Tooba-Market"] = "TR";
            return new AudienceAccess(Admin, Seller, Grants, Authority, Edition, Tenant, Commerce, Lookup, new ModuleCallTracer())
                .RequireAsync(http, operation, CancellationToken.None);
        }
    }

    private sealed class AdminGate : IAdminPanelAccess
    {
        public Guid Actor { get; } = Guid.NewGuid();
        public int Calls { get; private set; }
        public Task<Guid> RequireAuthorizedAsync(HttpRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Actor);
        }
    }

    private sealed class SellerGate : ISellerPanelAccess
    {
        public Guid Actor { get; } = Guid.NewGuid();
        public Guid Seller { get; } = Guid.NewGuid();
        public int Calls { get; private set; }
        public Task<(Guid ActorUserId, Guid SellerPartyId)> RequireAuthorizedAsync(HttpRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult((Actor, Seller));
        }
    }

    private sealed class GrantReader : IPlatformEffectiveAccessReader
    {
        public IReadOnlyList<PlatformPermissionGrant> Values { get; set; } =
            [Global("customeraudience.view"), Global("customeraudience.manage"), Global("customeraudience.assign"), Global("order.view")];
        public PlatformAccessOwnerKind Owner { get; private set; }
        public Guid? Seller { get; private set; }
        public Task<IReadOnlyList<PlatformPermissionGrant>> GetEffectivePermissionsAsync(Guid userId,
            PlatformAccessOwnerKind ownerKind, Guid? ownerScopeId, CancellationToken cancellationToken)
        {
            Owner = ownerKind;
            Seller = ownerScopeId;
            return Task.FromResult(Values);
        }
    }

    private sealed class AuthorityGate : IAuthorizationService
    {
        public AuthorizationDecision Decision { get; set; } = AuthorizationDecision.Allow();
        public List<AuthorizationCheck> Checks { get; } = [];
        public Task<AuthorizationDecision> CanAsync(AuthorizationCheck check, CancellationToken cancellationToken)
        {
            Checks.Add(check);
            return Task.FromResult(Decision);
        }
    }

    private sealed class SellerLookup : ISellerReferenceLookup
    {
        public IReadOnlyList<Guid> Values { get; set; } = [];
        public Guid[] LastIds { get; private set; } = [];
        public int Calls { get; private set; }
        public bool Fail { get; set; }
        public Task<Result<IReadOnlyList<Guid>>> ResolveAsync(Guid[] ids, CancellationToken token)
        {
            Calls++;
            LastIds = ids;
            return Task.FromResult(Fail
                ? Result.Failure<IReadOnlyList<Guid>>(new SemanticError("party.test.unavailable"))
                : Result.Success<IReadOnlyList<Guid>>(Values));
        }
    }

    private sealed class EditionStub : ICurrentEdition
    {
        public EditionContext? Current { get; set; } = new(ToobaEdition.Marketplace, "test");
    }

    private sealed class TenantStub : ICurrentTenant
    {
        public TenantContext? Current { get; set; }
    }

    private sealed class CommerceStub : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; set; } = new StoreCommerceContext("IR", null, null) { AllowedMarkets = ["IR"] };
    }
}
