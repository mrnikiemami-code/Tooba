using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Tooba.Cart.Contracts.Checkout;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Messaging;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.Promotion.Tests.Behavior;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

public sealed partial class PromotionReserveReceiptPostgresTests
{
    // Test-only capabilities, not registered in any production host. The provider
    // is real isolated PostgreSQL; the owner/key/rate approvals are explicit fixtures.
    private sealed class V11AdminPermission : IPlatformEffectiveAccessReader
    {
        internal bool Allow { get; set; } = true;
        public Task<IReadOnlyList<PlatformPermissionGrant>> GetEffectivePermissionsAsync(Guid userId,
            PlatformAccessOwnerKind ownerKind, Guid? ownerScopeId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformPermissionGrant>>(
                [new("promotion.manage", PlatformAccessScopeKind.GlobalWithinOwner, null, !Allow)]);
    }
    private sealed class V11AdminAuthority(CampaignCompositionPolicySnapshot policy, DateTimeOffset at)
        : IPromotionCouponAdministrationAuthority
    {
        public Task<PromotionCouponIssueApproval?> AuthorizeIssueAsync(Guid actor, CampaignCouponTokenFacts t,
            long generation, PromotionCouponLookupAlias alias, CancellationToken ct) =>
            Task.FromResult<PromotionCouponIssueApproval?>(new(t, policy, generation, alias.KeyVersion,
                true, true, "TEST-ONLY-V11-ISSUE", at.AddMinutes(-1), at.AddMinutes(5)));
        public Task<PromotionCouponRotationApproval?> AuthorizeRotationAsync(Guid actor, PromotionCouponRotationChange change,
            CancellationToken ct) => Task.FromResult<PromotionCouponRotationApproval?>(
                new(change, true, 180, "TEST-ONLY-V11-ROTATION", at.AddMinutes(-1), at.AddMinutes(5)));
        public Task<PromotionCouponRevocationApproval?> AuthorizeRevocationAsync(Guid actor, CampaignPolicyScope scope,
            Guid tokenId, CancellationToken ct) => Task.FromResult<PromotionCouponRevocationApproval?>(
                new(scope, actor, tokenId, "TEST-ONLY-V11-REVOKE", at.AddMinutes(-1), at.AddMinutes(5)));
    }
    private sealed class V11Keys(List<string> calls) : IPromotionCouponKeyAuthority
    {
        internal DateTimeOffset? GraceUntil { get; set; }
        public Task<PromotionCouponKeyLease?> ReadAsync(CampaignPolicyScope scope, CancellationToken ct)
        {
            calls.Add("key");
            return Task.FromResult<PromotionCouponKeyLease?>(GraceUntil is { } until
                ? new(2, 2, Enumerable.Repeat((byte)10, 32).ToArray(), 1, Enumerable.Repeat((byte)9, 32).ToArray(), until)
                : new(1, 1, Enumerable.Repeat((byte)9, 32).ToArray(), null, [], null));
        }
    }
    private sealed class V11Access(Scenario f, List<string> calls) : IPromotionCouponAccessAuthority
    {
        public Task<PromotionCouponAccessProof?> VerifyAsync(CampaignPolicyScope scope, Guid actor, Guid cart, int version,
            CancellationToken ct)
        {
            calls.Add("owner");
            return Task.FromResult<PromotionCouponAccessProof?>(scope == f.Scope && actor == f.Subject.ActorUserId
                && cart == f.Request.CartId && version == f.Request.CartVersion
                ? new(scope, f.Subject, cart, version, f.Prepared!.Policy, "TEST-VERIFIED-NETWORK", "TEST-RATE-POLICY",
                    60, f.Now.AddMinutes(-1), f.Now.AddMinutes(5)) : null);
        }
    }
    // Explicit test-only owner seam; production uses the Cart-owned primary point reader.
    private sealed class V11Cart(Scenario f, List<string> calls) : ICartAuthenticatedAccessReader
    {
        internal int Reads;
        internal int DriftOnRead = -1;
        public Task<AuthenticatedCartAccessSnapshot?> ReadAsync(Guid cartId, int version, Guid actorUserId,
            string market, string channel, CancellationToken token)
        {
            calls.Add("cart");
            Reads++;
            return Task.FromResult<AuthenticatedCartAccessSnapshot?>(cartId == f.Request.CartId
                && version == f.Request.CartVersion && actorUserId == f.Subject.ActorUserId && market == f.Scope.Market
                ? new(cartId, Reads == DriftOnRead ? version + 1 : version, actorUserId, market, channel,
                    f.Now.AddMinutes(-1), f.Now.AddMinutes(3)) : null);
        }
    }
    private sealed class V11Rate(List<string> calls) : IPromotionCouponAttemptRateBoundary
    {
        internal bool Allow { get; set; }
        public Task<bool> TryRecordAsync(PromotionCouponAccessProof proof, CancellationToken ct)
        { calls.Add("rate"); return Task.FromResult(Allow); }
    }
    private sealed class V11Gate(string gate) : ICampaignExecutionGateVerifier
    {
        public string GateId => gate;
        public CampaignGateEvidence? Verify(CampaignGateContext c, CampaignCompositionPolicySnapshot policy, CancellationToken token)
            => new(gate, c.CampaignId, c.RevisionId, c.CommercialRevision, c.Scope, policy.Identity,
                "TEST-ONLY-V11-GATE", policy.EffectiveFrom, policy.EffectiveTo);
    }

