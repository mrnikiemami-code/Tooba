using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

// xUnit v2 discovery-time skip, without a new test package/dependency.
public sealed class S12LifecyclePostgresTheoryAttribute : TheoryAttribute
{
    public S12LifecyclePostgresTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("TOOBA_S12_LIFECYCLE_OPT_IN") != "CONFIRMED_DEV_FIXTURE")
            Skip = "Requires explicit owner approval for an isolated committed DEV fixture and exact cleanup.";
    }
}

public sealed partial class CampaignContractStoreTests
{
    // Reuses the existing lifecycle assertions against real PostgreSQL; foreign reference
    // facts remain controlled as in the original test. Host owner-provider coverage is separate.
    // The store owns/commits its transactions, so this narrowly scoped fixture uses fresh
    // synthetic IDs and a crash-recovery journal instead of suppressing a real commit.
    [S12LifecyclePostgresTheory]
    [InlineData("tooba_alpha")]
    [InlineData("tooba_marketplace")]
    public async Task S12_Postgres_lifecycle_freeze_rollback_recovery_and_supersession(string database)
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var connection = await VerifyS12LifecycleTargetAsync(database);
        var fault = new S12FreezeFault();
        var builder = new DbContextOptionsBuilder<PromotionDbContext>();
        ToobaNpgsql.ConfigureModuleContext(builder, connection, PromotionDbContext.Schema, typeof(PromotionDbContext));
        builder.AddInterceptors(fault);
        var options = builder.Options;
        var campaign = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var offer = Guid.NewGuid();
        var journal = Path.Combine(Path.GetTempPath(), $"tooba-s12-lifecycle-{database}.json");
        // Do not overwrite an unresolved journal from an interrupted previous execution.
        await using (var recovery = new FileStream(journal, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            await JsonSerializer.SerializeAsync(recovery, new { database, campaign, seller, offer });
            await recovery.FlushAsync();
            recovery.Flush(flushToDisk: true);
        }
        try
        {
            await CheckLifecycleAsync(options, campaign, seller, offer, new S12LifecycleCommerce(database), fault);
        }
        finally
        {
            fault.Armed = false;
            await using var db = new PromotionDbContext(options);
            await using (var tx = await db.Database.BeginTransactionAsync())
            {
                var owner = await db.Set<CommercialCampaign>().AsNoTracking()
                    .SingleOrDefaultAsync(x => x.CampaignId == campaign);
                if (owner is not null) Assert.Equal(seller, owner.SellerPartyId);
                var ruleIds = await db.Promotions.Where(x => x.CampaignId == campaign)
                    .Select(x => x.PromotionId).ToArrayAsync();
                var versionIds = await db.Set<PromotionVersion>().Where(x => ruleIds.Contains(x.PromotionId))
                    .Select(x => x.PromotionVersionId).ToArrayAsync();
                // All deletes are rooted in the single generated campaign ID. FK cascades
                // remove only its own contract children, frozen rules and memberships.
                await db.Set<CampaignContractRevision>().Where(x => x.CampaignId == campaign).ExecuteDeleteAsync();
                // The parent-node FK is restrictive: remove child depths first.
                var depths = await db.Set<PromotionConditionNode>().Where(x => versionIds.Contains(x.PromotionVersionId))
                    .Select(x => x.Depth).Distinct().OrderByDescending(x => x).ToArrayAsync();
                foreach (var depth in depths)
                    await db.Set<PromotionConditionNode>().Where(x => versionIds.Contains(x.PromotionVersionId) && x.Depth == depth)
                        .ExecuteDeleteAsync();
                await db.Set<PromotionVersion>().Where(x => versionIds.Contains(x.PromotionVersionId)).ExecuteDeleteAsync();
                await db.Promotions.Where(x => x.CampaignId == campaign).ExecuteDeleteAsync();
                await db.Set<CommercialCampaign>().Where(x => x.CampaignId == campaign && x.SellerPartyId == seller).ExecuteDeleteAsync();
                await tx.CommitAsync();
            }
            Assert.False(await db.Set<CommercialCampaign>().AnyAsync(x => x.CampaignId == campaign));
            Assert.False(await db.Set<CampaignContractRevision>().AnyAsync(x => x.CampaignId == campaign));
            Assert.False(await db.Promotions.AnyAsync(x => x.CampaignId == campaign));
            File.Delete(journal); // Only after exact cleanup succeeds; retained on interruption/failure.
        }
    }

