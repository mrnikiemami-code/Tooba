using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionTerminalOwnerAuthorityTests
{
    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;
    private sealed record User(Guid? UserId) : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated => UserId.HasValue;
    }
    private sealed class Owner(OrderPromotionTerminalAuthority? fact) : IOrderPromotionTerminalAuthorityReader
    {
        public Task<OrderPromotionTerminalAuthority?> ReadAsync(OrderPromotionTerminalLookup key, CancellationToken token) =>
            Task.FromResult(fact);
    }

    private sealed class Fixture
    {
        internal readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(3);
        internal readonly CampaignPolicyScope Scope = new("fixture", ToobaEdition.Marketplace, null, Guid.NewGuid(), "IR");
        internal readonly Guid Actor = Guid.NewGuid();
        internal readonly OrderPromotionTerminalAuthority Fact;

        internal Fixture()
        {
            Fact = new(OrderPromotionTerminalOperation.Commit,
                new(Scope.DeploymentId, Scope.Edition.ToString(), Scope.TenantId, Scope.StoreId, Scope.Market),
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Actor, Guid.NewGuid(),
                1, Now.AddMinutes(5), Guid.NewGuid(), Guid.NewGuid(), OrderPromotionTerminalReason.Unspecified,
                "test-only-order-final", null, Now.AddSeconds(-1), Now.AddMinutes(1), false);
        }

        internal static CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));
        internal OrderPromotionTerminalLookup Lookup => new(Fact.OperationId, Fact.CheckoutId, Fact.ClaimId, Fact.IntentId, Fact.CartId);
        internal PromotionTerminalCommand Command => new(PromotionClaimOperation.Commit, Fact.OperationId, Fact.ClaimId,
            Fact.CheckoutId, Fact.IntentId, 1, Fact.OrderId, Fact.OrderEventId, PromotionClaimReleaseReason.Unspecified);
        internal PromotionTerminalOwnerAuthority Authority(IEnumerable<IOrderPromotionTerminalAuthorityReader> owners, bool worker = false) =>
            new(owners, new Commerce(new(new(ToobaEdition.Marketplace, Scope.DeploymentId), null, new ConnectionReference("unused"), "test")),
                new Store(new StoreCommerceContext("IR", "IRR", "Marketplace")
                    { MerchandisingStoreId = Scope.StoreId, AllowedMarkets = ["IR"] }),
                new User(worker ? null : Actor), new FixedClock(Now));
    }

    [Fact]
    public async Task No_provider_or_duplicate_provider_never_authorizes()
    {
        var f = new Fixture();
        Assert.Null(await f.Authority([]).ReadAsync(f.Lookup, f.Command, Fixture.Budget(), default));
        Assert.Null(await f.Authority([new Owner(f.Fact), new Owner(f.Fact)])
            .ReadAsync(f.Lookup, f.Command, Fixture.Budget(), default));
    }

    [Fact]
    public async Task Verified_fact_binds_exact_owner_event_scope_and_expiration()
    {
        var f = new Fixture();
        var auth = Assert.IsType<PromotionTerminalOwnerAuthority.Verified>(await f.Authority([new Owner(f.Fact)])
            .ReadAsync(f.Lookup, f.Command, Fixture.Budget(), default));
        Assert.Equal(f.Fact.ClaimExpiresAt, auth.Proof.TerminalBinding!.ExpectedClaimExpiresAt);
        Assert.Equal(f.Fact.CustomerId, auth.Subject.CustomerId);
        Assert.Equal(f.Command, auth.Command);
        Assert.Equal(f.Now.AddSeconds(30), auth.Proof.ValidUntil);
        foreach (var other in new[]
        {
            f.Fact with { Scope = f.Fact.Scope with { StoreId = Guid.NewGuid() } },
            f.Fact with { ActorUserId = Guid.NewGuid() },
            f.Fact with { ClaimId = Guid.NewGuid() },
            f.Fact with { CartId = Guid.NewGuid() },
            f.Fact with { OrderEventId = Guid.NewGuid() },
            f.Fact with { ExpectedClaimVersion = 2 },
            f.Fact with { ValidUntil = f.Now },
            f.Fact with { LifecycleReference = "" }
        })
            Assert.Null(await f.Authority([new Owner(other)]).ReadAsync(f.Lookup, f.Command, Fixture.Budget(), default));
    }

    [Fact]
    public async Task Expiry_requires_deterministic_operation_and_explicit_barrier()
    {
        var f = new Fixture();
        var operation = CampaignClaimIntentHash.ExpireOperationId(f.Scope, f.Fact.ClaimId, 1, Fixture.Budget(), default);
        var expiry = f.Fact with { Operation = OrderPromotionTerminalOperation.Expire, OperationId = operation,
            OrderId = null, OrderEventId = null, ClaimExpiresAt = f.Now, ExpiryBarrierReference = "test-only-durable-barrier" };
        var key = f.Lookup with { OperationId = operation };
        var command = f.Command with { Operation = PromotionClaimOperation.Expire, OperationId = operation,
            OrderId = null, OrderEventId = null };
        Assert.NotNull(await f.Authority([new Owner(expiry)], true).ReadAsync(key, command, Fixture.Budget(), default));
        Assert.Null(await f.Authority([new Owner(expiry with { ExpiryBarrierReference = null })], true)
            .ReadAsync(key, command, Fixture.Budget(), default));
        var wrong = Guid.NewGuid();
        Assert.Null(await f.Authority([new Owner(expiry with { OperationId = wrong })], true)
            .ReadAsync(key with { OperationId = wrong }, command with { OperationId = wrong }, Fixture.Budget(), default));
    }
}
