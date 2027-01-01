using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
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
    [SkippableTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task V10_commit_release_race_moves_frozen_units_once_and_replays_both_receipts(bool marketplace, bool commitFirst)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var provider = TerminalFixture;
        var identity = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var seed = new Scenario(marketplace, 1, identity: identity, lastUnit: true);
        long generation;
        await using (var db = provider.CreateContext(marketplace))
            generation = await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seed.Prepared!, seed.Snapshot!, token);
        var f = new Scenario(marketplace, generation, seed, identity, true);
        var serializer = new JsonIntegrationEventSerializer([new PromotionOutboxRegistration()]);
        PromotionReserveWriter Reserve(PromotionDbContext db) =>
            new(db, f.CommerceAccessor, f.StoreAccessor, f.Actor, new FixedClock(f.Now), serializer);
        PromotionTerminalWriter Terminal(PromotionDbContext db) =>
            new(db, f.CommerceAccessor, f.StoreAccessor, f.Actor, new FixedClock(f.Now), serializer);
        PromotionClaimReceipt reserved;
        await using (var db = provider.CreateContext(marketplace))
        {
            var result = await Reserve(db).ReserveAsync(f.Scope, f.Proof(f.Request), f.Subject, f.Request,
                _ => Task.FromResult<PromotionReservePreparedPlan?>(f.Prepared), Budget(), token);
            Assert.Null(result.ErrorCode);
            reserved = Assert.IsType<PromotionClaimReceipt>(result.Receipt);
        }
        var claimId = f.Request.ClaimId;
        var commit = new CommitPromotionClaimRequest(Guid.NewGuid(), claimId, f.Request.CheckoutId, 1,
            f.Request.OrderIntentId, Guid.NewGuid(), Guid.NewGuid());
        var release = new ReleasePromotionClaimRequest(Guid.NewGuid(), claimId, f.Request.CheckoutId, 1,
            f.Request.OrderIntentId, null, Guid.NewGuid(), PromotionClaimReleaseReason.CheckoutCancelled);
        const string principal = "v09-test-only-order";
        PromotionClaimAuthorization Proof(PromotionTerminalCommand cmd, bool replay = false)
        {
            var hash = cmd.Operation == PromotionClaimOperation.Commit
                ? CampaignClaimIntentHash.Commit(f.Scope, principal, f.Subject, commit, Budget(), token)
                : CampaignClaimIntentHash.Release(f.Scope, principal, f.Subject, release, Budget(), token);
            return new(cmd.Operation, f.CommerceAccessor.Current!, f.Scope.StoreId, cmd.OperationId, cmd.CheckoutId,
                cmd.ClaimId, f.Request.CartId, cmd.OrderIntentId, cmd.OrderId, cmd.OrderEventId, f.Subject.ActorUserId,
                principal, "V10-TEST-ONLY-OWNER", f.Now.AddMinutes(-1), f.Now.AddMinutes(1),
                TerminalBinding: new(f.Subject.CustomerId!.Value, hash, 1, cmd.ReleaseReason,
                    "V10-TEST-ONLY-LIFECYCLE", null, replay));
        }
        var c = PromotionTerminalCommand.From(commit); var r = PromotionTerminalCommand.From(release);
        var firstCommand = commitFirst ? c : r; var secondCommand = commitFirst ? r : c;
        await using var blocker = provider.CreateContext(marketplace);
        await using var firstDb = provider.CreateContext(marketplace);
        await using var secondDb = provider.CreateContext(marketplace);
        await blocker.Database.OpenConnectionAsync(token);
        await firstDb.Database.OpenConnectionAsync(token);
        await secondDb.Database.OpenConnectionAsync(token);
        static int Pid(PromotionDbContext db) => ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        await using var locks = await blocker.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var buckets = await blocker.Set<PromotionCapacityRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_capacity WHERE campaign_id={identity.CampaignId}
            ORDER BY bucket_key COLLATE "C" FOR UPDATE
            """).AsNoTracking().ToArrayAsync(token);
        Assert.Equal(3, buckets.Length);
        Task<PromotionTerminalWriteResult> Run(PromotionDbContext db, PromotionTerminalCommand cmd, bool replay = false) =>
            Terminal(db).ExecuteAsync(f.Scope, Proof(cmd, replay), f.Subject, cmd, Budget(), false, token);
        var first = Run(firstDb, firstCommand);
        Task<PromotionTerminalWriteResult>? second = null;
        PromotionTerminalWriteResult[] results;
        try
        {
            await WaitForBlockAsync(marketplace, Pid(firstDb), Pid(blocker), token);
            second = Run(secondDb, secondCommand);
            await WaitForBlockAsync(marketplace, Pid(secondDb), Pid(firstDb), token);
            await locks.CommitAsync(token);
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
        var won = Assert.IsType<PromotionClaimReceipt>(results[0].Receipt);
        Assert.Null(results[0].ErrorCode);
        Assert.Equal(commitFirst ? PromotionClaimStatus.Consumed : PromotionClaimStatus.Released, won.Claim!.Status);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Conflict, results[1].ErrorCode);
        var lost = Assert.IsType<PromotionClaimReceipt>(results[1].Receipt);
        Assert.Null(lost.Claim);
        await using var read = provider.CreateContext(marketplace);
        var claim = await read.Set<PromotionClaimRow>().AsNoTracking().SingleAsync(x => x.ClaimId == claimId, token);
        Assert.Equal(2L, claim.Version);
        Assert.Equal(commitFirst ? "consumed" : "released", claim.Status);
        var member = await read.Set<PromotionClaimCampaignRow>().AsNoTracking().SingleAsync(x => x.ClaimId == claimId, token);
        Assert.Equal(commitFirst ? commit.OrderId : (Guid?)null, member.OrderId);
        var demands = await read.Set<PromotionClaimDemandRow>().AsNoTracking().Where(x => x.ClaimId == claimId).ToArrayAsync(token);
        var rows = await read.Set<PromotionCapacityRow>().AsNoTracking().Where(x => x.CampaignId == identity.CampaignId).ToArrayAsync(token);
        Assert.Equal(3, demands.Length);
        Assert.Equal(demands.Length, rows.Length);
        foreach (var row in rows)
        {
            var demand = Assert.Single(demands.Where(x => x.BucketKey == row.BucketKey));
            Assert.Equal(0L, (long)row.Reserved);
            Assert.Equal(commitFirst ? demand.Units : 0L, (long)row.Consumed);
            Assert.Equal(9L, row.Version);
        }
        var journal = await read.Set<PromotionCapacityMovementRow>().AsNoTracking().Where(x => x.ClaimId == claimId).ToArrayAsync(token);
        Assert.Equal(6, journal.Length);
        Assert.All(journal.Where(x => x.TransitionVersion == 2), x => Assert.Equal(firstCommand.OperationId, x.OperationId));
        Assert.Equal(2, await read.Set<PromotionClaimAllocationRow>().CountAsync(x => x.ClaimId == claimId, token));
        Assert.Equal(2, await read.OutboxMessages.CountAsync(x => x.Id == reserved.EventId || x.Id == won.EventId, token));
        Assert.Equal(3, await read.Set<PromotionOperationReceiptRow>().CountAsync(x =>
            x.OperationId == f.Request.OperationId || x.OperationId == firstCommand.OperationId || x.OperationId == secondCommand.OperationId, token));
        await using var replayDb = provider.CreateContext(marketplace);
        Assert.Equal(won, (await Run(replayDb, firstCommand, true)).Receipt);
        Assert.Equal(lost, (await Run(replayDb, secondCommand, true)).Receipt);
        var reserveReplay = await Reserve(replayDb).ReserveAsync(f.Scope, f.Proof(f.Request, true), f.Subject, f.Request,
            _ => throw new InvalidOperationException("Exact reserve replay must not reprice."), Budget(), token);
        Assert.Equal(reserved, reserveReplay.Receipt);
        await using var primary = provider.CreateContext(marketplace);
        var originalStore = f.StoreFor(primary);
        var h1 = await new PromotionClaimAllocationPrimaryReader(primary, originalStore).ReadAsync(
            f.Bind(originalStore, replayOnly: true), Budget(), token);
        if (commitFirst)
        {
            Assert.NotNull(h1);
            Assert.Equal(reserved, h1.OriginalReserveReceipt);
            Assert.Equal(PromotionClaimStatus.Consumed, h1.CurrentClaim.Status);
            Assert.Equal(150_000L, Assert.Single(h1.Awards).AmountMinor);
        }
        else Assert.Null(h1); // release does not revive immutable original allocations
        Assert.Equal(6, await read.Set<PromotionCapacityMovementRow>().CountAsync(x => x.ClaimId == claimId, token));
    }
}
