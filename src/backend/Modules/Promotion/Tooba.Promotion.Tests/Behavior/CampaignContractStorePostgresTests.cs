using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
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
            Skip = "Requires explicit owner approval for an isolated DEV fixture transaction that is rolled back.";
    }
}

public sealed partial class CampaignContractStoreTests
{
    // Reuses the existing lifecycle assertions against real PostgreSQL; foreign reference
    // facts remain controlled as in the original test. Host owner-provider coverage is separate.
    // The store borrows this registered workspace transaction, so every lifecycle write stays
    // uncommitted and the fixture is removed by rollback without touching immutability guards.
    [S12LifecyclePostgresTheory]
    [InlineData("tooba_alpha")]
    [InlineData("tooba_marketplace")]
    public async Task S12_Postgres_lifecycle_freeze_rollback_recovery_and_supersession(string database)
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var connectionString = await VerifyS12LifecycleTargetAsync(database);
        var fault = new S12FreezeFault();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        var builder = new DbContextOptionsBuilder<PromotionDbContext>();
        builder.UseNpgsql(connection, contextOwnsConnection: false, npgsql =>
        {
            npgsql.MigrationsHistoryTable("__ef_migrations_history", PromotionDbContext.Schema);
            npgsql.MigrationsAssembly(typeof(PromotionDbContext).Assembly.GetName().Name);
        });
        builder.UseSnakeCaseNamingConvention();
        builder.EnableSensitiveDataLogging(false);
        builder.EnableDetailedErrors(false);
        builder.AddInterceptors(fault);
        var campaign = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var offer = Guid.NewGuid();
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            await CheckLifecycleAsync(builder.Options, campaign, seller, offer,
                new S12LifecycleCommerce(database), fault, tx);
        }
        finally
        {
            fault.Armed = false;
            await tx.RollbackAsync();
        }
        await using var verify = new PromotionDbContext(builder.Options);
        Assert.False(await verify.Set<CommercialCampaign>().AnyAsync(x => x.CampaignId == campaign));
        Assert.False(await verify.Set<CampaignContractRevision>().AnyAsync(x => x.CampaignId == campaign));
        Assert.False(await verify.Promotions.AnyAsync(x => x.CampaignId == campaign));
        Assert.False(await verify.Set<CampaignRewardSnapshot>().AnyAsync(x => x.CampaignId == campaign));
    }

    private static async Task<PromotionDbContext> OpenLifecycleContextAsync(
        DbContextOptions<PromotionDbContext> options, DbTransaction? outer)
    {
        var context = new PromotionDbContext(options);
        if (outer is not null)
        {
            await context.Database.UseTransactionAsync(outer);
            context.ActiveCampaignWorkspaceTransaction = context.Database.CurrentTransaction;
        }
        return context;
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
        public bool RecoveryRejection { get; set; }
        public bool RewardInsert { get; set; }

        private void RejectArmedWrite(DbCommand command)
        {
            // Fail after the real eligibility inserts/copy but before reward insertion,
            // or at the original S12 member-copy boundary.
            var insert = RewardInsert ? "INSERT INTO promotion.campaign_reward_snapshots"
                : "INSERT INTO promotion.eligibility_members";
            if (!Armed || !command.CommandText.Contains(insert, StringComparison.OrdinalIgnoreCase)) return;
            Armed = false;
            if (RecoveryRejection) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            throw new S12FreezeFaultException();
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            RejectArmedWrite(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            RejectArmedWrite(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static async Task CheckLifecycleAsync(DbContextOptions<PromotionDbContext> options,
        Guid campaignId, Guid seller, Guid offer, ICurrentCommerceContext commerce,
        S12FreezeFault? freezeFault = null, DbTransaction? outer = null)
    {
        await using var db = await OpenLifecycleContextAsync(options, outer);
        var version = await SeedRecoveryRuleAsync(db, campaignId, seller, offer);
        var store = Store(db, new Facts(), commerce: commerce);
        var scope = new PromotionCampaignScope(campaignId, seller);

        var draft = await store.SaveDraftAsync(scope, 1, "Lifecycle", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        var revisionId = draft.RevisionId!.Value;
        if (freezeFault is not null)
        {
            // The store, not the test, must restore its borrowed transaction on failure.
            freezeFault.Armed = true;
            await Assert.ThrowsAsync<S12FreezeFaultException>(() =>
                store.TransitionAsync(scope, 2, revisionId, "confirmed", "injected fixture fault", null, default));
            Assert.False(freezeFault.Armed);
            await using var rolledBack = await OpenLifecycleContextAsync(options, outer);
            Assert.Equal("draft", (await rolledBack.Set<CampaignContractRevision>().AsNoTracking()
                .SingleAsync(x => x.RevisionId == revisionId)).Lifecycle);
            Assert.Equal(2, (await rolledBack.Set<CommercialCampaign>().AsNoTracking()
                .SingleAsync(x => x.CampaignId == campaignId)).Revision);
            Assert.False(await rolledBack.Set<EligibilityHeader>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rolledBack.Set<EligibilityRule>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rolledBack.Set<EligibilityMember>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rolledBack.Set<CampaignRewardSnapshot>().AnyAsync(x => x.RevisionId == revisionId));

            freezeFault.RewardInsert = true;
            freezeFault.Armed = true;
            // EF SaveChanges wraps the interceptor failure; assert the exact injected cause.
            var rewardFault = await Assert.ThrowsAsync<DbUpdateException>(() =>
                store.TransitionAsync(scope, 2, revisionId, "confirmed", "reward fixture fault", null, default));
            Assert.IsType<S12FreezeFaultException>(rewardFault.InnerException);
            Assert.False(freezeFault.Armed);
            freezeFault.RewardInsert = false;
            await using var rewardRollback = await OpenLifecycleContextAsync(options, outer);
            Assert.Equal("draft", (await rewardRollback.Set<CampaignContractRevision>().AsNoTracking()
                .SingleAsync(x => x.RevisionId == revisionId)).Lifecycle);
            Assert.Equal(2, (await rewardRollback.Set<CommercialCampaign>().AsNoTracking()
                .SingleAsync(x => x.CampaignId == campaignId)).Revision);
            Assert.False(await rewardRollback.Set<EligibilityHeader>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rewardRollback.Set<EligibilityRule>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rewardRollback.Set<EligibilityMember>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await rewardRollback.Set<CampaignRewardSnapshot>().AnyAsync(x => x.RevisionId == revisionId));
            // Capture the fixture before confirmation. Rolling this back is the only
            // way to remove a confirmed S13 row without violating its immutable trigger/FK.
            Assert.NotNull(outer);
            await outer!.SaveAsync("s13_before_confirmation");
        }
        var confirmed = await store.TransitionAsync(scope, 2, revisionId, "confirmed", "ok", null, default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        Assert.NotNull(confirmed.Snapshot.ConfirmedAt);
        Assert.Equal(3, confirmed.Snapshot.CampaignRevision);
        await using (var fresh = await OpenLifecycleContextAsync(options, outer))
        {
            var reward = await fresh.Set<CampaignRewardSnapshot>().AsNoTracking().SingleAsync(x => x.RevisionId == revisionId);
            var terms = Assert.IsType<CampaignRewardSnapshotTerms>(CampaignRewardSnapshotCodec.Decode(reward));
            Assert.Equal(confirmed.Snapshot.TermsFingerprint, terms.TermsFingerprint);
            Assert.Equal(version, terms.PromotionVersionId);
            Assert.Equal(1000, terms.Document.Benefits.Single().PercentageBps);
            var actor = Guid.NewGuid();
            var edit = new CampaignCustomerEditScope(scope, actor);
            var grant = new CampaignCustomerDirectoryGrant(actor, campaignId, seller, "IR");
            var replay = await store.RecoverAsync(edit, grant, revisionId, 3, default);
            Assert.Equal("ALREADY_PRESENT", replay.Status);
            Assert.Null(replay.Reason);
            Assert.Equal(reward.PayloadHash, (await fresh.Set<CampaignRewardSnapshot>().AsNoTracking()
                .SingleAsync(x => x.RevisionId == revisionId)).PayloadHash);
        }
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

            // The real confirmation and reward replay above were verified. Recreate
            // only the pre-S12 historical source state in this rollback-only fixture:
            // first roll back the actual confirmation (never DELETE a frozen row),
            // then use the existing S11 domain transition/receipt without projections.
            await outer!.RollbackAsync("s13_before_confirmation");
            await outer.ReleaseAsync("s13_before_confirmation");
            db.ChangeTracker.Clear();
            var legacyCampaign = await db.Set<CommercialCampaign>().SingleAsync(x => x.CampaignId == campaignId);
            var legacyRevision = await db.Set<CampaignContractRevision>().SingleAsync(x => x.RevisionId == revisionId);
            var confirmedAt = confirmed.Snapshot.ConfirmedAt!.Value;
            legacyCampaign.BumpRevision(2, confirmedAt);
            legacyRevision.TransitionTo(CampaignContractLifecycles.Confirmed, confirmedAt);
            db.Add(CampaignContractTransition.Create(Guid.NewGuid(), revisionId, CampaignContractLifecycles.Draft,
                CampaignContractLifecycles.Confirmed, null, "legacy fixture", confirmedAt, legacyRevision.TermsFingerprint));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            Assert.False(await db.Set<CampaignRewardSnapshot>().AnyAsync(x => x.RevisionId == revisionId));
            Assert.False(await db.Set<EligibilityHeader>().AnyAsync(x => x.RevisionId == revisionId));
            // This rejection is deliberately a normal result, not an exception that forces the
            // outer owner to abort. The product must roll back its partial snapshot itself.
            freezeFault.RecoveryRejection = true;
            freezeFault.Armed = true;
            Assert.Equal("RECONFIRM_REQUIRED", (await store.RecoverAsync(edit, grant, revisionId, 3, default)).Status);
            Assert.False(freezeFault.Armed);
            freezeFault.RecoveryRejection = false;
            await using (var rejected = await OpenLifecycleContextAsync(options, outer))
            {
                Assert.False(await rejected.Set<EligibilityHeader>().AnyAsync(x => x.RevisionId == revisionId));
                Assert.False(await rejected.Set<EligibilityRule>().AnyAsync(x => x.RevisionId == revisionId));
                Assert.False(await rejected.Set<EligibilityMember>().AnyAsync(x => x.RevisionId == revisionId));
                Assert.Equal("confirmed", (await rejected.Set<CampaignContractRevision>().AsNoTracking()
                    .SingleAsync(x => x.RevisionId == revisionId)).Lifecycle);
            }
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
            await using var independent = await OpenLifecycleContextAsync(options, outer);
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
