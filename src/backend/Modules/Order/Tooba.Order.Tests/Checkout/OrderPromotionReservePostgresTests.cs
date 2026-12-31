using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Domain.Aggregates;
using Tooba.Order.Domain.Enums;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Order.Infrastructure.Events;
using Tooba.Order.Infrastructure.Messaging;
using Tooba.Persistence;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

[Collection("OrderV09Postgres")]
public sealed class OrderPromotionReservePostgresTests(OrderV09PostgresFixture fixture)
{
    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;
    private sealed record User(Guid? UserId) : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated => UserId.HasValue;
    }
    private sealed record Resolver(ConnectionReference Route, string Connection) : IDatabaseConnectionResolver
    {
        public string Resolve(ConnectionReference reference) => reference == Route ? Connection
            : throw new InvalidOperationException("TEST-ONLY: foreign connection route.");
    }

    private sealed class Scenario
    {
        internal readonly DateTimeOffset Now;
        internal readonly bool Marketplace;
        internal readonly Guid Customer = Guid.NewGuid();
        internal readonly User Actor = new(Guid.NewGuid());
        internal readonly Commerce CommerceAccessor;
        internal readonly Store StoreAccessor;
        internal readonly Resolver Database;
        internal readonly AcceptOrderPromotionIntent Input;
        internal readonly OrderPromotionReserveReceipt Receipt;

        internal Scenario(OrderV09PostgresFixture fixture, bool marketplace)
        {
            Marketplace = marketplace;
            var utc = DateTimeOffset.UtcNow;
            Now = new(utc.UtcTicks - utc.UtcTicks % 10, TimeSpan.Zero);
            var route = new ConnectionReference(marketplace ? "order-v09-marketplace" : "order-v09-single");
            var edition = marketplace ? ToobaEdition.Marketplace : ToobaEdition.SingleStore;
            TenantContext? tenant = marketplace ? null : new(new TenantId("order-v09-tenant"), TenantStatus.Active,
                route, null, null, null, "v09.invalid", null);
            var context = new CommerceContext(new(edition, "order-v09-test-only"), tenant, route, "test");
            CommerceAccessor = new(context);
            var scope = new OrderPromotionIntentScope(context.Edition.DeploymentId, edition.ToString(),
                tenant?.TenantId.Value, Guid.NewGuid(), "IR");
            StoreAccessor = new(new StoreCommerceContext("IR", "IRR", "Marketplace")
                { MerchandisingStoreId = scope.StoreId, AllowedMarkets = ["IR"] });
            Database = new(route, fixture.Connection(marketplace));
            Input = new(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                4, 1, new string('a', 64), 3, new(1, scope, new string('b', 64), new string('c', 64), 1,
                    "IRR", 0, Now.AddMinutes(-1), Now.AddMinutes(5), "TEST-ONLY-V09-ACCEPTANCE",
                    new(new("IRR", Guid.NewGuid()), 4, [])));
            Receipt = new(Input.Key.OperationId, Input.Key.ClaimId, Input.Key.CheckoutId, 1,
                Input.Material.ValidUntil, Guid.NewGuid(), null);
        }

        internal AcceptedPromotionIntent Accepted()
        {
            var k = Input.Key; var m = Input.Material;
            return AcceptedPromotionIntent.Create(k.IntentId, k.OperationId, k.ClaimId, k.CheckoutId, k.CartId,
                Input.CartVersion, Input.IntentSchemaVersion, Customer, Actor.UserId!.Value, m.Scope.StoreId,
                AcceptedPromotionIntentMaterialCodec.ScopeIdentity(m.Scope)!, Input.AcceptedPlanFingerprint,
                Input.PolicyVersion, AcceptedPromotionIntentMaterialCodec.Encode(m)!, Now);
        }

        internal AcceptedPromotionIntentStore StoreFor(OrderDbContext db, Commerce? commerce = null,
            User? actor = null, Store? store = null, Resolver? database = null) =>
            new(db, commerce ?? CommerceAccessor, actor ?? Actor, database ?? Database, store ?? StoreAccessor);

        internal OrderPromotionReserveIntentReader Reader(OrderDbContext db, DateTimeOffset? now = null,
            Commerce? commerce = null, User? actor = null, Store? store = null, Resolver? database = null) =>
            new(db, commerce ?? CommerceAccessor, actor ?? Actor, new Tooba.BuildingBlocks.FixedClock(now ?? Now),
                database ?? Database, store ?? StoreAccessor);

        internal OrderPromotionReserveCoordinator Coordinator(OrderDbContext db, IOrderPromotionReserveGateway gateway) =>
            new([StoreFor(db)], [Reader(db)], [gateway], Actor, CommerceAccessor, new Tooba.BuildingBlocks.FixedClock(Now),
                NullLogger<OrderPromotionReserveCoordinator>.Instance);
    }

    private void RequireContainer() =>
        Skip.If(!fixture.Enabled, "V09 requires explicit disposable Testcontainers opt-in (TOOBA_S14_V09_CONTAINER=CONFIRMED).");

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Real_order_primary_scoped_insert_and_compare_and_set_allow_only_one_exact_transition(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(fixture, marketplace);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        await using var a = fixture.CreateContext(marketplace);
        await using var b = fixture.CreateContext(marketplace);
        var storeA = f.StoreFor(a);
        var storeB = f.StoreFor(b);
        var insert = await Task.WhenAll(storeA.TryInsertAcceptedAsync(f.Accepted(), token),
            storeB.TryInsertAcceptedAsync(f.Accepted(), token));
        Assert.Single(insert.Where(x => x));
        var key = f.Input.Key;
        Assert.Null(await f.Reader(a).ReadAsync(key, token)); // not yet owner-authorized to reserve
        var rowA = await storeA.ReadOwnedAsync(key, f.Actor.UserId!.Value, token);
        var rowB = await storeB.ReadOwnedAsync(key, f.Actor.UserId.Value, token);
        Assert.NotNull(rowA);
        Assert.NotNull(rowB);
        Assert.Equal(rowA!.UpdatedAt, rowB!.UpdatedAt);
        Assert.Equal("Accepted", rowA.Status);
        rowA.MarkReservePending(f.Now.AddSeconds(1));
        rowB.MarkReservePending(f.Now.AddSeconds(1));
        var pending = await Task.WhenAll(storeA.TryTransitionAsync(rowA, "Accepted", f.Now, token),
            storeB.TryTransitionAsync(rowB, "Accepted", f.Now, token));
        Assert.Single(pending.Where(x => x));
        var authority = await f.Reader(a, f.Now.AddSeconds(2)).ReadAsync(key, token);
        Assert.NotNull(authority);
        Assert.False(authority!.ReplayOnly);
        Assert.Equal(f.Customer, authority.CustomerId);
        Assert.Equal(key.OperationId, authority.OperationId);
        var expired = await f.Reader(a, f.Input.Material.ValidUntil).ReadAsync(key, token);
        Assert.True(expired!.ReplayOnly);
        var recoveryKey = new OrderPromotionClaimRecoveryLookup(key.CheckoutId, key.CartId, key.ClaimId, null);
        var operationKey = recoveryKey with { ClaimId = null, ReserveOperationId = key.OperationId };
        foreach (var readKey in new[] { recoveryKey, operationKey })
        {
            var recovered = await f.Reader(a, f.Input.Material.ValidUntil).ReadRecoveryAsync(readKey, token);
            Assert.NotNull(recovered);
            Assert.True(recovered!.ReplayOnly);
            Assert.Equal(key.ClaimId, recovered.ClaimId);
            Assert.Equal(key.OperationId, recovered.OperationId);
        }
        Assert.Null(await f.Reader(a).ReadRecoveryAsync(recoveryKey with { CartId = Guid.NewGuid() }, token));
        Assert.Null(await f.Reader(a).ReadRecoveryAsync(recoveryKey with { ReserveOperationId = key.OperationId }, token));

        // Even with the exact operation and a known buyer, wrong actor/store/market/
        // tenant/connection or a different identity must not authorize or mutate the row.
        var actor = new User(Guid.NewGuid());
        var wrongStore = new Store(new StoreCommerceContext("IR", "IRR", "Marketplace")
            { MerchandisingStoreId = Guid.NewGuid(), AllowedMarkets = ["IR"] });
        var wrongMarket = new Store(new StoreCommerceContext("US", "IRR", "Marketplace")
            { MerchandisingStoreId = f.Input.Material.Scope.StoreId, AllowedMarkets = ["US"] });
        var wrongConnection = f.Database with { Connection = fixture.Connection(!marketplace) };
        Assert.Null(await f.Reader(a, actor: actor).ReadAsync(key, token));
        Assert.Null(await f.Reader(a, actor: actor).ReadRecoveryAsync(recoveryKey, token));
        Assert.Null(await f.Reader(a, store: wrongStore).ReadRecoveryAsync(operationKey, token));
        Assert.Null(await f.Reader(a, store: wrongMarket).ReadRecoveryAsync(recoveryKey, token));
        Assert.Null(await f.Reader(a, store: wrongStore).ReadAsync(key, token));
        Assert.Null(await f.Reader(a, store: wrongMarket).ReadAsync(key, token));
        Assert.Null(await f.Reader(a, database: wrongConnection).ReadAsync(key, token));
        Assert.Null(await f.Reader(a).ReadAsync(key with { ClaimId = Guid.NewGuid() }, token));
        var context = f.CommerceAccessor.Current!;
        var badCommerce = new Commerce(marketplace ? context with { Edition = context.Edition with { DeploymentId = "foreign" } }
            : context with { Tenant = context.Tenant! with { TenantId = new("foreign-tenant") } });
        Assert.Null(await f.Reader(a, commerce: badCommerce).ReadAsync(key, token));

        var malformed = (await storeA.ReadOwnedAsync(key, f.Actor.UserId.Value, token))!;
        var malformedAt = malformed.UpdatedAt;
        var nonfinal = new OrderPromotionReserveReceipt(key.OperationId, key.ClaimId, null, null, null, null,
            PromotionErrorCodes.CheckoutV2UnknownOutcome);
        malformed.RecordRejectedReceipt(OrderPromotionReserveReceiptCodec.Encode(nonfinal), nonfinal.RejectionCode!,
            f.Now.AddSeconds(2));
        Assert.False(await storeA.TryTransitionAsync(malformed, "ReservePending", malformedAt, token));
        Assert.Equal("ReservePending", (await storeA.ReadOwnedAsync(key, f.Actor.UserId.Value, token))!.Status);

        var nextA = (await storeA.ReadOwnedAsync(key, f.Actor.UserId.Value, token))!;
        var nextB = (await storeB.ReadOwnedAsync(key, f.Actor.UserId.Value, token))!;
        var old = nextA.UpdatedAt;
        var json = OrderPromotionReserveReceiptCodec.Encode(f.Receipt);
        nextA.RecordReservedReceipt(json, f.Now.AddSeconds(2));
        nextB.RecordReservedReceipt(json, f.Now.AddSeconds(2));
        Assert.False(await f.StoreFor(a, store: wrongStore).TryTransitionAsync(nextA, "ReservePending", old, token));
        Assert.False(await f.StoreFor(a, actor: actor).TryTransitionAsync(nextA, "ReservePending", old, token));
        Assert.False(await f.StoreFor(a, commerce: badCommerce).TryTransitionAsync(nextA, "ReservePending", old, token));
        var terminal = await Task.WhenAll(storeA.TryTransitionAsync(nextA, "ReservePending", old, token),
            storeB.TryTransitionAsync(nextB, "ReservePending", old, token));
        Assert.Single(terminal.Where(x => x));
        await using var read = fixture.CreateContext(marketplace);
        var final = await f.StoreFor(read).ReadOwnedAsync(key, f.Actor.UserId.Value, token);
        Assert.Equal("Reserved", final!.Status);
        Assert.Equal(f.Receipt, OrderPromotionReserveReceiptCodec.Decode(final, f.Input.Material));
        Assert.True((await f.Reader(read).ReadAsync(key, token))!.ReplayOnly);
        Assert.Equal(1, await read.AcceptedPromotionIntents.CountAsync(x => x.OperationId == key.OperationId, token));
        // Direct negative probe bypasses the domain object but cannot bypass the DB immutability rule.
        var immutable = await Assert.ThrowsAnyAsync<Exception>(() => read.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "order".accepted_promotion_intents SET cart_version=cart_version+1 WHERE operation_id={key.OperationId}
            """, token));
        Assert.Equal(PostgresErrorCodes.CheckViolation, (immutable as PostgresException ?? immutable.InnerException as PostgresException)?.SqlState);
    }

    private sealed class LoseReservedWrite : DbCommandInterceptor
    {
        internal int Hits { get; private set; }
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE \"order\".accepted_promotion_intents", StringComparison.Ordinal)
                && command.Parameters.Cast<DbParameter>().Any(x => x.Value is "Reserved"))
            {
                Hits++;
                throw new NpgsqlException("TEST-ONLY-V09: Order receipt persistence interrupted.");
            }
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    // A bounded test-only Promotion gateway. The real Order coordinator/store/primary
    // reader are used; the gateway asserts durable pending on an independent connection.
    private sealed class Gateway(OrderV09PostgresFixture fixture, Scenario f) : IOrderPromotionReserveGateway
    {
        internal int Verifications;
        internal int Reserves;
        public Task<OrderVerifiedPromotionPlan?> VerifyAcceptedAsync(AcceptOrderPromotionIntent input, CancellationToken token)
        {
            Verifications++;
            return Task.FromResult<OrderVerifiedPromotionPlan?>(new(input.Key, input.CartVersion, input.IntentSchemaVersion,
                f.Actor.UserId!.Value, f.Customer, input.AcceptedPlanFingerprint, input.PolicyVersion, input.Material));
        }

        public async Task<OrderPromotionReserveResult> ReserveAsync(OrderPromotionReserveAuthority authority, CancellationToken token)
        {
            Reserves++;
            Assert.Null(System.Transactions.Transaction.Current);
            Assert.Equal(f.Input.Key.OperationId, authority.OperationId);
            Assert.Equal(f.Input.Key.ClaimId, authority.ClaimId);
            await using var db = fixture.CreateContext(f.Marketplace);
            var actual = await f.Reader(db).ReadAsync(f.Input.Key, token);
            Assert.NotNull(actual);
            Assert.False(actual!.ReplayOnly);
            Assert.Equal(authority.OperationId, actual.OperationId);
            Assert.Equal("ReservePending", (await f.StoreFor(db).ReadOwnedAsync(f.Input.Key, f.Actor.UserId!.Value, token))!.Status);
            return new(OrderPromotionReserveOutcome.Reserved, f.Receipt);
        }
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Actual_order_coordinator_recovers_same_pending_operation_after_failed_receipt_write(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(fixture, marketplace);
        var gateway = new Gateway(fixture, f);
        var fault = new LoseReservedWrite();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        await using (var db = fixture.CreateContext(marketplace, fault))
        {
            var coordinator = f.Coordinator(db, gateway);
            Assert.Equal(OrderPromotionReserveOutcome.Accepted, (await coordinator.AcceptAsync(f.Input, token)).Outcome);
            Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome,
                (await coordinator.ReserveAcceptedAsync(f.Input.Key, token)).Outcome);
            Assert.Equal(1, fault.Hits);
        }
        await using (var db = fixture.CreateContext(marketplace))
        {
            var pending = await f.StoreFor(db).ReadOwnedAsync(f.Input.Key, f.Actor.UserId!.Value, token);
            Assert.Equal("ReservePending", pending!.Status);
            Assert.Null(pending.PromotionReserveReceiptJson);
            var coordinator = f.Coordinator(db, gateway);
            var result = await coordinator.ReserveAcceptedAsync(f.Input.Key, token);
            Assert.Equal(OrderPromotionReserveOutcome.Reserved, result.Outcome);
            Assert.Equal(f.Receipt, result.Receipt);
            Assert.Equal(result, await coordinator.ReserveAcceptedAsync(f.Input.Key, token));
            Assert.Equal(result, await coordinator.AcceptAsync(f.Input, token));
            Assert.Equal(2, gateway.Reserves);
            Assert.Equal(1, gateway.Verifications);
            Assert.Equal(OrderPromotionReserveOutcome.CompensationPending,
                (await coordinator.MarkKnownOrderFailureAsync(f.Input.Key, "TEST-ONLY-ORDER-FAILED", token)).Outcome);
        }
        await using var fresh = fixture.CreateContext(marketplace);
        var record = await f.StoreFor(fresh).ReadOwnedAsync(f.Input.Key, f.Actor.UserId!.Value, token);
        Assert.Equal("CompensationPending", record!.Status);
        Assert.NotNull(record.PromotionReserveReceiptJson);
        Assert.True((await f.Reader(fresh).ReadAsync(f.Input.Key, token))!.ReplayOnly);
        // This records only the recovery obligation. No release or S14-09 execution.
        Assert.Equal(1, await fresh.AcceptedPromotionIntents.CountAsync(x => x.OperationId == f.Input.Key.OperationId, token));
    }

    private sealed record ExpiryWorker(OrderPromotionExpiryWorkerProof Proof) : IOrderPromotionExpiryWorkerAuthority
    {
        public OrderPromotionExpiryWorkerProof? Read(OrderPromotionTerminalLookup key) => key == Proof.Lookup ? Proof : null;
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Expiry_barrier_requires_original_expired_receipt_and_is_durable_and_monotone(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(fixture, marketplace);
        var k = f.Input.Key;
        var material = f.Input.Material with { ValidFrom = f.Now.AddMinutes(-5), ValidUntil = f.Now.AddMinutes(-1) };
        var acceptance = AcceptedPromotionIntent.Create(k.IntentId, k.OperationId, k.ClaimId, k.CheckoutId,
            k.CartId, f.Input.CartVersion, f.Input.IntentSchemaVersion, f.Customer, f.Actor.UserId!.Value,
            material.Scope.StoreId, AcceptedPromotionIntentMaterialCodec.ScopeIdentity(material.Scope)!,
            f.Input.AcceptedPlanFingerprint, f.Input.PolicyVersion, AcceptedPromotionIntentMaterialCodec.Encode(material)!,
            material.ValidFrom);
        acceptance.MarkReservePending(material.ValidFrom);
        acceptance.RecordReservedReceipt(OrderPromotionReserveReceiptCodec.Encode(f.Receipt with { ExpiresAt = material.ValidUntil }),
            material.ValidFrom);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = deadline.Token;
        await using (var db = fixture.CreateContext(marketplace))
        {
            db.AcceptedPromotionIntents.Add(acceptance);
            await db.SaveChangesAsync(ct);
        }
        var lookup = new OrderPromotionTerminalLookup(Guid.NewGuid(), k.CheckoutId, k.ClaimId, k.IntentId, k.CartId);
        var proof = new OrderPromotionExpiryWorkerProof(material.Scope, lookup, f.Actor.UserId!.Value, f.Customer,
            material.ValidUntil, 1);
        var options = new DbContextOptionsBuilder<OrderDbContext>();
        Tooba.Persistence.ToobaNpgsql.ConfigureModuleContext(options, fixture.Connection(marketplace), OrderDbContext.Schema, typeof(OrderDbContext));
        var worker = new ExpiryWorker(proof);
        OrderPromotionTerminalAuthorityReader Reader(User actor, params IOrderPromotionExpiryWorkerAuthority[] readers) =>
            new(options.Options, f.Database, f.CommerceAccessor, f.StoreAccessor, actor, new Tooba.BuildingBlocks.FixedClock(f.Now), readers, new());
        Assert.Null(await Reader(new User(null)).ReadAsync(lookup, ct));
        Assert.Null(await Reader(f.Actor, worker).ReadAsync(lookup, ct));
        Assert.Null(await Reader(new User(null), worker, worker).ReadAsync(lookup, ct));
        Assert.Null(await Reader(new User(null), new ExpiryWorker(proof with { ClaimExpiresAt = f.Now })).ReadAsync(lookup, ct));
        var reader = Reader(new User(null), worker);
        var fact = Assert.IsType<OrderPromotionTerminalAuthority>(await reader.ReadAsync(lookup, ct));
        Assert.Equal(OrderPromotionTerminalOperation.Expire, fact.Operation);
        Assert.Equal(material.ValidUntil, fact.ClaimExpiresAt);
        Assert.Equal(fact.ExpiryBarrierReference, (await reader.ReadAsync(lookup, ct))!.ExpiryBarrierReference);
        await using var fresh = fixture.CreateContext(marketplace);
        var persisted = await fresh.AcceptedPromotionIntents.AsNoTracking().SingleAsync(x => x.IntentId == k.IntentId, ct);
        Assert.NotNull(persisted.PromotionLifecycleFencedAt);
        Assert.NotNull(persisted.PromotionExpiryBarrierAt);
        Assert.Null(persisted.PromotionCheckoutCreatedAt);
        await Assert.ThrowsAsync<PostgresException>(async () =>
            await fresh.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "order".accepted_promotion_intents SET promotion_expiry_barrier_at=NULL WHERE intent_id={k.IntentId}
                """, ct));
    }

    private sealed class CancelGateway : IOrderPromotionCancellationGateway
    {
        internal readonly List<OrderPromotionCancellationDecision> Decisions = [];
        internal OrderPromotionReleasedReceipt? Receipt;
        public Task<OrderPromotionReleasedReceipt?> ReleaseAsync(OrderPromotionCancellationDecision decision, CancellationToken token)
        {
            Decisions.Add(decision);
            return Task.FromResult(Receipt);
        }
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Explicit_precheckout_cancellation_persists_veto_before_release_and_recovers_exact_receipt(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(fixture, marketplace);
        var row = f.Accepted();
        row.MarkReservePending(f.Now);
        row.RecordReservedReceipt(OrderPromotionReserveReceiptCodec.Encode(f.Receipt), f.Now);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = deadline.Token;
        await using (var db = fixture.CreateContext(marketplace))
        {
            db.AcceptedPromotionIntents.Add(row);
            await db.SaveChangesAsync(ct);
        }
        var options = new DbContextOptionsBuilder<OrderDbContext>();
        Tooba.Persistence.ToobaNpgsql.ConfigureModuleContext(options, fixture.Connection(marketplace), OrderDbContext.Schema, typeof(OrderDbContext));
        OrderPromotionCancellationStore StoreFor(User actor) => new(options.Options, f.Database, f.CommerceAccessor, f.StoreAccessor, actor);
        OrderPromotionTerminalAuthorityReader Reader(User actor) =>
            new(options.Options, f.Database, f.CommerceAccessor, f.StoreAccessor, actor, new Tooba.BuildingBlocks.FixedClock(f.Now), [], new());
        var key = f.Input.Key;
        Assert.Null(await StoreFor(new User(Guid.NewGuid())).BeginAsync(key, ct));
        // Reserve alone never supplies terminal authority.
        Assert.Null(await Reader(f.Actor).ReadAsync(new(key.OperationId, key.CheckoutId, key.ClaimId, key.IntentId, key.CartId), ct));
        var store = StoreFor(f.Actor);
        var gateway = new CancelGateway();
        var coordinator = new OrderPromotionCancellationCoordinator([store], [gateway], f.Actor, f.CommerceAccessor,
            NullLogger<OrderPromotionCancellationCoordinator>.Instance);
        Assert.Equal(OrderPromotionCancellationOutcome.UnknownOutcome, (await coordinator.CancelBeforeCheckoutAsync(key, ct)).Outcome);
        var pending = Assert.Single(gateway.Decisions);
        Assert.NotEqual(key.OperationId, pending.ReleaseOperationId);
        var lookup = new OrderPromotionTerminalLookup(pending.ReleaseOperationId, key.CheckoutId, null, null, key.CartId);
        var fact = Assert.IsType<OrderPromotionTerminalAuthority>(await Reader(f.Actor).ReadAsync(lookup, ct));
        Assert.Equal(OrderPromotionTerminalOperation.Release, fact.Operation);
        Assert.Equal(OrderPromotionTerminalReason.CheckoutCancelled, fact.Reason);
        Assert.Equal(pending.CancellationEventId, fact.OrderEventId);
        Assert.Null(fact.OrderId);
        Assert.False(fact.ReplayOnly);
        Assert.Null(await Reader(new User(Guid.NewGuid())).ReadAsync(lookup, ct));
        Assert.Null(await Reader(f.Actor).ReadAsync(lookup with { CartId = Guid.NewGuid() }, ct));
        Assert.Null(await StoreFor(new User(null)).BeginAsync(key, ct));
        Assert.Equal(pending, await store.BeginAsync(key, ct));

        var exact = new OrderPromotionReleasedReceipt(pending.ReleaseOperationId, key.ClaimId, key.CheckoutId, 2,
            pending.ClaimExpiresAt, Guid.NewGuid());
        gateway.Receipt = exact with { OperationId = Guid.NewGuid() };
        Assert.Equal(OrderPromotionCancellationOutcome.UnknownOutcome, (await coordinator.CancelBeforeCheckoutAsync(key, ct)).Outcome);
        Assert.Null(await store.CompleteAsync(pending, exact with { ClaimVersion = 1 }, ct));
        gateway.Receipt = exact;
        var released = await coordinator.CancelBeforeCheckoutAsync(key, ct);
        Assert.Equal(OrderPromotionCancellationOutcome.Released, released.Outcome);
        Assert.Equal(exact, released.Receipt);
        Assert.All(gateway.Decisions, d => Assert.Equal(pending, d));
        Assert.Equal(released, await coordinator.CancelBeforeCheckoutAsync(key, ct));
        Assert.Equal(3, gateway.Decisions.Count); // durable Order replay does not redispatch
        Assert.True((await Reader(f.Actor).ReadAsync(lookup, ct))!.ReplayOnly);
        await using var fresh = fixture.CreateContext(marketplace);
        var persisted = await fresh.AcceptedPromotionIntents.AsNoTracking().SingleAsync(x => x.IntentId == key.IntentId, ct);
        Assert.Equal("Released", persisted.Status);
        Assert.Equal(pending.CancellationEventId, persisted.PromotionCancelEventId);
        Assert.NotNull(persisted.PromotionReleaseReceiptJson);
        Assert.Null(persisted.PromotionCheckoutCreatedAt);
        await Assert.ThrowsAsync<PostgresException>(async () =>
            await fresh.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "order".accepted_promotion_intents SET promotion_cancelled_at=NULL WHERE intent_id={key.IntentId}
                """, ct));
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Postcheckout_release_serializes_real_seller_cancellation_decision_and_outbox(bool marketplace)
    {
        RequireContainer();
        var f = new Scenario(fixture, marketplace);
        var key = f.Input.Key;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = deadline.Token;
        var row = f.Accepted();
        row.MarkReservePending(f.Now);
        row.RecordReservedReceipt(OrderPromotionReserveReceiptCodec.Encode(f.Receipt), f.Now);
        SellerOrder Seller()
        {
            var id = Guid.NewGuid(); var seller = Guid.NewGuid();
            var line = OrderLine.FromCheckout(id, Guid.NewGuid(), Guid.NewGuid(), seller, 1m, 100m,
                "IRR", true, Guid.NewGuid(), null, "exempt", 0m, 0m, 100m, null);
            return SellerOrder.Open(key.CheckoutId, seller, id.ToString("N"), OrderMode.OnlinePurchase,
                "IRR", [line], moneyDecimalPlaces: 0);
        }
        var first = Seller(); var second = Seller();
        var sellerIds = new[] { first.SellerOrderId, second.SellerOrderId };
        await using (var db = fixture.CreateContext(marketplace))
        {
            db.AcceptedPromotionIntents.Add(row);
            await db.SaveChangesAsync(ct);
            db.Checkouts.Add(CheckoutGroup.Submit(key.CheckoutId, key.IntentId.ToString("N"), key.CartId,
                OrderMode.OnlinePurchase, f.Customer, f.Actor.UserId!.Value, "IR", "IRR",
                marketplace ? SalesChannel.Marketplace : SalesChannel.Direct, [first, second], f.Now));
            await db.SaveChangesAsync(ct);
        }
        OrderPromotionPostCheckoutFact decision;
        var serializer = new JsonIntegrationEventSerializer([new OrderOutboxRegistration()]);
        await using (var db = fixture.CreateContext(marketplace))
        {
            var recorder = new OrderPromotionPostCheckoutRecorder(db, f.Database, f.CommerceAccessor, f.StoreAccessor, serializer);
            Assert.Null(await recorder.RecordAsync(key, OrderPromotionTerminalOperation.Release,
                OrderPromotionTerminalReason.CheckoutCancelled, null, f.Input.AcceptedPlanFingerprint, sellerIds, ct));
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
            Assert.Null(await recorder.RecordAsync(key, OrderPromotionTerminalOperation.Release,
                OrderPromotionTerminalReason.CheckoutCancelled, null, f.Input.AcceptedPlanFingerprint, sellerIds, ct));
            var sellers = await db.SellerOrders.Where(x => x.CheckoutId == key.CheckoutId).ToArrayAsync(ct);
            foreach (var seller in sellers) seller.Cancel();
            await db.SaveChangesAsync(ct);
            Assert.Null(await recorder.RecordAsync(key, OrderPromotionTerminalOperation.Release,
                OrderPromotionTerminalReason.CheckoutCancelled, null, f.Input.AcceptedPlanFingerprint, [sellerIds[0]], ct));
            decision = Assert.IsType<OrderPromotionPostCheckoutFact>(await recorder.RecordAsync(key,
                OrderPromotionTerminalOperation.Release, OrderPromotionTerminalReason.CheckoutCancelled, null,
                f.Input.AcceptedPlanFingerprint, sellerIds, ct));
            Assert.Equal(decision, await recorder.RecordAsync(key, OrderPromotionTerminalOperation.Release,
                OrderPromotionTerminalReason.CheckoutCancelled, null, f.Input.AcceptedPlanFingerprint, sellerIds.Reverse().ToArray(), ct));
            Assert.Null(await recorder.RecordAsync(key, OrderPromotionTerminalOperation.Commit,
                OrderPromotionTerminalReason.Unspecified, sellerIds[0], f.Input.AcceptedPlanFingerprint, sellerIds, ct));
            await tx.CommitAsync(ct); // deferred constraint proves exact outbox existence
        }
        var options = new DbContextOptionsBuilder<OrderDbContext>();
        ToobaNpgsql.ConfigureModuleContext(options, fixture.Connection(marketplace), OrderDbContext.Schema, typeof(OrderDbContext));
        var lease = new OrderPromotionPostCheckoutDispatchLease();
        OrderPromotionTerminalAuthorityReader Reader(User actor) => new(options.Options, f.Database, f.CommerceAccessor,
            f.StoreAccessor, actor, new Tooba.BuildingBlocks.FixedClock(f.Now), [], lease);
        var lookup = new OrderPromotionTerminalLookup(decision.OperationId, key.CheckoutId, key.ClaimId, key.IntentId, key.CartId);
        var authority = Assert.IsType<OrderPromotionTerminalAuthority>(await Reader(f.Actor).ReadAsync(lookup, ct));
        Assert.Equal(decision.EventId, authority.OrderEventId);
        Assert.Equal(OrderPromotionTerminalOperation.Release, authority.Operation);
        Assert.Null(await Reader(new User(Guid.NewGuid())).ReadAsync(lookup, ct));
        Assert.Null(await Reader(new User(null)).ReadAsync(lookup, ct));
        using (lease.Enter(decision))
        {
            Assert.NotNull(await Reader(new User(null)).ReadAsync(lookup, ct));
            Assert.NotNull(await Reader(new User(null)).ReadAsync(lookup with { ClaimId = null, IntentId = null }, ct));
            Assert.Null(await Reader(new User(null)).ReadAsync(lookup with { ClaimId = Guid.NewGuid() }, ct));
            Assert.Null(await Reader(new User(null)).ReadAsync(lookup with { ClaimId = null, IntentId = null, CartId = Guid.NewGuid() }, ct));
        }
        await using var fresh = fixture.CreateContext(marketplace);
        var evt = await fresh.OutboxMessages.AsNoTracking().SingleAsync(x => x.Id == decision.EventId, ct);
        Assert.Equal(decision.OperationId, Assert.IsType<OrderPromotionPostCheckoutIntegrationEvent>(serializer.Deserialize(evt)).TerminalOperationId);
        await Assert.ThrowsAsync<PostgresException>(async () =>
            await fresh.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "order".seller_orders SET status='PendingPayment' WHERE seller_order_id={sellerIds[0]}
                """, ct));
        Assert.Equal(SellerOrderStatus.Cancelled, await fresh.SellerOrders.AsNoTracking()
            .Where(x => x.SellerOrderId == sellerIds[0]).Select(x => x.Status).SingleAsync(ct));
    }
}
