using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.Promotion.Tests.Behavior;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

public sealed partial class PromotionReserveReceiptPostgresTests
{
    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Coupon_rate_independent_instances_enforce_subject_network_scope_and_monotonic_policy(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = deadline.Token;
        var identity = CampaignRewardShippingCreditPolicyTests.V09Identity.Create();
        var a = new Scenario(marketplace, 1, identity: identity);
        var b = new Scenario(marketplace, 1, a, identity);
        var c = new Scenario(marketplace, 1, a, identity);
        var d = new Scenario(marketplace, 1, a, identity);
        var opts = V10Options(marketplace);
        var approval = new PromotionCouponRateApproval(1, "TEST-RATE-1", 604800, 3, 1, 2,
            a.Now.AddMinutes(-1), a.Now.AddMinutes(5), new string('d', 64));
        PromotionCouponAccessProof Proof(Scenario s, string network, PromotionCouponRateApproval rate) =>
            new(s.Scope, s.Subject, s.Request.CartId, s.Request.CartVersion, s.Prepared!.Policy, network, rate.Reference,
                60, a.Now.AddMinutes(-1), a.Now.AddMinutes(5), rate);
        Task<bool> Attempts(Scenario s, PromotionCouponAccessProof p) =>
            new PromotionCouponAttemptRateBoundary(opts, V10Resolver(marketplace, s), s.CommerceAccessor, s.StoreAccessor,
                s.Actor, new(100_000, 1_000_000), NullLogger<PromotionCouponAttemptRateBoundary>.Instance).TryRecordAsync(p, ct);
        var net1 = new string('a', 64); var net2 = new string('b', 64); var net3 = new string('c', 64);
        var first = Proof(a, net1, approval);
        Assert.False(await Attempts(a, first with { RateApproval = null }));
        Assert.False(await Attempts(a, first with { VerifiedNetworkBinding = "unverified-raw-address" }));
        var outcomes = await Task.WhenAll(Attempts(a, first), Attempts(a, first));
        Assert.Single(outcomes.Where(x => x)); // two separate contexts, one subject admission
        var switched = approval with { Version = 2, Reference = "TEST-RATE-KEY-CHANGE",
            NetworkKeyFingerprint = new string('e', 64), ScopeLimit = 4 };
        Assert.False(await Attempts(b, Proof(b, net3, switched))); // cannot reset network partition inside live window
        Assert.False(await Attempts(a, Proof(a, net2, approval))); // same subject, new network
        Assert.True(await Attempts(b, Proof(b, net1, approval)));
        Assert.False(await Attempts(c, Proof(c, net1, approval))); // shared network
        Assert.True(await Attempts(c, Proof(c, net2, approval)));
        Assert.False(await Attempts(d, Proof(d, net3, approval))); // scope aggregate

        var down = approval with { Version = 2, Reference = "TEST-RATE-2", ScopeLimit = 1, NetworkLimit = 1 };
        Assert.False(await Attempts(d, Proof(d, net3, down)));
        Assert.False(await Attempts(d, Proof(d, net3, approval))); // lower policy version cannot return
        var up = down with { Version = 3, Reference = "TEST-RATE-3", ScopeLimit = 4, NetworkLimit = 2 };
        Assert.True(await Attempts(d, Proof(d, net3, up))); // exact counts retained, one newly authorized slot
        Assert.False(await Attempts(a, Proof(a, net3, up with { WindowSeconds = 60 })));
        Assert.False(await Attempts(a, Proof(a, net3, up with { ScopeLimit = 5 }))); // same version drift

        var scope = CampaignEconomicPublicationPolicy.ScopeHash(a.Scope, Budget(), ct);
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            var row = await db.Set<PromotionCouponRateScopeRow>().AsNoTracking().SingleAsync(x => x.ScopeFingerprint == scope, ct);
            Assert.Equal((3L, 4), (row.PolicyVersion, row.Admitted));
            var parts = await db.Set<PromotionCouponRatePartitionRow>().AsNoTracking().Where(x => x.ScopeFingerprint == scope).ToArrayAsync(ct);
            Assert.Equal(4, parts.Where(x => x.Dimension == 1).Sum(x => x.Admitted));
            Assert.Equal(4, parts.Where(x => x.Dimension == 2).Sum(x => x.Admitted));
            Assert.Equal(7, parts.Length);
            // Isolated fixture only: arrange a persisted previous-window state,
            // then let the actual primary clock open the next fixed interval.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE promotion.promotion_coupon_rate_scopes SET window_start_seconds=window_start_seconds-window_seconds
                WHERE scope_fingerprint={scope}
                """, ct);
        }
        var rotated = up with { Version = 4, Reference = "TEST-RATE-ROTATED", NetworkKeyFingerprint = new string('e', 64) };
        Assert.False(await Attempts(a, Proof(a, net1, rotated with { Version = 3, Reference = up.Reference })));
        Assert.True(await Attempts(a, Proof(a, net1, rotated)));
        Assert.False(await Attempts(b, Proof(b, net2, up))); // old key/version cannot reopen
        await using (var db = TerminalFixture.CreateContext(marketplace))
        {
            var row = await db.Set<PromotionCouponRateScopeRow>().AsNoTracking().SingleAsync(x => x.ScopeFingerprint == scope, ct);
            Assert.Equal((4L, 1), (row.PolicyVersion, row.Admitted));
            Assert.Equal(rotated.NetworkKeyFingerprint, row.NetworkKeyFingerprint);
            Assert.Equal(2, await db.Set<PromotionCouponRatePartitionRow>().CountAsync(x => x.ScopeFingerprint == scope, ct));
        }
    }
}