    [SkippableTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task V11_one_time_coupon_is_atomic_with_unlimited_campaign_claims_and_terminal_after_revocation(
        bool marketplace, bool commit)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = deadline.Token;
        var identity = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var tokenId = Guid.NewGuid();
        var seed = new Scenario(marketplace, 1, identity: identity, coupon: (tokenId, Guid.NewGuid()));
        long generation;
        await using (var db = TerminalFixture.CreateContext(marketplace))
            generation = await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seed.Prepared!, seed.Snapshot!, ct, coupon: true);
        var a = new Scenario(marketplace, generation, seed, identity, coupon: (tokenId, Guid.NewGuid()));
        var b = new Scenario(marketplace, generation, seed, identity, coupon: (tokenId, Guid.NewGuid()));
        var opts = V10Options(marketplace);
        var resolver = V10Resolver(marketplace, a);
        var calls = new List<string>();
        var keys = new V11Keys(calls);
        var gates = PromotionProtectedCouponUseCase.RequiredGates.Select(x => new V11Gate(x)).ToArray();
        var permission = new V11AdminPermission();
        var admin = new PromotionCouponAdministration(opts, resolver, a.CommerceAccessor, a.StoreAccessor, a.Actor,
            [new V11AdminAuthority(a.Prepared!.Policy, a.Now)], [keys], gates,
            new PromotionCouponAdministratorPermission([permission]), NullLogger<PromotionCouponAdministration>.Instance);
        permission.Allow = false;
        Assert.False(await admin.RotateAsync(new(a.Scope, 0, 1, 1, null, null), Budget(), ct));
        Assert.Empty(calls);
        permission.Allow = true;
        Assert.True(await admin.RotateAsync(new(a.Scope, 0, 1, 1, null, null), Budget(), ct));
        var header = a.Prepared.Receipt.Header;
        var facts = new CampaignCouponTokenFacts(tokenId, a.Scope, identity.CampaignId, identity.RevisionId,
            1, header.Policy, CampaignCouponAccess.Public, null, CampaignCouponQuota.OneTime, 1,
            CampaignCouponReuse.RestoreOnReleaseOrExpiry, a.Now.AddMinutes(-2), a.Now.AddHours(1), false, 0, 0, 1);
        const string raw = "TEST-ONLY-V11-LOOKUP";
        Assert.True(await admin.IssueAsync(facts, raw, Budget(), ct));
        Assert.True(await admin.IssueAsync(facts, raw, Budget(), ct)); // exact idempotent issuance
        Assert.False(await admin.IssueAsync(facts with { TokenId = Guid.NewGuid() }, raw, Budget(), ct));
        // Rotate within explicit grace; old alias resolves the same stable token,
        // current-only rekey inserts one alias and never resets the usage counter.
        keys.GraceUntil = a.Now.AddSeconds(120);
        Assert.True(await admin.RotateAsync(new(a.Scope, 1, 2, 2, 1, keys.GraceUntil), Budget(), ct));
        Assert.True(await admin.IssueAsync(facts, raw, Budget(), ct));
        Assert.False(await admin.IssueAsync(facts with { TokenId = Guid.NewGuid() }, raw, Budget(), ct));
        await using (var db = TerminalFixture.CreateContext(marketplace))
            Assert.Equal(2, await db.Set<PromotionCouponLookupRow>().CountAsync(x => x.TokenId == tokenId, ct));

