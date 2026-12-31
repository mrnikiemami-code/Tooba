using Microsoft.Extensions.Logging.Abstractions;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Promotion.Contracts.Errors;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderPromotionReserveCoordinatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(1);
    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record User(Guid? UserId) : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated => UserId.HasValue;
    }

    // Isolate the real coordinator's protocol, not PostgreSQL or real commercial approval.
    // Copies deliberately model no-tracking reads and an independent compare-and-set store.
    private sealed class Store : IAcceptedPromotionIntentStore, IOrderPromotionReserveIntentReader
    {
        internal AcceptedPromotionIntent? Stored;
        internal int Writes;
        internal int Reads;
        internal bool LoseNextTransition;
        internal Func<AcceptedPromotionIntent, AcceptedPromotionIntent>? ChangeRead;
        internal Func<OrderPromotionReserveAuthority, OrderPromotionReserveAuthority>? ChangeAuthority;

        public Task<AcceptedPromotionIntent?> ReadOwnedAsync(OrderPromotionReserveLookup key, Guid actorId, CancellationToken token)
        {
            Reads++;
            var x = Stored;
            return Task.FromResult(x is not null && x.ActorUserId == actorId && x.OperationId == key.OperationId
                && x.IntentId == key.IntentId && x.ClaimId == key.ClaimId && x.CartId == key.CartId && x.CheckoutId == key.CheckoutId
                ? (ChangeRead?.Invoke(Copy(x)) ?? Copy(x)) : null);
        }

        public Task<bool> TryInsertAcceptedAsync(AcceptedPromotionIntent intent, CancellationToken token)
        {
            if (Stored is not null) return Task.FromResult(false);
            Stored = Copy(intent);
            Writes++;
            return Task.FromResult(true);
        }

        public Task<bool> TryTransitionAsync(AcceptedPromotionIntent next, string expectedStatus, DateTimeOffset expectedUpdatedAt,
            CancellationToken token)
        {
            if (Stored?.Status != expectedStatus || Stored.UpdatedAt != expectedUpdatedAt) return Task.FromResult(false);
            if (LoseNextTransition && next.Status == "Reserved")
            {
                LoseNextTransition = false;
                throw new InvalidOperationException("test-only persistence interruption");
            }
            Stored = Copy(next);
            Writes++;
            return Task.FromResult(true);
        }

        public Task<OrderPromotionReserveAuthority?> ReadAsync(OrderPromotionReserveLookup key, CancellationToken token)
        {
            var x = Stored;
            if (x is null || x.Status != "ReservePending" || x.OperationId != key.OperationId)
                return Task.FromResult<OrderPromotionReserveAuthority?>(null);
            var authority = new OrderPromotionReserveAuthority(x.OperationId, x.IntentId, x.ClaimId,
                x.CheckoutId, x.CartId, x.CartVersion, x.IntentSchemaVersion, x.CustomerId, x.ActorUserId,
                x.AcceptedPlanFingerprint, x.PolicyVersion, AcceptedPromotionIntentMaterialCodec.Decode(x)!, false);
            return Task.FromResult<OrderPromotionReserveAuthority?>(ChangeAuthority?.Invoke(authority) ?? authority);
        }

        private static AcceptedPromotionIntent Copy(AcceptedPromotionIntent x)
        {
            var result = AcceptedPromotionIntent.Create(x.IntentId, x.OperationId, x.ClaimId, x.CheckoutId, x.CartId,
                x.CartVersion, x.IntentSchemaVersion, x.CustomerId, x.ActorUserId, x.StoreId, x.CommerceScope,
                x.AcceptedPlanFingerprint, x.PolicyVersion, x.AcceptedSelectionsJson, x.AcceptedAt);
            if (x.Status == "Accepted") return result;
            result.MarkReservePending(x.UpdatedAt);
            if (x.Status == "ReservePending") return result;
            if (x.Status == "Rejected") result.RecordRejectedReceipt(x.PromotionReserveReceiptJson!, x.LastFailureCode!, x.UpdatedAt);
            else result.RecordReservedReceipt(x.PromotionReserveReceiptJson!, x.UpdatedAt);
            if (x.Status == "CompensationPending") result.MarkCompensationPending(x.LastFailureCode!, x.UpdatedAt);
            return result;
        }
    }

    private sealed class Gateway(Store store, Guid actor, Guid customer) : IOrderPromotionReserveGateway
    {
        internal int Verifications;
        internal int Attempts;
        internal Guid? SeenOperation;
        internal bool Unknown;
        internal bool Reject;
        internal string RejectionCode = PromotionErrorCodes.CheckoutV2Capacity;
        internal bool WrongReceipt;
        internal bool Deny;
        internal Action<AcceptOrderPromotionIntent>? DuringVerify;
        private readonly Guid evt = Guid.NewGuid();

        public Task<OrderVerifiedPromotionPlan?> VerifyAcceptedAsync(AcceptOrderPromotionIntent input, CancellationToken token)
        {
            Verifications++;
            DuringVerify?.Invoke(input);
            return Task.FromResult<OrderVerifiedPromotionPlan?>(Deny ? null : new(input.Key, input.CartVersion,
                input.IntentSchemaVersion, actor, customer, input.AcceptedPlanFingerprint, input.PolicyVersion, input.Material));
        }

        public Task<OrderPromotionReserveResult> ReserveAsync(OrderPromotionReserveAuthority authority, CancellationToken token)
        {
            Assert.Equal("ReservePending", store.Stored?.Status);
            Assert.Equal(authority.OperationId, store.Stored!.OperationId);
            Assert.True(SeenOperation is null || SeenOperation == authority.OperationId);
            SeenOperation = authority.OperationId;
            Attempts++;
            if (Unknown) return Task.FromResult(new OrderPromotionReserveResult(OrderPromotionReserveOutcome.UnknownOutcome));
            if (Reject) return Task.FromResult(new OrderPromotionReserveResult(OrderPromotionReserveOutcome.Rejected,
                new(authority.OperationId, authority.ClaimId, null, null, null, null, RejectionCode)));
            return Task.FromResult(new OrderPromotionReserveResult(OrderPromotionReserveOutcome.Reserved,
                new(WrongReceipt ? Guid.NewGuid() : authority.OperationId, authority.ClaimId, authority.CheckoutId, 1,
                    authority.Material.ValidUntil, evt, null)));
        }
    }

    private sealed class Fixture
    {
        internal readonly Guid Actor = Guid.NewGuid();
        internal readonly Guid Customer = Guid.NewGuid();
        internal readonly Store Store = new();
        internal readonly Gateway Gateway;
        internal readonly OrderPromotionReserveCoordinator Coordinator;
        internal readonly AcceptOrderPromotionIntent Input;

        internal OrderPromotionReserveCoordinator Build(int storeCount = 1, int ownerCount = 1, int gatewayCount = 1)
        {
            var context = new CommerceContext(new(ToobaEdition.Marketplace, "test-deployment"), null,
                new ConnectionReference("fixture-db"), "test");
            return new(Enumerable.Repeat<IAcceptedPromotionIntentStore>(Store, storeCount),
                Enumerable.Repeat<IOrderPromotionReserveIntentReader>(Store, ownerCount),
                Enumerable.Repeat<IOrderPromotionReserveGateway>(Gateway, gatewayCount), new User(Actor), new Commerce(context),
                new Tooba.BuildingBlocks.FixedClock(Now), NullLogger<OrderPromotionReserveCoordinator>.Instance);
        }

        internal Fixture()
        {
            Gateway = new(Store, Actor, Customer);
            Coordinator = Build();
            Input = new(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                4, 1, new string('a', 64), 3, new(1, new("test-deployment", "Marketplace", null, Guid.NewGuid(), "IR"),
                    new string('b', 64), new string('c', 64), 1, "IRR", 0, Now.AddMinutes(-1), Now.AddMinutes(2),
                    "test-acceptance", new(new("IRR", Guid.NewGuid()), 4, [])));
        }
    }

    [Fact]
    public async Task Independent_pending_before_reserve_and_exact_durable_replay_without_repricing()
    {
        var f = new Fixture();
        Assert.Equal(OrderPromotionReserveOutcome.Accepted, (await f.Coordinator.AcceptAsync(f.Input, default)).Outcome);
        Assert.Equal(0, f.Gateway.Attempts);
        var first = await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default);
        Assert.Equal(OrderPromotionReserveOutcome.Reserved, first.Outcome);
        Assert.NotNull(first.Receipt);
        Assert.Equal("Reserved", f.Store.Stored!.Status);
        Assert.Equal(first, await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default));
        Assert.Equal(first, await f.Coordinator.AcceptAsync(f.Input, default));
        Assert.Equal(1, f.Gateway.Attempts);
        Assert.Equal(1, f.Gateway.Verifications);
        Assert.Equal(3, f.Store.Writes);
        Assert.Equal(OrderPromotionReserveOutcome.Unavailable, (await f.Coordinator.AcceptAsync(
            f.Input with { CartVersion = f.Input.CartVersion + 1 }, default)).Outcome);
    }

    [Fact]
    public async Task Caller_mutation_during_verify_does_not_change_the_frozen_persisted_intent()
    {
        var f = new Fixture();
        var gifts = new List<OrderPromotionGiftChoice>
        {
            new(Guid.NewGuid(), Guid.NewGuid(), new string('e', 64), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())
        };
        var original = gifts[0];
        var input = f.Input with { Material = f.Input.Material with
            { Selections = f.Input.Material.Selections with { Gifts = gifts } } };
        f.Gateway.DuringVerify = captured =>
        {
            gifts.Clear();
            Assert.Equal(original, Assert.Single(captured.Material.Selections.Gifts));
        };
        Assert.Equal(OrderPromotionReserveOutcome.Accepted, (await f.Coordinator.AcceptAsync(input, default)).Outcome);
        Assert.Equal(original, Assert.Single(AcceptedPromotionIntentMaterialCodec.Decode(f.Store.Stored)!.Selections.Gifts));
    }

    [Fact]
    public async Task Drift_in_exact_owner_material_retains_pending_without_dispatch()
    {
        var f = new Fixture();
        await f.Coordinator.AcceptAsync(f.Input, default);
        Func<OrderPromotionReserveAuthority, OrderPromotionReserveAuthority>[] changes =
        [
            a => a with { CartVersion = a.CartVersion + 1 },
            a => a with { IntentSchemaVersion = a.IntentSchemaVersion + 1 },
            a => a with { PolicyVersion = a.PolicyVersion + 1 },
            a => a with { AcceptedPlanFingerprint = new string('d', 64) },
            a => a with { Material = a.Material with { Generation = a.Material.Generation + 1 } },
            a => a with { Material = a.Material with { AcceptanceReference = "test-other" } },
            a => a with { Material = a.Material with { Version = 2, Selections = a.Material.Selections with
                { ProtectedCouponReference = Guid.NewGuid() } } }
        ];
        foreach (var change in changes)
        {
            f.Store.ChangeAuthority = change;
            Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome,
                (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
            Assert.Equal("ReservePending", f.Store.Stored!.Status);
            Assert.Equal(0, f.Gateway.Attempts);
        }
        f.Store.ChangeAuthority = null;
        Assert.Equal(OrderPromotionReserveOutcome.Reserved, (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal(1, f.Gateway.Attempts);
        Assert.Equal(f.Input.Key.OperationId, f.Gateway.SeenOperation);
    }

    [Fact]
    public async Task Unknown_or_wrong_receipt_never_becomes_rejected_or_compensated()
    {
        var f = new Fixture();
        await f.Coordinator.AcceptAsync(f.Input, default);
        f.Gateway.Unknown = true;
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome, (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal("ReservePending", f.Store.Stored!.Status);
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome, (await f.Coordinator.MarkKnownOrderFailureAsync(
            f.Input.Key, "test-failure", default)).Outcome);
        f.Gateway.Unknown = false;
        f.Gateway.WrongReceipt = true;
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome, (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal("ReservePending", f.Store.Stored.Status);
        f.Gateway.WrongReceipt = false;
        Assert.Equal(OrderPromotionReserveOutcome.Reserved, (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal(f.Input.Key.OperationId, f.Gateway.SeenOperation);
        Assert.Equal(3, f.Gateway.Attempts);
        Assert.Equal(OrderPromotionReserveOutcome.CompensationPending, (await f.Coordinator.MarkKnownOrderFailureAsync(
            f.Input.Key, "test-order-failure", default)).Outcome);
    }

    [Fact]
    public async Task Known_promotion_result_but_failed_Order_write_requires_same_operation_recovery()
    {
        var f = new Fixture();
        await f.Coordinator.AcceptAsync(f.Input, default);
        f.Store.LoseNextTransition = true;
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome, (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal("ReservePending", f.Store.Stored!.Status);
        Assert.Equal(OrderPromotionReserveOutcome.Reserved, (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal(2, f.Gateway.Attempts);
        Assert.Equal(1, f.Gateway.Verifications);
    }

    [Theory]
    [InlineData(PromotionErrorCodes.CheckoutV2UnknownOutcome)]
    [InlineData(PromotionErrorCodes.CheckoutV2Retryable)]
    [InlineData(PromotionErrorCodes.CheckoutV2Unavailable)]
    [InlineData("promotion.test.unclassified")]
    public async Task Nonfinal_rejection_receipt_cannot_end_a_pending_intent(string code)
    {
        var f = new Fixture();
        Assert.Equal(OrderPromotionReserveOutcome.Accepted, (await f.Coordinator.AcceptAsync(f.Input, default)).Outcome);
        f.Gateway.Reject = true;
        f.Gateway.RejectionCode = code;
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome,
            (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal("ReservePending", f.Store.Stored!.Status);
        f.Gateway.Reject = false;
        Assert.Equal(OrderPromotionReserveOutcome.Reserved,
            (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
    }

    [Fact]
    public async Task Durable_rejection_is_terminal_and_never_released()
    {
        var f = new Fixture();
        await f.Coordinator.AcceptAsync(f.Input, default);
        f.Gateway.Reject = true;
        var rejected = await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default);
        Assert.Equal(OrderPromotionReserveOutcome.Rejected, rejected.Outcome);
        Assert.Equal("Rejected", f.Store.Stored!.Status);
        Assert.Equal(rejected, await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default));
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome, (await f.Coordinator.MarkKnownOrderFailureAsync(
            f.Input.Key, "test-failure", default)).Outcome);
        Assert.Equal(1, f.Gateway.Attempts);
    }

    [Fact]
    public async Task Unverified_or_ambient_acceptance_does_not_write_or_call_reserve()
    {
        var f = new Fixture();
        f.Gateway.Deny = true;
        Assert.Equal(OrderPromotionReserveOutcome.Unavailable, (await f.Coordinator.AcceptAsync(f.Input, default)).Outcome);
        Assert.Equal(0, f.Store.Writes);
        using var ambient = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled);
        f.Gateway.Deny = false;
        var reads = f.Store.Reads;
        Assert.Equal(OrderPromotionReserveOutcome.Unavailable, (await f.Coordinator.AcceptAsync(f.Input, default)).Outcome);
        Assert.Equal(OrderPromotionReserveOutcome.Unavailable, (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal(reads, f.Store.Reads);
        Assert.Equal(1, f.Gateway.Verifications);
        Assert.Equal(0, f.Gateway.Attempts);
    }

    [Fact]
    public async Task Missing_or_duplicate_providers_cannot_dispatch_but_exact_durable_receipt_can_replay()
    {
        var f = new Fixture();
        Assert.Equal(OrderPromotionReserveOutcome.Unavailable,
            (await f.Build(ownerCount: 2).AcceptAsync(f.Input, default)).Outcome);
        Assert.Equal(OrderPromotionReserveOutcome.Unavailable,
            (await f.Build(storeCount: 2).AcceptAsync(f.Input, default)).Outcome);
        Assert.Equal(0, f.Gateway.Verifications);
        Assert.Equal(0, f.Store.Writes);
        Assert.Equal(OrderPromotionReserveOutcome.Accepted, (await f.Coordinator.AcceptAsync(f.Input, default)).Outcome);
        Assert.Equal(OrderPromotionReserveOutcome.Unavailable,
            (await f.Build(gatewayCount: 2).ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal("Accepted", f.Store.Stored!.Status);
        Assert.Equal(1, f.Store.Writes);
        f.Gateway.Unknown = true;
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome,
            (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal("ReservePending", f.Store.Stored.Status);
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome,
            (await f.Build(gatewayCount: 0).ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal(1, f.Gateway.Attempts);
        f.Gateway.Unknown = false;
        var result = await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default);
        Assert.Equal(OrderPromotionReserveOutcome.Reserved, result.Outcome);
        Assert.Equal(result, await f.Build(ownerCount: 0, gatewayCount: 0).ReserveAcceptedAsync(f.Input.Key, default));
        Assert.Equal(2, f.Gateway.Attempts);
    }

    [Fact]
    public async Task Changed_immutable_primary_reread_after_pending_never_dispatches()
    {
        var f = new Fixture();
        Assert.Equal(OrderPromotionReserveOutcome.Accepted, (await f.Coordinator.AcceptAsync(f.Input, default)).Outcome);
        f.Store.ChangeRead = x =>
        {
            if (x.Status != "ReservePending") return x;
            var altered = AcceptedPromotionIntent.Create(x.IntentId, x.OperationId, x.ClaimId, x.CheckoutId, x.CartId,
                x.CartVersion + 1, x.IntentSchemaVersion, x.CustomerId, x.ActorUserId, x.StoreId, x.CommerceScope,
                x.AcceptedPlanFingerprint, x.PolicyVersion, x.AcceptedSelectionsJson, x.AcceptedAt);
            altered.MarkReservePending(x.UpdatedAt);
            return altered;
        };
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome,
            (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
        Assert.Equal("ReservePending", f.Store.Stored!.Status);
        Assert.Equal(0, f.Gateway.Attempts);
        f.Store.ChangeRead = null;
        Assert.Equal(OrderPromotionReserveOutcome.Reserved,
            (await f.Coordinator.ReserveAcceptedAsync(f.Input.Key, default)).Outcome);
    }
}
