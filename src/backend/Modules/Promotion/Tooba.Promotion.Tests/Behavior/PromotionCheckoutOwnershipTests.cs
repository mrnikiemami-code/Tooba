using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Fulfillment;
using Tooba.Order.Contracts.Payments;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Adapters;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCheckoutOwnershipTests
{
    private static readonly Guid Checkout = Guid.NewGuid(), Cart = Guid.NewGuid(), Actor = Guid.NewGuid();

    private sealed class Principal : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated { get; set; } = true;
        public Guid? UserId { get; set; } = Actor;
    }

    private sealed class Commerce(CommerceContext current) : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; set; } = current;
    }

    private sealed class Store : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; set; } = new("IR", "IRR", "Marketplace");
    }

    private sealed class Owners : ICheckoutPaymentAccessReader, ICustomerCheckoutOwnershipReader
    {
        public int GuestCalls, FreshCalls;
        public string? Secret;
        public Action? DuringRead;
        public CustomerCheckoutOwnershipSnapshot? Snapshot = new(Checkout, Actor, Cart);
        public CheckoutPaymentAccessSnapshot? Access = new(Checkout, 1m, "IRR", null);

        public Task<CheckoutPaymentAccessSnapshot?> GetOwnedAsync(Guid checkoutId, Guid? cartId,
            string? guestSecret, Guid? authenticatedUserId, CancellationToken token)
        {
            Assert.Equal(Checkout, checkoutId);
            Assert.Equal(Cart, cartId);
            Assert.Null(authenticatedUserId);
            GuestCalls++;
            Secret = guestSecret;
            DuringRead?.Invoke();
            return Task.FromResult(Access);
        }

        public Task<CustomerCheckoutOwnershipSnapshot?> GetAsync(Guid checkoutId, CancellationToken token)
        {
            Assert.Equal(Checkout, checkoutId);
            FreshCalls++;
            DuringRead?.Invoke();
            return Task.FromResult(Snapshot);
        }

        public Task<CheckoutPaymentAccessSnapshot?> GetForMutationAsync(Guid checkoutId, Guid? cartId,
            string? guestSecret, Guid? authenticatedUserId, CancellationToken token) =>
            throw new InvalidOperationException("mutation path must not be called");

        public Task<CheckoutPaymentAccessSnapshot?> GetOwnedForPaymentResultAsync(Guid checkoutId,
            string? guestSecret, Guid? authenticatedUserId, CancellationToken token) =>
            throw new InvalidOperationException("unbound path must not be called");
    }

    private static Commerce Scope(ToobaEdition edition)
    {
        var connection = new ConnectionReference("fixture-db");
        TenantContext? tenant = edition == ToobaEdition.SingleStore
            ? new(new TenantId("tenant"), TenantStatus.Active, connection, null, null, null, "test.local", null) : null;
        return new(new(new(edition, "test-deployment"), tenant, connection, "test"));
    }

    private static async Task Denied(Func<Task> action)
    {
        var ex = await Assert.ThrowsAsync<ContractOperationException>(action);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, ex.Code);
    }

    [Theory]
    [InlineData(ToobaEdition.Marketplace)]
    [InlineData(ToobaEdition.SingleStore)]
    public async Task Authenticated_owner_exact_checkout_and_cart_are_required_on_every_read(ToobaEdition edition)
    {
        var owners = new Owners();
        var actor = new Principal();
        var reader = new PromotionCheckoutOwnershipReader(owners, owners, actor, Scope(edition), new Store());
        await reader.RequireOwnedAsync(Checkout, Cart, "ignored-guest-secret", default);
        Assert.Equal(0, owners.GuestCalls);
        Assert.Equal(1, owners.FreshCalls);
        foreach (var snapshot in new CustomerCheckoutOwnershipSnapshot?[]
            { null, new(Checkout, Guid.NewGuid(), Cart), new(Checkout, Actor, Guid.NewGuid()), new(Guid.NewGuid(), Actor, Cart) })
        {
            owners.Snapshot = snapshot;
            await Denied(() => reader.RequireOwnedAsync(Checkout, Cart, "ignored-guest-secret", default));
        }
        Assert.Equal(5, owners.FreshCalls);
    }

    [Fact]
    public async Task Guest_owner_proof_precedes_fresh_checkout_binding()
    {
        var owners = new Owners();
        var actor = new Principal { IsAuthenticated = false, UserId = null };
        var reader = new PromotionCheckoutOwnershipReader(owners, owners, actor, Scope(ToobaEdition.SingleStore), new Store());
        await Denied(() => reader.RequireOwnedAsync(Checkout, Cart, null, default));
        Assert.Equal(0, owners.GuestCalls);
        owners.Access = null;
        await Denied(() => reader.RequireOwnedAsync(Checkout, Cart, "proof", default));
        Assert.Equal(0, owners.FreshCalls);
        owners.Access = new(Checkout, 1m, "IRR", null);
        await reader.RequireOwnedAsync(Checkout, Cart, "proof", default);
        Assert.Equal("proof", owners.Secret);
        Assert.Equal(1, owners.FreshCalls);
        owners.Snapshot = new(Checkout, Actor, Guid.NewGuid());
        await Denied(() => reader.RequireOwnedAsync(Checkout, Cart, "proof", default));
    }

    [Fact]
    public async Task Scope_or_actor_drift_and_disabled_tenant_cannot_establish_ownership()
    {
        var owners = new Owners();
        var actor = new Principal();
        var scope = Scope(ToobaEdition.SingleStore);
        var store = new Store();
        var reader = new PromotionCheckoutOwnershipReader(owners, owners, actor, scope, store);
        owners.DuringRead = () => actor.UserId = Guid.NewGuid();
        await Denied(() => reader.RequireOwnedAsync(Checkout, Cart, null, default));
        actor.UserId = Actor;
        owners.DuringRead = () => scope.Current = scope.Current! with { TraceId = "changed" };
        await Denied(() => reader.RequireOwnedAsync(Checkout, Cart, null, default));
        owners.DuringRead = () => store.Current = new("IR", "USD", "Marketplace");
        await Denied(() => reader.RequireOwnedAsync(Checkout, Cart, null, default));
        owners.DuringRead = null;
        scope.Current = scope.Current! with { Tenant = scope.Current!.Tenant! with { Status = TenantStatus.Disabled } };
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.RequireOwnedAsync(Checkout, Cart, null, default));
        Assert.Equal(3, owners.FreshCalls);
    }
}