        var rate = new V11Rate(calls);
        var cartOwner = new V11Cart(a, calls);
        var cartFence = new CampaignAuthenticatedCartFence([cartOwner]);
        var access = new PromotionProtectedCouponUseCase(opts, resolver, a.CommerceAccessor, a.StoreAccessor, a.Actor,
            [new V11Access(a, calls)], [rate], [keys], gates, cartFence, NullLogger<PromotionProtectedCouponUseCase>.Instance);
        calls.Clear();
        Assert.Null(await access.ValidateAsync(a.Scope, a.Request.CartId, a.Request.CartVersion, raw, Budget(), ct));
        Assert.Equal(new[] { "owner", "cart", "rate" }, calls); // blocked before key reader or lookup
        rate.Allow = true; calls.Clear();
        cartOwner.DriftOnRead = cartOwner.Reads + 1;
        Assert.Null(await access.ValidateAsync(a.Scope, a.Request.CartId, a.Request.CartVersion, raw, Budget(), ct));
        Assert.Equal(new[] { "owner", "cart" }, calls); // no attempt/key/lookup on foreign version
        cartOwner.DriftOnRead = -1;
        calls.Clear();
        Assert.Null(await access.ValidateAsync(a.Scope, a.Request.CartId, a.Request.CartVersion, "UNKNOWN", Budget(), ct));
        Assert.Equal(new[] { "owner", "cart", "rate", "key" }, calls);
        calls.Clear();
        cartOwner.DriftOnRead = cartOwner.Reads + 2;
        Assert.Null(await access.ValidateAsync(a.Scope, a.Request.CartId, a.Request.CartVersion, raw, Budget(), ct));
        Assert.Equal(new[] { "owner", "cart", "rate", "key", "cart" }, calls);
        cartOwner.DriftOnRead = -1;
        calls.Clear();
        var admitted = Assert.IsType<PromotionCouponReference>(await access.ValidateAsync(a.Scope, a.Request.CartId,
            a.Request.CartVersion, raw, Budget(), ct));
        Assert.Equal(new[] { "owner", "cart", "rate", "key", "cart" }, calls);
        Assert.True(admitted.ValidUntil <= a.Now.AddMinutes(3));
        // The read-only reference route uses genuine persisted binding/token/publication
        // and the existing owner/gate fixtures, without re-reading a code or creating a binding.
        var referenceOwner = new V11Access(a, calls);
        var references = new PromotionCouponReferenceReader(opts, resolver, a.CommerceAccessor, a.StoreAccessor, a.Actor, new FixedClock(a.Now),
            [referenceOwner], gates, cartFence, NullLogger<PromotionCouponReferenceReader>.Instance);
        var actor = a.Subject.ActorUserId!.Value;
        calls.Clear();
        var read = Assert.IsType<CampaignCouponBinding>(await references.ReadAsync(actor, a.Request.CartId,
            a.Request.CartVersion, admitted.Reference, Budget(), ct));
        Assert.Equal(admitted.Reference, read.Reference);
        Assert.Equal(tokenId, read.TokenId);
        Assert.Equal(a.Subject, read.Subject);
        Assert.Equal(new[] { "owner", "cart" }, calls);
        Assert.Null(await references.ReadAsync(actor, a.Request.CartId, a.Request.CartVersion, Guid.NewGuid(), Budget(), ct));
        Assert.Null(await references.ReadAsync(actor, a.Request.CartId, a.Request.CartVersion + 1, admitted.Reference, Budget(), ct));
        Assert.Null(await references.ReadAsync(Guid.NewGuid(), a.Request.CartId, a.Request.CartVersion, admitted.Reference, Budget(), ct));
        var withoutOwner = new PromotionCouponReferenceReader(opts, resolver, a.CommerceAccessor, a.StoreAccessor,
            a.Actor, new FixedClock(a.Now), [], gates, cartFence, NullLogger<PromotionCouponReferenceReader>.Instance);
        var duplicate = new PromotionCouponReferenceReader(opts, resolver, a.CommerceAccessor, a.StoreAccessor,
            a.Actor, new FixedClock(a.Now), [referenceOwner, referenceOwner], gates, cartFence, NullLogger<PromotionCouponReferenceReader>.Instance);
        calls.Clear();
        Assert.Null(await withoutOwner.ReadAsync(actor, a.Request.CartId, a.Request.CartVersion, admitted.Reference, Budget(), ct));
        Assert.Null(await duplicate.ReadAsync(actor, a.Request.CartId, a.Request.CartVersion, admitted.Reference, Budget(), ct));
        Assert.Empty(calls);
        var duplicateCart = new PromotionCouponReferenceReader(opts, resolver, a.CommerceAccessor, a.StoreAccessor,
            a.Actor, new FixedClock(a.Now), [referenceOwner], gates, new CampaignAuthenticatedCartFence([cartOwner, cartOwner]), NullLogger<PromotionCouponReferenceReader>.Instance);
        Assert.Null(await duplicateCart.ReadAsync(actor, a.Request.CartId, a.Request.CartVersion, admitted.Reference, Budget(), ct));
        Assert.Equal(new[] { "owner" }, calls);
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            Assert.Single(await db.Set<PromotionCouponBindingRow>().Where(x => x.TokenId == tokenId).ToArrayAsync(ct));
            var actual = await db.Set<PromotionCouponBindingRow>().SingleAsync(x => x.ReferenceId == admitted.Reference, ct);
            Assert.Equal(tokenId, actual.TokenId);
            Assert.Equal(a.Subject.ActorUserId, actual.ActorUserId);
            Assert.Equal(a.Request.CartId, actual.CartId);
            // Seed the exact earlier deterministic accepted material for two independent
            // checkouts; both are verified by the real accepted-plan evaluator. No
            // financial row/trigger is bypassed. The protected admission above separately
            // proves the real current-clock reference issuance.
            foreach (var s in new[] { a, b })
            {
                var binding = s.Prepared!.Receipt.Coupon!;
                db.Add(new PromotionCouponBindingRow { ReferenceId = binding.Reference, TokenId = binding.TokenId,
                    ActorUserId = binding.Subject.ActorUserId, CustomerId = binding.Subject.CustomerId,
                    CartId = binding.CartId, CartVersion = binding.CartVersion, ValidFrom = binding.ValidFrom,
                    ValidUntil = binding.ValidUntil });
            }
            await db.SaveChangesAsync(ct);
            var reader = new PromotionCouponAdmissionStore(db);
            Assert.Equal(a.Prepared.Receipt.Coupon, await reader.ReadBindingAsync(header,
                a.Prepared.Receipt.Coupon!.Reference, Budget(), ct));
            Assert.Null(await reader.ReadBindingAsync(header, b.Prepared!.Receipt.Coupon!.Reference, Budget(), ct));
        }

