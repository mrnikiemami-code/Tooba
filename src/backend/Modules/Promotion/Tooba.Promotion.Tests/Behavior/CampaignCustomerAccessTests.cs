using Microsoft.AspNetCore.Http;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Observability.Tracing;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Endpoints.Authoring;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignCustomerAccessTests
{
    [Fact]
    public async Task Platform_read_and_write_require_separate_current_permissions()
    {
        var h = new Harness();
        var first = await h.Resolve(CampaignCustomerRouteOwner.Platform);
        Assert.Equal(h.Admin.Actor, first.Scope.ActorUserId);
        Assert.Null(first.Scope.Campaign.CallerSellerId);
        Assert.Null(first.Scope.Campaign.OwnerSellerId);
        Assert.Null(first.Grant.SellerPartyId);
        Assert.Null(first.Grant.Market);
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(first.Scope, first.Grant, null);
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(first.Scope, first.Grant, Guid.NewGuid()));

        h.Grants.Values = [Global("promotion.view"), Global("order.view")];
        var denied = await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Platform, true));
        Assert.Equal(FoundationErrorCodes.AdminAuthorizationDenied, denied.Error.Code);
        await h.Resolve(CampaignCustomerRouteOwner.Platform);
        h.Grants.Values = [Global("promotion.view"), Global("promotion.manage")];
        await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Platform));
        Assert.Equal(4, h.Admin.Calls);
        Assert.Equal(4, h.Grants.Calls);
        Assert.Equal(0, h.Seller.Calls);
        Assert.All(h.Authorization.Checks, check =>
        {
            Assert.Equal(ToobaEdition.Marketplace, check.CallContext.Edition);
            Assert.Null(check.CallContext.TenantId);
        });
    }

    [Fact]
    public async Task Seller_grant_binds_authenticated_owner_and_control_plane_market()
    {
        var h = new Harness();
        var http = new DefaultHttpContext();
        http.Request.QueryString = new QueryString("?market=TR&sellerPartyId=" + Guid.NewGuid());
        http.Request.Headers["X-Tooba-Market"] = "TR";
        var result = await h.Resolve(CampaignCustomerRouteOwner.Seller, true, http: http);
        Assert.Equal(h.Seller.Actor, result.Scope.ActorUserId);
        Assert.Equal(h.Seller.Seller, result.Scope.Campaign.CallerSellerId);
        Assert.Equal(h.Seller.Seller, result.Scope.Campaign.OwnerSellerId);
        Assert.Equal(h.Seller.Seller, result.Scope.Campaign.EffectiveOwnerSellerId);
        Assert.Equal(h.Seller.Seller, result.Grant.SellerPartyId);
        Assert.Equal("IR", result.Grant.Market);
        Assert.Equal(PlatformAccessOwnerKind.Seller, h.Grants.LastOwner);
        Assert.Equal(h.Seller.Seller, h.Grants.LastSeller);
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(result.Scope, result.Grant, Guid.NewGuid()));
        h.Commerce.Current = new StoreCommerceContext("TR", null, null) { AllowedMarkets = ["TR"] };
        var next = await h.Resolve(CampaignCustomerRouteOwner.Seller);
        Assert.NotEqual(CampaignCustomerSessionScopePolicy.Fingerprint(result.Scope, result.Grant),
            CampaignCustomerSessionScopePolicy.Fingerprint(next.Scope, next.Grant));
        Assert.Equal(0, h.Admin.Calls);
        Assert.Empty(h.Authorization.Checks);
    }

    [Fact]
    public async Task Admin_seller_resource_selector_does_not_grant_seller_authority()
    {
        var h = new Harness();
        var target = Guid.NewGuid();
        var result = await h.Resolve(CampaignCustomerRouteOwner.AdminSeller, true, target);
        Assert.Null(result.Scope.Campaign.CallerSellerId);
        Assert.Equal(target, result.Scope.Campaign.OwnerSellerId);
        Assert.Equal(target, result.Scope.Campaign.EffectiveOwnerSellerId);
        Assert.Equal(target, result.Grant.SellerPartyId);
        Assert.Equal("IR", result.Grant.Market);
        Assert.Equal(PlatformAccessOwnerKind.Platform, h.Grants.LastOwner);
        Assert.Null(h.Grants.LastSeller);
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(result.Scope, result.Grant, Guid.NewGuid()));
        var mismatched = result.Scope with
        {
            Campaign = result.Scope.Campaign with { OwnerSellerId = Guid.NewGuid() },
        };
        Assert.Throws<ContractOperationException>(() =>
            CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(mismatched, result.Grant, null));
        Assert.Equal(0, h.Seller.Calls);
    }

    [Fact]
    public async Task Missing_market_wrong_edition_and_scoped_or_ceiling_grants_fail_closed()
    {
        var h = new Harness();
        h.Commerce.Current = new StoreCommerceContext("IR", null, null) { AllowedMarkets = ["TR"] };
        await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Seller));
        h.Commerce.Current = null;
        await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Seller));
        h.Commerce.Current = new StoreCommerceContext("IR", null, null);
        h.Grants.Values = [Global("promotion.view"), new("order.view", PlatformAccessScopeKind.Category, Guid.NewGuid(), false)];
        await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Seller));
        h.Grants.Values = [Global("promotion.view"), new("order.view", PlatformAccessScopeKind.GlobalWithinOwner, null, true)];
        await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Seller));
        h.Edition.Current = new EditionContext(ToobaEdition.SingleStore, "test");
        h.Tenant.Current = new TenantContext(new TenantId("test-store"), TenantStatus.Active,
            new ConnectionReference("test-db"), "Test", null, null, "test.local", null);
        var calls = h.Seller.Calls;
        await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Seller));
        Assert.Equal(calls, h.Seller.Calls);
    }

    [Fact]
    public async Task Revocation_outage_and_missing_actor_never_use_cached_authority()
    {
        var h = new Harness();
        await h.Resolve(CampaignCustomerRouteOwner.Platform, true);
        h.Authorization.Decision = AuthorizationDecision.Deny();
        var denied = await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Platform, true));
        Assert.Equal(FoundationErrorCodes.AdminAuthorizationDenied, denied.Error.Code);
        h.Authorization.Decision = AuthorizationDecision.Unavailable("test");
        var unavailable = await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Platform));
        Assert.Equal(FoundationErrorCodes.AdminAuthorizationUnavailable, unavailable.Error.Code);
        h.Authorization.Decision = AuthorizationDecision.Allow();
        h.Admin.Actor = Guid.Empty;
        await Assert.ThrowsAsync<SemanticException>(() => h.Resolve(CampaignCustomerRouteOwner.Platform));
        h.Admin.Actor = Guid.NewGuid();
        h.Grants.Failure = new InvalidOperationException("controlled reader outage");
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Resolve(CampaignCustomerRouteOwner.Platform));
    }

    private static PlatformPermissionGrant Global(string id) => new(id, PlatformAccessScopeKind.GlobalWithinOwner, null, false);

    private sealed class Harness
    {
        public readonly AdminGate Admin = new();
        public readonly SellerGate Seller = new();
        public readonly GrantReader Grants = new();
        public readonly AuthorizationGate Authorization = new();
        public readonly EditionStub Edition = new();
        public readonly TenantStub Tenant = new();
        public readonly CommerceStub Commerce = new();
        public readonly Guid Campaign = Guid.NewGuid();

        public Task<AuthorizedCampaignCustomerAccess> Resolve(CampaignCustomerRouteOwner owner, bool mutate = false,
            Guid? requested = null, HttpContext? http = null) =>
            new CampaignCustomerAccess(Admin, Seller, Grants, Authorization, Edition, Tenant, Commerce, new ModuleCallTracer())
                .RequireOwnerAsync(http ?? new DefaultHttpContext(), Campaign, owner, requested, mutate, CancellationToken.None);
    }

    private sealed class AdminGate : IAdminPanelAccess
    {
        public Guid Actor { get; set; } = Guid.NewGuid();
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
            [Global("promotion.view"), Global("promotion.manage"), Global("order.view")];
        public int Calls { get; private set; }
        public PlatformAccessOwnerKind LastOwner { get; private set; }
        public Guid? LastSeller { get; private set; }
        public Exception? Failure { get; set; }

        public Task<IReadOnlyList<PlatformPermissionGrant>> GetEffectivePermissionsAsync(Guid userId,
            PlatformAccessOwnerKind ownerKind, Guid? ownerScopeId, CancellationToken cancellationToken)
        {
            Calls++;
            LastOwner = ownerKind;
            LastSeller = ownerScopeId;
            return Failure is null ? Task.FromResult(Values) : Task.FromException<IReadOnlyList<PlatformPermissionGrant>>(Failure);
        }
    }

    private sealed class AuthorizationGate : IAuthorizationService
    {
        public AuthorizationDecision Decision { get; set; } = AuthorizationDecision.Allow();
        public List<AuthorizationCheck> Checks { get; } = [];
        public Task<AuthorizationDecision> CanAsync(AuthorizationCheck check, CancellationToken cancellationToken)
        {
            Checks.Add(check);
            return Task.FromResult(Decision);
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
