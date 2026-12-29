using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.Promotion.Tests.Behavior;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

public sealed partial class PromotionReserveReceiptPostgresTests
{
    // Real M2 constraints on the disposable V09 publication fixture. The fixture is a
    // relational anchor only, not a live coupon approval or full V11 integration.
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task M2_rotation_alias_quota_and_rollback_are_guarded_on_postgres(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = deadline.Token;
        var seed = new Scenario(marketplace, 1, identity: CampaignRewardShippingCreditPolicyTests.V09Identity.Create(), lastUnit: true);
        await using (var db = TerminalFixture.CreateContext(marketplace))
            await PromotionV09PublishedFixture.SeedLastUnitAsync(db, seed.Prepared!, seed.Snapshot!, ct);
        var plan = seed.Prepared!.Receipt;
        var pub = Assert.Single(plan.LocalFence.Publications);
        string scope = CampaignEconomicPublicationPolicy.ScopeHash(seed.Scope, Budget(), ct);
        Guid tokenId = Guid.NewGuid(), otherId = Guid.NewGuid();
        PromotionCouponTokenRow Token(Guid id) => new()
        {
            TokenId = id, ScopeFingerprint = scope, CampaignId = pub.CampaignId, RevisionId = pub.RevisionId,
            CommercialRevision = pub.CommercialRevision, PolicyVersion = plan.Header.Policy.Version,
            PolicyFingerprint = plan.Header.Policy.Fingerprint, Access = (int)CampaignCouponAccess.Public,
            Quota = (int)CampaignCouponQuota.OneTime, UseLimit = 1, Reuse = (int)CampaignCouponReuse.RestoreOnReleaseOrExpiry,
            IssuedAt = seed.Now, ValidFrom = seed.Now.AddMinutes(-1), ValidUntil = seed.Now.AddMinutes(10), Version = 1
        };
        var alias = PromotionCouponLookupKeys.Create(scope, "TEST-M2", 1, Enumerable.Repeat((byte)17, 32).ToArray())!;
        byte[] digest = alias.Digest.ToArray();
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            db.Add(new PromotionCouponRotationRow { ScopeFingerprint = scope, Generation = 1, CurrentKeyVersion = 1, UpdatedAt = seed.Now });
            db.AddRange(Token(tokenId), Token(otherId));
            await db.SaveChangesAsync(ct);
            db.Add(new PromotionCouponLookupRow
                { KeyVersion = 1, Digest = digest, TokenId = tokenId, RotationGeneration = 1, CreatedAt = seed.Now });
            await db.SaveChangesAsync(ct);
        }

        async Task Reject(Func<PromotionDbContext, Task> action, string sqlState)
        {
            await using var db = TerminalFixture.CreateContext(marketplace);
            var error = await Assert.ThrowsAsync<PostgresException>(() => action(db));
            Assert.Equal(sqlState, error.SqlState);
        }
        // The same HMAC/version cannot point at a different token. Old generation
        // or non-current issuance is rejected independently of the unique key.
        await Reject(async db => { await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.promotion_coupon_lookup(key_version,digest,token_id,rotation_generation,created_at)
            VALUES (1,{digest},{otherId},1,{seed.Now})
            """, ct); }, PostgresErrorCodes.UniqueViolation);
        await Reject(async db => { await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.promotion_coupon_lookup(key_version,digest,token_id,rotation_generation,created_at)
            VALUES (2,{digest},{otherId},1,{seed.Now})
            """, ct); }, PostgresErrorCodes.CheckViolation);
        await Reject(async db => { await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.promotion_coupon_tokens SET use_limit=2, version=version+1 WHERE token_id={tokenId}
            """, ct); }, PostgresErrorCodes.CheckViolation);

        // Two independent transactions compete for the one available use; the
        // second waits and can acquire only once the first transaction rolls back.
        await using var a = TerminalFixture.CreateContext(marketplace);
        await using var b = TerminalFixture.CreateContext(marketplace);
        await a.Database.OpenConnectionAsync(ct);
        await b.Database.OpenConnectionAsync(ct);
        var pidA = ((NpgsqlConnection)a.Database.GetDbConnection()).ProcessID;
        var pidB = ((NpgsqlConnection)b.Database.GetDbConnection()).ProcessID;
        await using var txA = await a.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await using var txB = await b.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        Task<int> Hold(PromotionDbContext db) => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.promotion_coupon_tokens SET reserved_uses=reserved_uses+1, version=version+1
            WHERE token_id={tokenId} AND version=1 AND revoked_at IS NULL AND reserved_uses+spent_uses<use_limit
            """, ct);
        // First run rolls back rather than leave a fake financial redemption in the fixture.
        Assert.Equal(1, await Hold(a));
        var competing = Hold(b);
        try
        {
            await WaitForBlockAsync(marketplace, pidB, pidA, ct);
            Assert.False(competing.IsCompleted);
            await txA.RollbackAsync(ct);
            Assert.Equal(1, await competing);
            var denied = await b.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE promotion.promotion_coupon_tokens SET reserved_uses=reserved_uses+1, version=version+1
                WHERE token_id={tokenId} AND reserved_uses+spent_uses<use_limit
                """, ct);
            Assert.Equal(0, denied);
            await txB.RollbackAsync(ct);
        }
        finally
        {
            if (!competing.IsCompleted) { deadline.Cancel(); try { await competing; } catch (OperationCanceledException) { } }
        }
        // A bare counter update cannot be committed without the same-version
        // movement (and therefore a matching redemption/claim). This is not a
        // simulated successful checkout: the deferred database constraint must abort.
        await using (var bare = TerminalFixture.CreateContext(marketplace))
        {
            await using var tx = await bare.Database.BeginTransactionAsync(ct);
            Assert.Equal(1, await Hold(bare));
            var failure = await Assert.ThrowsAsync<PostgresException>(() => tx.CommitAsync(ct));
            Assert.Equal(PostgresErrorCodes.CheckViolation, failure.SqlState);
        }
        await using var read = TerminalFixture.CreateContext(marketplace);
        var restored = await read.Set<PromotionCouponTokenRow>().AsNoTracking().SingleAsync(x => x.TokenId == tokenId, ct);
        Assert.Equal(0, restored.Reserved);
        Assert.Equal(0, restored.Spent);
        Assert.Equal(1, restored.Version);
        Assert.False(await read.Set<PromotionCouponRedemptionRow>().AnyAsync(x => x.TokenId == tokenId, ct));
    }
}
