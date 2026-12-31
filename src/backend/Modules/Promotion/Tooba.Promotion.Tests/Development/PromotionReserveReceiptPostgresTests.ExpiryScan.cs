using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Persistence;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Development;

public sealed partial class PromotionReserveReceiptPostgresTests
{
    private sealed record ExpiryResolver(ConnectionReference Route, string Connection) : IDatabaseConnectionResolver
    {
        public string Resolve(ConnectionReference reference) => reference == Route ? Connection
            : throw new InvalidOperationException("TEST-ONLY: foreign connection route.");
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task V10_expiry_scan_is_scope_bounded_primary_keyset_and_does_not_mutate(bool marketplace)
    {
        RequireContainer();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var f = new Scenario(marketplace);
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(f.Scope, Budget(), token);
        var foreign = CampaignEconomicPublicationPolicy.ScopeHash(f.Scope with { StoreId = Guid.NewGuid() }, Budget(), token);
        var overdue = f.Now.AddMinutes(-10);
        var fingerprint = new string('a', 64);
        await using var db = TerminalFixture.CreateContext(marketplace);
        // Scan hints need no owner proof. Seed 101 old headers only, one future and one foreign.
        // A real terminal writer would reject any of these incomplete claims without demand/member evidence.
        async Task Seed(string scope, DateTimeOffset expiry, int count)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO promotion.promotion_claims
                    (claim_id,scope_fingerprint,actor_user_id,customer_id,cart_id,cart_version,checkout_id,order_intent_id,
                     plan_id,accepted_fingerprint,policy_version,policy_fingerprint,generation,currency,currency_scale,status,
                     version,accepted_from,created_at,expires_at)
                SELECT gen_random_uuid(),{scope},{f.Subject.ActorUserId},{f.Subject.CustomerId},gen_random_uuid(),1,
                    gen_random_uuid(),gen_random_uuid(),{fingerprint},{fingerprint},1,{fingerprint},1,'IRR',0,'reserved',1,
                    {expiry.AddMinutes(-2)},{expiry.AddMinutes(-1)},{expiry}
                FROM generate_series(1,{count})
                """, token);
        }
        await Seed(ns, overdue, 101);
        await Seed(ns, f.Now.AddHours(1), 1);
        await Seed(foreign, overdue, 1);
        var options = new DbContextOptionsBuilder<PromotionDbContext>();
        var connection = TerminalFixture.Connection(marketplace);
        ToobaNpgsql.ConfigureModuleContext(options, connection, PromotionDbContext.Schema, typeof(PromotionDbContext));
        var resolver = new ExpiryResolver(f.CommerceAccessor.Current!.DatabaseConnectionReference, connection);
        var scanner = new PromotionExpiryScanner(options.Options, resolver, f.CommerceAccessor, f.StoreAccessor, new User(null));
        var first = Assert.IsType<PromotionExpiryPage>(await scanner.ScanAsync(f.Scope, null, 100, Budget(), token));
        Assert.Equal(100, first.Candidates.Count);
        Assert.NotNull(first.Next);
        Assert.All(first.Candidates, x => { Assert.Equal(overdue, x.Target.ExpiresAt); Assert.Equal(f.Scope, x.Target.Scope); });
        var second = Assert.IsType<PromotionExpiryPage>(await scanner.ScanAsync(f.Scope, first.Next, 100, Budget(), token));
        var last = Assert.Single(second.Candidates);
        Assert.Null(second.Next); // wrap after the last page; denied early rows do not starve later ones
        Assert.DoesNotContain(first.Candidates, x => x.ClaimId == last.ClaimId);
        Assert.Null(await scanner.ScanAsync(f.Scope, null, 101, Budget(), token));
        Assert.Null(await scanner.ScanAsync(f.Scope, first.Next! with { Scope = f.Scope with { StoreId = Guid.NewGuid() } },
            100, Budget(), token));
        var interactive = new PromotionExpiryScanner(options.Options, resolver, f.CommerceAccessor, f.StoreAccessor, f.Actor);
        Assert.Null(await interactive.ScanAsync(f.Scope, null, 100, Budget(), token));
        Assert.Equal(102, await db.Set<PromotionClaimRow>().CountAsync(x => x.ScopeFingerprint == ns && x.Status == "reserved", token));
        Assert.Equal(1, await db.Set<PromotionClaimRow>().CountAsync(x => x.ScopeFingerprint == foreign && x.Status == "reserved", token));
        Assert.Equal(0, await db.Set<PromotionOperationReceiptRow>().CountAsync(x => x.TrustedNamespace == ns, token));
    }
}
