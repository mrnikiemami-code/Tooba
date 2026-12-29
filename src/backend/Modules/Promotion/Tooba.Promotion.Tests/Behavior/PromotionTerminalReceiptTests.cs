using System.Text.Json;
using Microsoft.EntityFrameworkCore;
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

public sealed class PromotionTerminalReceiptTests
{
    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;
    private sealed record User(Guid? UserId) : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated => UserId.HasValue;
    }

    private sealed class Fixture : IDisposable
    {
        internal static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(2);
        internal readonly CampaignPlanSubject Subject = new(Guid.NewGuid(), Guid.NewGuid(), null);
        internal readonly CampaignPolicyScope Scope;
        internal readonly CommerceContext Context;
        internal readonly Guid CartId = Guid.NewGuid();
        internal readonly CommitPromotionClaimRequest Commit = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        internal readonly Commerce CommerceAccessor;
        internal readonly Store StoreAccessor;
        internal readonly PromotionDbContext Db = new(new DbContextOptionsBuilder<PromotionDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_terminal_fixture").Options);
        internal readonly PromotionTerminalReceiptStore Receipts;
        internal const string Principal = "TEST-ONLY-ORDER-TERMINAL";

        internal Fixture()
        {
            Context = new(new(ToobaEdition.Marketplace, "test-deployment"), null, new ConnectionReference("unused"), "test");
            Scope = new("test-deployment", ToobaEdition.Marketplace, null, Guid.NewGuid(), "IR");
            CommerceAccessor = new(Context);
            StoreAccessor = new(new StoreCommerceContext("IR", "IRR", "Marketplace")
                { MerchandisingStoreId = Scope.StoreId, AllowedMarkets = ["IR", "US"] });
            Receipts = new(Db, CommerceAccessor, StoreAccessor, new User(Subject.ActorUserId), new FixedClock(Now));
        }

        internal static CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));

        internal PromotionClaimAuthorization Proof(PromotionTerminalCommand command, bool barrier = false, bool replay = false)
        {
            var digest = command.Operation switch
            {
                PromotionClaimOperation.Commit => CampaignClaimIntentHash.Commit(Scope, Principal, Subject,
                    new(command.OperationId, command.ClaimId, command.CheckoutId, command.ExpectedVersion, command.OrderIntentId,
                        command.OrderId!.Value, command.OrderEventId!.Value), Budget(), default),
                PromotionClaimOperation.Release => CampaignClaimIntentHash.Release(Scope, Principal, Subject,
                    new(command.OperationId, command.ClaimId, command.CheckoutId, command.ExpectedVersion, command.OrderIntentId,
                        command.OrderId, command.OrderEventId!.Value, command.ReleaseReason), Budget(), default),
                PromotionClaimOperation.Expire => CampaignClaimIntentHash.Expire(Scope, Principal, Subject, command.CheckoutId,
                    command.OrderIntentId, command.ClaimId, command.ExpectedVersion, Budget(), default),
                _ => throw new InvalidOperationException()
            };
            return new(command.Operation, Context, Scope.StoreId, command.OperationId, command.CheckoutId, command.ClaimId,
                CartId, command.OrderIntentId, command.OrderId, command.OrderEventId, Subject.ActorUserId, Principal,
                "TEST-ONLY-AUTHORITY", Now.AddMinutes(-1), Now.AddMinutes(1),
                TerminalBinding: new(Subject.CustomerId!.Value, digest, command.ExpectedVersion, command.ReleaseReason,
                    "TEST-ONLY-LIFECYCLE", barrier ? "TEST-ONLY-APPROVED-BARRIER" : null, replay));
        }

        internal PromotionTerminalReceiptStore.Key Bind(PromotionTerminalCommand command, bool barrier = false, bool replay = false) =>
            Assert.IsType<PromotionTerminalReceiptStore.Key>(Receipts.Bind(Scope, Proof(command, barrier, replay),
                Subject, command, Budget(), default));

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public void Terminal_owner_binds_exact_event_scope_buyer_operation_and_version()
    {
        using var f = new Fixture();
        var command = PromotionTerminalCommand.From(f.Commit);
        var proof = f.Proof(command);
        Assert.NotNull(f.Receipts.Bind(f.Scope, proof, f.Subject, command, Fixture.Budget(), default));
        foreach (var bad in new[]
        {
            proof with { TerminalBinding = null },
            proof with { TerminalBinding = proof.TerminalBinding! with { CustomerId = Guid.NewGuid() } },
            proof with { TerminalBinding = proof.TerminalBinding! with { IntentHash = new string('a', 64) } },
            proof with { TerminalBinding = proof.TerminalBinding! with { ExpectedClaimVersion = 2 } },
            proof with { TerminalBinding = proof.TerminalBinding! with { LifecycleReference = "" } },
            proof with { TerminalBinding = proof.TerminalBinding! with { ExpiryBarrierReference = "" } },
            proof with { OperationId = Guid.NewGuid() }, proof with { ClaimId = Guid.NewGuid() },
            proof with { CheckoutId = Guid.NewGuid() }, proof with { OrderIntentId = Guid.NewGuid() },
            proof with { OrderId = Guid.NewGuid() }, proof with { OrderEventId = Guid.NewGuid() },
            proof with { CartId = null }, proof with { StoreId = Guid.NewGuid() },
            proof with { ActorUserId = Guid.NewGuid() }, proof with { ValidUntil = Fixture.Now },
            proof with { ServicePrincipalReference = "OTHER-PRINCIPAL" }, proof with { AuthorityReference = "" }
        })
            Assert.Null(f.Receipts.Bind(f.Scope, bad, f.Subject, command, Fixture.Budget(), default));
        Assert.Null(f.Receipts.Bind(f.Scope, proof, f.Subject, command with { ExpectedVersion = 2 }, Fixture.Budget(), default));
        Assert.Null(f.Receipts.Bind(f.Scope with { Market = "US" }, proof, f.Subject, command, Fixture.Budget(), default));
        Assert.Null(f.Receipts.Bind(f.Scope, proof, f.Subject with { GuestBinding = Guid.NewGuid() }, command, Fixture.Budget(), default));
        using var ambient = new System.Transactions.TransactionScope();
        Assert.Null(f.Receipts.Bind(f.Scope, proof, f.Subject, command, Fixture.Budget(), default));
    }

    [Fact]
    public void Reaper_identity_is_stable_and_expiry_requires_an_independent_barrier()
    {
        using var f = new Fixture();
        var c = PromotionTerminalCommand.From(f.Commit);
        var id = CampaignClaimIntentHash.ExpireOperationId(f.Scope, c.ClaimId, c.ExpectedVersion, Fixture.Budget(), default);
        Assert.Equal(id, CampaignClaimIntentHash.ExpireOperationId(f.Scope, c.ClaimId, c.ExpectedVersion, Fixture.Budget(), default));
        Assert.NotEqual(id, CampaignClaimIntentHash.ExpireOperationId(f.Scope, c.ClaimId, 2, Fixture.Budget(), default));
        Assert.NotEqual(id, CampaignClaimIntentHash.ExpireOperationId(f.Scope with { StoreId = Guid.NewGuid() }, c.ClaimId, 1, Fixture.Budget(), default));
        var expire = c with { Operation = PromotionClaimOperation.Expire, OperationId = id, OrderId = null, OrderEventId = null };
        Assert.Null(f.Receipts.Bind(f.Scope, f.Proof(expire), f.Subject, expire, Fixture.Budget(), default));
        var key = f.Bind(expire, barrier: true);
        Assert.True(key.DomainAuthority.ExpiryBarrierApproved);
        var random = expire with { OperationId = Guid.NewGuid() };
        Assert.Null(f.Receipts.Bind(f.Scope, f.Proof(random, true), f.Subject, random, Fixture.Budget(), default));
    }

    [Fact]
    public void Original_terminal_receipt_is_exact_and_late_commit_remains_a_rejection_with_expired_state()
    {
        using var f = new Fixture();
        var command = PromotionTerminalCommand.From(f.Commit);
        var key = f.Bind(command, barrier: true);
        var replay = f.Bind(command, replay: true);
        Assert.Equal(key.Intent, replay.Intent);
        Assert.Equal(key.EventId, replay.EventId);
        Assert.NotEqual(key.EventId, key.ExpiredEventId);
        var claim = new PromotionClaimSnapshot(command.ClaimId, command.CheckoutId, PromotionClaimStatus.Consumed, 2, Fixture.Now.AddSeconds(2));
        var consumed = new PromotionClaimReceipt(command.OperationId, command.ClaimId, claim, key.EventId);
        PromotionOperationReceiptRow Row(PromotionClaimReceipt receipt, string code, DateTimeOffset at) =>
            new()
            {
                TrustedNamespace = key.Namespace, PrincipalScope = key.Principal, OperationId = command.OperationId,
                Kind = command.Kind, IntentHash = key.Intent, ClaimId = receipt.Claim?.ClaimId, ResultVersion = receipt.Claim?.Version,
                ResultCode = code, ReceiptSchema = 1, ResultPayload = JsonSerializer.Serialize(receipt, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                CommittedAt = at
            };
        Assert.Equal(consumed, PromotionTerminalReceiptStore.Decode(replay, Row(consumed, "consumed", Fixture.Now)));
        Assert.Null(PromotionTerminalReceiptStore.Decode(replay, Row(consumed, "consumed", claim.ExpiresAt)));
        var late = consumed with { Claim = claim with { Status = PromotionClaimStatus.Expired },
            EventId = key.ExpiredEventId, RejectionCode = PromotionErrorCodes.CheckoutV2Stale };
        Assert.Equal(late, PromotionTerminalReceiptStore.Decode(replay, Row(late, PromotionErrorCodes.CheckoutV2Stale, claim.ExpiresAt)));
        Assert.Null(PromotionTerminalReceiptStore.Decode(replay, Row(late, PromotionErrorCodes.CheckoutV2Stale, Fixture.Now)));
        Assert.Null(PromotionTerminalReceiptStore.Decode(replay, Row(late with { RejectionCode = null }, "expired", claim.ExpiresAt)));
        Assert.Null(PromotionTerminalReceiptStore.Decode(replay, Row(consumed with { EventId = Guid.NewGuid() }, "consumed", Fixture.Now)));
        var crossKind = Row(consumed, "consumed", Fixture.Now);
        crossKind.Kind = "reserve";
        Assert.Equal(TerminalReceiptDisposition.Conflict, PromotionTerminalReceiptStore.Classify(key, crossKind).Disposition);
        crossKind.Kind = "commit"; crossKind.IntentHash = new string('d', 64);
        Assert.Equal(TerminalReceiptDisposition.Conflict, PromotionTerminalReceiptStore.Classify(key, crossKind).Disposition);
        var conflict = new PromotionClaimReceipt(command.OperationId, command.ClaimId, null, null, PromotionErrorCodes.CheckoutV2Conflict);
        Assert.Equal(conflict, PromotionTerminalReceiptStore.Decode(replay, Row(conflict, PromotionErrorCodes.CheckoutV2Conflict, Fixture.Now)));
    }

    [Fact]
    public async Task Replay_only_cannot_acquire_transaction_or_make_a_new_hold()
    {
        using var f = new Fixture();
        var key = f.Bind(PromotionTerminalCommand.From(f.Commit), replay: true);
        Assert.Equal(TerminalReceiptDisposition.Unavailable, (await f.Receipts.AcquireAsync(key, default)).Disposition);
    }
}
