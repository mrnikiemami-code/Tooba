using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tooba.Order.Contracts.Storefront;
using Microsoft.Extensions.Logging.Abstractions;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionReserveAuthorizationTests
{
    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;
    private sealed record User(Guid? UserId) : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated => true;
    }

    private sealed class ForbiddenAuthorizer : IPromotionClaimAuthorizer
    {
        public Task<PromotionClaimAuthorization> RequireReserveAsync(ReservePromotionClaimRequest request, CancellationToken token) =>
            throw new InvalidOperationException("owner must not be invoked inside an ambient transaction");
        public Task<PromotionClaimAuthorization> RequireCommitAsync(CommitPromotionClaimRequest request, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<PromotionClaimAuthorization> RequireReleaseAsync(ReleasePromotionClaimRequest request, CancellationToken token) =>
            throw new NotSupportedException();
    }

    private sealed class Fixture : IDisposable
    {
        internal static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(1);
        internal readonly CommerceContext Context;
        internal readonly CampaignPolicyScope Scope;
        internal readonly CampaignPlanSubject Subject = new(Guid.NewGuid(), Guid.NewGuid(), null);
        internal readonly ReservePromotionClaimRequest Request = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 7, 1, new string('a', 64), 3,
            new(new("IRR", Guid.NewGuid()), 12, []));
        internal readonly Commerce CommerceContextAccessor;
        internal readonly Store StoreAccessor;
        internal readonly User Actor;
        internal readonly FixedClock Clock = new(Now);
        internal readonly DbContextOptions<PromotionDbContext> Options = new DbContextOptionsBuilder<PromotionDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_fixture").Options;
        internal readonly PromotionDbContext Db;
        internal readonly PromotionReserveReceiptStore Receipts;
        internal readonly PromotionClaimAuthorization Proof;

        internal Fixture()
        {
            var connection = new ConnectionReference("fixture-db");
            Context = new(new(ToobaEdition.Marketplace, "test-deployment"), null, connection, "test");
            Scope = new("test-deployment", ToobaEdition.Marketplace, null, Guid.NewGuid(), "IR");
            CommerceContextAccessor = new(Context);
            StoreAccessor = new(new StoreCommerceContext("IR", "IRR", "Marketplace")
            {
                MerchandisingStoreId = Scope.StoreId,
                AllowedMarkets = ["IR", "US"]
            });
            Actor = new(Subject.ActorUserId);
            Db = new(Options);
            Receipts = new(Db, CommerceContextAccessor, StoreAccessor, Actor, Clock);
            const string principal = "test-only-checkout-owner";
            var digest = CampaignClaimIntentHash.Reserve(Scope, principal, Subject, Request, Budget(), default);
            Proof = new(PromotionClaimOperation.Reserve, Context, Scope.StoreId, Request.OperationId,
                Request.CheckoutId, Request.ClaimId, Request.CartId, Request.OrderIntentId, null, null,
                Subject.ActorUserId, principal, "test-only-authority", Now.AddMinutes(-1), Now.AddMinutes(1),
                new(Subject.CustomerId, digest, new string('e', 64), new string('f', 64), 1, "IRR", 0, Now.AddMinutes(-1), Now.AddMinutes(1)));
        }

        internal static CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));
        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public void Exact_owner_intent_is_required_before_any_receipt_lookup()
    {
        using var f = new Fixture();
        Assert.NotNull(f.Receipts.Bind(f.Scope, f.Proof, f.Subject, f.Request, Fixture.Budget(), default));
        foreach (var proof in new[]
        {
            f.Proof with { ReserveBinding = null },
            f.Proof with { ReserveBinding = f.Proof.ReserveBinding! with { PolicyFingerprint = "invalid" } },
            f.Proof with { ReserveBinding = f.Proof.ReserveBinding! with { AcceptedUntil = Fixture.Now } },
            f.Proof with { ReserveBinding = f.Proof.ReserveBinding! with { CustomerId = Guid.NewGuid() } },
            f.Proof with { ReserveBinding = f.Proof.ReserveBinding! with { IntentHash = new string('b', 64) } },
            f.Proof with { ServicePrincipalReference = "different-owner" },
            f.Proof with { ServicePrincipalReference = "" },
            f.Proof with { AuthorityReference = "" },
            f.Proof with { Commerce = new CommerceContext(new(ToobaEdition.Marketplace, "other-deployment"), null,
                new ConnectionReference("other-db"), "other") },
            f.Proof with { ValidFrom = Fixture.Now.AddTicks(1) },
            f.Proof with { ValidUntil = Fixture.Now.AddTicks(-1) },
            f.Proof with { OperationId = Guid.NewGuid() },
            f.Proof with { CheckoutId = Guid.NewGuid() },
            f.Proof with { ClaimId = Guid.NewGuid() },
            f.Proof with { CartId = Guid.NewGuid() },
            f.Proof with { OrderIntentId = Guid.NewGuid() },
            f.Proof with { ActorUserId = Guid.NewGuid() },
            f.Proof with { StoreId = Guid.NewGuid() },
            f.Proof with { OrderId = Guid.NewGuid() },
            f.Proof with { OrderEventId = Guid.NewGuid() },
            f.Proof with { ValidFrom = Fixture.Now.AddMinutes(1) },
            f.Proof with { ValidUntil = Fixture.Now }
        })
            Assert.Null(f.Receipts.Bind(f.Scope, proof, f.Subject, f.Request, Fixture.Budget(), default));

        foreach (var request in new[]
        {
            f.Request with { OperationId = Guid.NewGuid() },
            f.Request with { CheckoutId = Guid.NewGuid() },
            f.Request with { ClaimId = Guid.NewGuid() },
            f.Request with { CartId = Guid.NewGuid() },
            f.Request with { OrderIntentId = Guid.NewGuid() },
            f.Request with { CartVersion = 8 },
            f.Request with { IntentSchemaVersion = 2 },
            f.Request with { AcceptedPlanFingerprint = new string('c', 64) },
            f.Request with { PolicyVersion = 4 },
            f.Request with { Selections = f.Request.Selections with { ShippingSelectionRevision = 13 } },
            f.Request with { Selections = f.Request.Selections with { Payment = new("IRR", Guid.NewGuid()) } }
        })
            Assert.Null(f.Receipts.Bind(f.Scope, f.Proof, f.Subject, request, Fixture.Budget(), default));

        Assert.Null(f.Receipts.Bind(f.Scope, f.Proof, f.Subject with { CustomerId = null },
            f.Request, Fixture.Budget(), default));
        Assert.Null(f.Receipts.Bind(f.Scope, f.Proof, f.Subject with { ActorUserId = Guid.NewGuid() },
            f.Request, Fixture.Budget(), default));
        Assert.Null(f.Receipts.Bind(f.Scope, f.Proof, f.Subject with { GuestBinding = Guid.NewGuid() },
            f.Request, Fixture.Budget(), default));
        Assert.Null(f.Receipts.Bind(f.Scope, f.Proof with { ReserveBinding = f.Proof.ReserveBinding! with
            { CustomerId = null } }, f.Subject, f.Request, Fixture.Budget(), default));
        // Both markets are allowed by the resolved store, but only one was authorized by the owner.
        Assert.Null(f.Receipts.Bind(f.Scope with { Market = "US" }, f.Proof, f.Subject,
            f.Request, Fixture.Budget(), default));
    }

    [Fact]
    public async Task Ambient_checkout_transaction_cannot_acquire_or_recover_promotion_receipt()
    {
        using var f = new Fixture();
        var key = f.Receipts.Bind(f.Scope, f.Proof, f.Subject, f.Request, Fixture.Budget(), default);
        Assert.NotNull(key);
        using var ambient = new System.Transactions.TransactionScope(
            System.Transactions.TransactionScopeAsyncFlowOption.Enabled);
        Assert.Null(f.Receipts.Bind(f.Scope, f.Proof, f.Subject, f.Request, Fixture.Budget(), default));
        Assert.Equal(ReserveReceiptDisposition.Unavailable, (await f.Receipts.LookupAsync(key!, default)).Disposition);
        Assert.Equal(ReserveReceiptDisposition.Unavailable, (await f.Receipts.LookupPrimaryAsync(key!, default)).Disposition);

        var writer = new PromotionReserveWriter(f.Db, f.CommerceContextAccessor, f.StoreAccessor, f.Actor, f.Clock, null!);
        var result = await writer.ReserveAsync(f.Scope, f.Proof, f.Subject, f.Request, null!,
            _ => throw new InvalidOperationException("revalidation must not be called inside an ambient transaction"),
            Fixture.Budget(), default);
        Assert.Null(result.Receipt);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, result.ErrorCode);

        var executor = new PromotionReserveExecutor(f.Options, null!, f.CommerceContextAccessor, f.StoreAccessor,
            f.Actor, f.Clock, null!, new ForbiddenAuthorizer(), NullLogger<PromotionReserveExecutor>.Instance);
        result = await executor.ReserveAsync(f.Scope, f.Subject, f.Request, null!,
            (_, _, _, _) => throw new InvalidOperationException("revalidation must not be called inside an ambient transaction"),
            Fixture.Budget(), default);
        Assert.Null(result.Receipt);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, result.ErrorCode);
    }

    private sealed class OwnerReader(OrderPromotionReserveAuthority? result) : IOrderPromotionReserveIntentReader
    {
        public int Reads { get; private set; }
        public Task<OrderPromotionReserveAuthority?> ReadAsync(OrderPromotionReserveLookup key, CancellationToken token)
        {
            Reads++;
            return Task.FromResult(result);
        }
    }

    private static OrderPromotionReserveAuthority OwnerFact(Fixture f, bool replayOnly = false) => new(f.Request.OperationId,
        f.Request.OrderIntentId, f.Request.ClaimId, f.Request.CheckoutId, f.Request.CartId, f.Request.CartVersion,
        f.Request.IntentSchemaVersion, f.Subject.CustomerId!.Value, f.Subject.ActorUserId!.Value,
        f.Request.AcceptedPlanFingerprint, f.Request.PolicyVersion,
        new(1, new(f.Scope.DeploymentId, f.Scope.Edition.ToString(), f.Scope.TenantId, f.Scope.StoreId, f.Scope.Market),
            new string('e', 64), new string('f', 64), 1, "IRR", 0, Fixture.Now.AddMinutes(-1), Fixture.Now.AddMinutes(2), "fixture-accepted",
            new(new("IRR", f.Request.Selections.Payment!.MethodId), f.Request.Selections.ShippingSelectionRevision, [])), replayOnly);

    [Fact]
    public async Task Order_primary_material_not_caller_request_establishes_exact_authority()
    {
        using var f = new Fixture();
        var source = new OwnerReader(OwnerFact(f));
        OrderPromotionClaimAuthorizer Authorizer(OwnerReader reader) => new([reader], f.CommerceContextAccessor,
            f.StoreAccessor, f.Actor, f.Clock, new ConfigurationBuilder().Build());
        var authorizer = Authorizer(source);
        var proof = await authorizer.RequireReserveAsync(f.Request, default);
        Assert.Equal(OrderPromotionClaimAuthorizer.Principal, proof.ServicePrincipalReference);
        Assert.NotNull(f.Receipts.Bind(f.Scope, proof, f.Subject, f.Request, Fixture.Budget(), default));
        Assert.False(proof.ReserveBinding!.ReplayOnly);
        Assert.Equal(new string('e', 64), proof.ReserveBinding.PolicyFingerprint);
        Assert.Equal("fixture-accepted", proof.ReserveBinding.AcceptanceReference);
        Assert.Equal(1, source.Reads);
        foreach (var bad in new[] { f.Request with { CartVersion = 8 }, f.Request with { OperationId = Guid.NewGuid() },
            f.Request with { Selections = f.Request.Selections with { ShippingSelectionRevision = 99 } },
            f.Request with { Selections = f.Request.Selections with { Payment = new("IRR", Guid.NewGuid()) } },
            f.Request with { PolicyVersion = 4 } })
            await Assert.ThrowsAsync<ContractOperationException>(() => authorizer.RequireReserveAsync(bad, default));
        var guest = new OwnerReader(OwnerFact(f));
        await Assert.ThrowsAsync<ContractOperationException>(() => Authorizer(guest).RequireReserveAsync(
            f.Request with { GuestSecret = "test-only" }, default));
        Assert.Equal(0, guest.Reads);
        await Assert.ThrowsAsync<ContractOperationException>(() => Authorizer(new OwnerReader(null)).RequireReserveAsync(f.Request, default));
        var foreign = OwnerFact(f) with { ActorUserId = Guid.NewGuid() };
        await Assert.ThrowsAsync<ContractOperationException>(() => Authorizer(new OwnerReader(foreign)).RequireReserveAsync(f.Request, default));
        var replay = await Authorizer(new OwnerReader(OwnerFact(f, replayOnly: true))).RequireReserveAsync(f.Request, default);
        var replayKey = f.Receipts.Bind(f.Scope, replay, f.Subject, f.Request, Fixture.Budget(), default);
        Assert.True(replayKey!.ReplayOnly);
        // No transaction or connection: the acquisition guard rejects read-only authority first.
        Assert.Equal(ReserveReceiptDisposition.Unavailable, (await f.Receipts.AcquireAsync(replayKey, default)).Disposition);
    }

    [Fact]
    public async Task Missing_or_duplicate_order_owner_never_reads_or_authorizes_direct_reserve()
    {
        using var f = new Fixture();
        var first = new OwnerReader(OwnerFact(f));
        var second = new OwnerReader(OwnerFact(f));
        foreach (IOrderPromotionReserveIntentReader[] sources in new IOrderPromotionReserveIntentReader[][] { [], [first, second] })
        {
            var authorizer = new OrderPromotionClaimAuthorizer(sources, f.CommerceContextAccessor, f.StoreAccessor,
                f.Actor, f.Clock, new ConfigurationBuilder().Build());
            await Assert.ThrowsAsync<ContractOperationException>(() => authorizer.RequireReserveAsync(f.Request, default));
        }
        Assert.Equal(0, first.Reads);
        Assert.Equal(0, second.Reads);
    }

    [Fact]
    public async Task Changed_expected_identity_is_denied_even_on_replay_before_database_or_facts()
    {
        using var f = new Fixture();
        var source = new OwnerReader(OwnerFact(f, replayOnly: true));
        var authorizer = new OrderPromotionClaimAuthorizer([source], f.CommerceContextAccessor, f.StoreAccessor,
            f.Actor, f.Clock, new ConfigurationBuilder().Build());
        var executor = new PromotionReserveExecutor(f.Options, null!, f.CommerceContextAccessor, f.StoreAccessor,
            f.Actor, f.Clock, null!, authorizer, NullLogger<PromotionReserveExecutor>.Instance);
        var expected = new PromotionAcceptedReserveIdentity(f.Scope.DeploymentId, f.Scope.Edition.ToString(),
            f.Scope.TenantId, f.Scope.StoreId, f.Scope.Market, new string('e', 64), new string('f', 64), 1, "IRR", 0,
            Fixture.Now.AddMinutes(-1), Fixture.Now.AddMinutes(2), "fixture-accepted");
        foreach (var changed in new[] { expected with { AcceptanceReference = "wrong-owner" },
            expected with { PlanId = new string('c', 64) }, expected with { Generation = 2 },
            expected with { AcceptedUntil = expected.AcceptedUntil.AddSeconds(1) } })
        {
            var result = await executor.ReserveAsync(f.Scope, f.Subject, f.Request,
                (_, _, _, _) => throw new InvalidOperationException("must not read facts for mismatched authority"),
                Fixture.Budget(), default, changed);
            Assert.Null(result.Receipt);
            Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, result.ErrorCode);
        }
        Assert.Equal(4, source.Reads);
    }
}