        var serializer = new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]);
        Task<PromotionReserveWriteResult> Run(PromotionDbContext db, Scenario s) =>
            new PromotionReserveWriter(db, s.CommerceAccessor, s.StoreAccessor, s.Actor, new FixedClock(s.Now), serializer)
                .ReserveAsync(s.Scope, s.Proof(s.Request), s.Subject, s.Request,
                    _ => Task.FromResult<PromotionReservePreparedPlan?>(s.Prepared), Budget(), ct);
        var injected = new FailAfterEconomicSave();
        await using (var db = TerminalFixture.CreateContext(marketplace, injected))
        {
            Assert.Null((await Run(db, a)).Receipt);
            Assert.Equal(1, injected.Hits);
        }
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            var t = await db.Set<PromotionCouponTokenRow>().AsNoTracking().SingleAsync(x => x.TokenId == tokenId, ct);
            Assert.Equal((0L, 0L, 1L), (t.Reserved, t.Spent, t.Version));
            Assert.False(await db.Set<PromotionCouponRedemptionRow>().AnyAsync(x => x.TokenId == tokenId, ct));
            Assert.False(await db.Set<PromotionCouponMovementRow>().AnyAsync(x => x.TokenId == tokenId, ct));
            Assert.False(await db.Set<PromotionOperationReceiptRow>().AnyAsync(x => x.OperationId == a.Request.OperationId, ct));
            Assert.All(await db.Set<PromotionCapacityRow>().Where(x => x.CampaignId == identity.CampaignId).ToArrayAsync(ct),
                row => { Assert.Equal(0L, (long)row.Reserved); Assert.Equal(0L, (long)row.Consumed); Assert.Null(row.EffectiveLimitUnits); });
        }

        PromotionReserveWriteResult[] results;
        await using (var blocker = TerminalFixture.CreateContext(marketplace))
        await using (var da = TerminalFixture.CreateContext(marketplace))
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            await blocker.Database.OpenConnectionAsync(ct); await da.Database.OpenConnectionAsync(ct); await db.Database.OpenConnectionAsync(ct);
            static int Pid(PromotionDbContext context) => ((NpgsqlConnection)context.Database.GetDbConnection()).ProcessID;
            await using var tx = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            var locked = await blocker.Set<PromotionCouponTokenRow>().FromSqlInterpolated($"""
                SELECT * FROM promotion.promotion_coupon_tokens WHERE token_id={tokenId} FOR UPDATE
                """).AsNoTracking().SingleAsync(ct);
            Assert.Equal(1L, locked.Version);
            var first = Run(da, a);
            Task<PromotionReserveWriteResult>? second = null;
            try
            {
                await WaitForBlockAsync(marketplace, Pid(da), Pid(blocker), ct);
                second = Run(db, b);
                await WaitForBlockAsync(marketplace, Pid(db), Pid(blocker), ct, Pid(da));
                Assert.False(first.IsCompleted); Assert.False(second.IsCompleted);
                await tx.CommitAsync(ct);
                results = await Task.WhenAll(first, second);
            }
            finally
            {
                if (!first.IsCompleted || second is { IsCompleted: false })
                {
                    deadline.Cancel();
                    try { await first; } catch (OperationCanceledException) { }
                    if (second is not null) try { await second; } catch (OperationCanceledException) { }
                }
            }
        }
        var successful = Assert.Single(results.Where(x => x.Receipt?.Claim is not null));
        var denied = Assert.Single(results.Where(x => x.Receipt?.Claim is null));
        Assert.Null(successful.ErrorCode);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, denied.ErrorCode);
        var winner = successful.Receipt!.OperationId == a.Request.OperationId ? a : b;
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            var row = await db.Set<PromotionCouponTokenRow>().SingleAsync(x => x.TokenId == tokenId, ct);
            Assert.Equal((1L, 0L, 2L), (row.Reserved, row.Spent, row.Version));
            Assert.Equal(winner.Request.ClaimId, (await db.Set<PromotionCouponRedemptionRow>().SingleAsync(x => x.TokenId == tokenId, ct)).ClaimId);
            Assert.Single(await db.Set<PromotionCouponMovementRow>().Where(x => x.TokenId == tokenId).ToArrayAsync(ct));
        }
        await using (var db = TerminalFixture.CreateContext(marketplace))
            Assert.Equal(successful.Receipt, (await Run(db, winner)).Receipt);
        Assert.Null(await references.ReadAsync(actor, a.Request.CartId, a.Request.CartVersion, admitted.Reference, Budget(), ct));
        Assert.True(await admin.RevokeAsync(a.Scope, tokenId, Budget(), ct));
        Assert.Null(await references.ReadAsync(actor, a.Request.CartId, a.Request.CartVersion, admitted.Reference, Budget(), ct));
        Assert.True(await admin.RevokeAsync(a.Scope, tokenId, Budget(), ct)); // monotone idempotency
        Assert.Null(await access.ValidateAsync(a.Scope, a.Request.CartId, a.Request.CartVersion, raw, Budget(), ct));

        var request = winner.Request;
        var consume = new CommitPromotionClaimRequest(Guid.NewGuid(), request.ClaimId, request.CheckoutId, 1,
            request.OrderIntentId, Guid.NewGuid(), Guid.NewGuid());
        var release = new ReleasePromotionClaimRequest(Guid.NewGuid(), request.ClaimId, request.CheckoutId, 1,
            request.OrderIntentId, null, Guid.NewGuid(), PromotionClaimReleaseReason.CheckoutCancelled);
        var command = commit ? PromotionTerminalCommand.From(consume) : PromotionTerminalCommand.From(release);
        const string principal = "v09-test-only-order";
        var hash = commit ? CampaignClaimIntentHash.Commit(winner.Scope, principal, winner.Subject, consume, Budget(), ct)
            : CampaignClaimIntentHash.Release(winner.Scope, principal, winner.Subject, release, Budget(), ct);
        PromotionClaimAuthorization Proof(bool replay = false) => new(command.Operation, winner.CommerceAccessor.Current!,
            winner.Scope.StoreId, command.OperationId, command.CheckoutId, command.ClaimId, request.CartId,
            command.OrderIntentId, command.OrderId, command.OrderEventId, winner.Subject.ActorUserId,
            principal, "TEST-ONLY-V11-OWNER", winner.Now.AddMinutes(-1), winner.Now.AddMinutes(1),
            TerminalBinding: new(winner.Subject.CustomerId!.Value, hash, 1, command.ReleaseReason, "TEST-ONLY-V11-LIFECYCLE", null, replay));
        Task<PromotionTerminalWriteResult> Finish(PromotionDbContext db, bool replay = false) =>
            new PromotionTerminalWriter(db, winner.CommerceAccessor, winner.StoreAccessor, winner.Actor, new FixedClock(winner.Now), serializer)
                .ExecuteAsync(winner.Scope, Proof(replay), winner.Subject, command, Budget(), false, ct);
        PromotionClaimReceipt terminal;
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            var result = await Finish(db);
            Assert.Null(result.ErrorCode);
            terminal = Assert.IsType<PromotionClaimReceipt>(result.Receipt);
            Assert.Equal(commit ? PromotionClaimStatus.Consumed : PromotionClaimStatus.Released, terminal.Claim!.Status);
        }
        await using (var db = TerminalFixture.CreateContext(marketplace))
            Assert.Equal(terminal, (await Finish(db, true)).Receipt);
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            var t = await db.Set<PromotionCouponTokenRow>().SingleAsync(x => x.TokenId == tokenId, ct);
            Assert.Equal((0L, commit ? 1L : 0L, 4L), (t.Reserved, t.Spent, t.Version));
            Assert.NotNull(t.RevokedAt);
            var redemption = await db.Set<PromotionCouponRedemptionRow>().SingleAsync(x => x.TokenId == tokenId, ct);
            Assert.Equal(commit ? "committed" : "released", redemption.Status); Assert.Equal(commit, redemption.SpentUse);
            Assert.Equal(2, await db.Set<PromotionCouponMovementRow>().CountAsync(x => x.TokenId == tokenId, ct));
            var payloads = await db.OutboxMessages.Where(x => x.Id == successful.Receipt.EventId || x.Id == terminal.EventId)
                .Select(x => x.Payload).ToArrayAsync(ct);
            Assert.Equal(2, payloads.Length);
            Assert.All(payloads, payload =>
            {
                Assert.DoesNotContain(raw, payload);
                Assert.DoesNotContain(tokenId.ToString("D"), payload);
                Assert.DoesNotContain(winner.Prepared!.Receipt.Coupon!.Reference.ToString("D"), payload);
            });
        }

        var reconcile = new PromotionReconciliationReader(opts, resolver, a.CommerceAccessor, a.StoreAccessor, new User(null));
        PromotionReconciliationCursor? cursor = null;
        bool sawCoupon = false, ended = false;
        for (int i = 0; i < 12; ++i)
        {
            var page = Assert.IsType<PromotionReconciliationPage>(await reconcile.ReadAsync(a.Scope, cursor, 10,
                new CampaignRewardWorkBudget(new(100_000, 4_000_000)), ct));
            Assert.Null(page.Evidence);
            sawCoupon |= page.Lane == PromotionReconciliationLane.Coupons; cursor = page.Next;
            if (cursor is null) { ended = true; break; }
        }
        Assert.True(sawCoupon && ended);
    }
}