    private static async Task<string> VerifyS12LifecycleTargetAsync(string database)
    {
        static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value : throw new InvalidOperationException("Missing owner-approved DEV setting: " + name);
        Assert.Contains(database, new[] { "tooba_alpha", "tooba_marketplace" });
        var prefix = database == "tooba_alpha" ? "TOOBA_S06_AUTH_ALPHA" : "TOOBA_S06_AUTH_MARKETPLACE";
        var cs = new NpgsqlConnectionStringBuilder(Env(prefix + "_CONNECTION"));
        Assert.Equal(database, cs.Database);
        Assert.Equal(int.Parse(Env("TOOBA_S06_AUTH_PG_PORT")), cs.Port);
        Assert.True(cs.Host is "127.0.0.1" or "localhost" or "::1");
        cs.Pooling = false;
        cs.ApplicationName = "tooba-s12-lifecycle-fixture";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT current_database(), current_setting('transaction_read_only'), system_identifier::text FROM pg_control_system()", connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(database, reader.GetString(0));
        Assert.Equal("off", reader.GetString(1));
        Assert.Equal(Env("TOOBA_S06_AUTH_PG_SYSTEM_ID"), reader.GetString(2));
        return cs.ConnectionString;
    }

    private sealed class S12LifecycleCommerce : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; }
        public S12LifecycleCommerce(string database)
        {
            var marketplace = database == "tooba_marketplace";
            var reference = new ConnectionReference(marketplace ? "marketplace" : "tenant-alpha");
            Current = new(new(marketplace ? ToobaEdition.Marketplace : ToobaEdition.SingleStore, "s12-fixture"),
                marketplace ? null : new TenantContext(new("store-alpha"), TenantStatus.Active, reference,
                    null, null, null, "alpha.localhost", null), reference, "s12-fixture");
        }
    }

    private sealed class S12FreezeFaultException : Exception { }

    private sealed class S12FreezeFault : DbCommandInterceptor
    {
        public bool Armed { get; set; }
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            // Fail strictly after the real header/rule inserts and before the real member copy.
            if (Armed && command.CommandText.Contains("INSERT INTO promotion.eligibility_members", StringComparison.OrdinalIgnoreCase))
            {
                Armed = false;
                throw new S12FreezeFaultException();
            }
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static async Task CheckLifecycleAsync(DbContextOptions<PromotionDbContext> options,
        Guid campaignId, Guid seller, Guid offer, ICurrentCommerceContext commerce,
        S12FreezeFault? freezeFault = null)
    {
        await using var db = new PromotionDbContext(options);
        var version = await SeedRecoveryRuleAsync(db, campaignId, seller, offer);
        var store = Store(db, new Facts(), commerce: commerce);
        var scope = new PromotionCampaignScope(campaignId, seller);

        var draft = await store.SaveDraftAsync(scope, 1, "Lifecycle", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        var revisionId = draft.RevisionId!.Value;
        if (freezeFault is not null)
        {
            freezeFault.Armed = true;
            await Assert.ThrowsAsync<S12FreezeFaultException>(() =>
                store.TransitionAsync(scope, 2, revisionId, "confirmed", "injected fixture fault", null, default));
            Assert.False(freezeFault.Armed);
            await using var rolledBack = new PromotionDbContext(options);
            Assert.Equal("draft", (await rolledBack.Set<CampaignContractRevision>().AsNoTracking()
                .SingleAsync(x => x.RevisionId == revisionId)).Lifecycle);
            Assert.Equal(2, (await rolledBack.Set<CommercialCampaign>().AsNoTracking()
                .SingleAsync(x => x.CampaignId == campaignId)).Revision);
            Assert.False(await rolledBack.Set<EligibilityHeader>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rolledBack.Set<EligibilityRule>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rolledBack.Set<EligibilityMember>().AnyAsync(x => x.RevisionId == revisionId));
        }
        var confirmed = await store.TransitionAsync(scope, 2, revisionId, "confirmed", "ok", null, default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        Assert.NotNull(confirmed.Snapshot.ConfirmedAt);
        Assert.Equal(3, confirmed.Snapshot.CampaignRevision);
        var frozen = await db.Set<EligibilityHeader>().AsNoTracking().SingleAsync(x => x.RevisionId == revisionId);
        Assert.Equal(1, frozen.RuleCount);
        Assert.Equal((await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId)).TermsFingerprint, frozen.TermsFingerprint);
        if (freezeFault is not null)
        {
            var original = await db.Set<EligibilityRule>().AsNoTracking().SingleAsync(x => x.RevisionId == revisionId);
            var originalMember = await db.Set<EligibilityMember>().AsNoTracking().SingleAsync(x => x.RevisionId == revisionId);
            Assert.Equal(offer, originalMember.ReferenceId);
            var actor = Guid.NewGuid();
            var edit = new CampaignCustomerEditScope(scope, actor);
            var grant = new CampaignCustomerDirectoryGrant(actor, campaignId, seller, "IR");
            // Only the generated fixture is changed to reproduce a historical missing snapshot.
            await RemoveSnapshotForLegacyFixtureAsync(db, revisionId);
            Assert.Equal("RECOVERED", (await store.RecoverAsync(edit, grant, revisionId, 3, default)).Status);
            Assert.Equal("ALREADY_PRESENT", (await store.RecoverAsync(edit, grant, revisionId, 3, default)).Status);
            var recovered = await db.Set<EligibilityRule>().AsNoTracking().SingleAsync(x => x.RevisionId == revisionId);
            var recoveredMember = await db.Set<EligibilityMember>().AsNoTracking().SingleAsync(x => x.RevisionId == revisionId);
            Assert.Equal(original.Payload, recovered.Payload);
            Assert.Equal(originalMember.SelectionSetId, recoveredMember.SelectionSetId);
            Assert.Equal(offer, recoveredMember.ReferenceId);
        }
        var published = await store.TransitionAsync(scope, 3, revisionId, "published", null, null, default);
        Assert.Equal("published", published.Snapshot.Lifecycle);
        Assert.NotNull(published.Snapshot.PublishedAt);
        var active = await store.TransitionAsync(scope, 4, revisionId, "active", null, null, default);
        Assert.Equal("active", active.Snapshot.Lifecycle);
        Assert.NotNull(active.Snapshot.ActivatedAt);
        Assert.Equal(5, active.Snapshot.CampaignRevision);

        var line = new EligibilityPurchase(Guid.NewGuid(), offer, seller, Guid.NewGuid(), Guid.NewGuid(),
            1, 100, 100, null);
        var facts = new EligibilityFacts("IR", "IRR", null, true, [line],
            new Dictionary<Guid, IReadOnlySet<Guid>>(), new Dictionary<Guid, PromotionProductQuantityOperands>(),
            new Dictionary<Guid, EligibilityHistory>(), new Dictionary<Guid, IReadOnlySet<string>>(), null);
        async Task<IReadOnlyList<EligibilityDecision>> ReadFreshAsync()
        {
            await using var independent = new PromotionDbContext(options);
            var reader = new CampaignEligibilitySnapshotReader(independent, commerce, new FixedClock(),
                new LifecycleNoAudience());
            return independent.Database.IsRelational()
                ? await reader.ReadBatchAsync([new(revisionId, frozen.TermsFingerprint, "Marketplace", facts, null)], default)
                : await reader.DiscoverAndReadAsync(facts, "Marketplace", null, default);
        }
        var eligibility = Assert.Single(await ReadFreshAsync());
        Assert.True(eligibility.Eligible);
        Assert.Equal(version, eligibility.VersionId);
        Assert.Equal(line.LineId, Assert.Single(eligibility.Lines));

        // Reopen the actual persisted document, retaining its benefit, plan and allocation IDs.
        // The successor must allocate physical IDs internally, not rely on clients inventing new IDs.
        var reopened = await store.GetAsync(scope, default);
        var priorDocument = reopened.Document!;
        var edited = priorDocument with
        {
            Benefits = [priorDocument.Benefits.Single() with { PercentageBps = 2000 }],
        };
        var next = await store.SaveDraftAsync(scope, 5, "Lifecycle v2", Now.AddMinutes(-1), null, "IR",
            edited, default);
        Assert.NotEqual(revisionId, next.RevisionId);
        Assert.Equal(2, next.RevisionNumber);
        Assert.Equal("draft", next.Lifecycle);
        Assert.Equal(2000, next.Document!.Benefits.Single().PercentageBps);
        Assert.NotEqual(priorDocument.Benefits.Single().BenefitId, next.Document.Benefits.Single().BenefitId);
        Assert.NotEqual(priorDocument.FundingPlans.Single().PlanId, next.Document.FundingPlans.Single().PlanId);
        Assert.NotEqual(priorDocument.FundingPlans.Single().Allocations.Single().AllocationId,
            next.Document.FundingPlans.Single().Allocations.Single().AllocationId);
        Assert.Equal(1000, (await db.Set<CampaignBenefit>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId)).PercentageBps);

        var previous = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId);
        Assert.Equal("superseded", previous.Lifecycle);
        Assert.NotNull(previous.SupersededAt);
        var transition = await db.Set<CampaignContractTransition>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId && x.ToStatus == "superseded");
        Assert.Equal("active", transition.FromStatus);
        Assert.Equal("superseded_by_revision_2", transition.Reason);
        Assert.Equal(previous.TermsFingerprint, transition.TermsFingerprint);
        Assert.Empty(await ReadFreshAsync());
    }

    private sealed class LifecycleNoAudience : IAudienceMembershipBatch
    {
        public Task<IReadOnlyDictionary<AudienceProbe, bool?>> ProbeBatchAsync(
            IReadOnlyCollection<AudienceProbe> probes, Guid customerUserId, CancellationToken token) =>
            throw new InvalidOperationException("Untargeted lifecycle fixture does not require audience probes.");
    }

}
