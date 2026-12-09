using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Application.Assignments.Bulk;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Order.Contracts.Admin;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

// Same explicit DEV preflight variables as the existing Promotion provider harness.
// Skipped offline is NOT_RUN, never provider acceptance.
public sealed class AudienceProviderFactAttribute : FactAttribute
{
    public AudienceProviderFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_OPT_IN") != "CONFIRMED_DEV")
            Skip = "Explicit confirmed DEV provider opt-in required.";
    }
}

// Real CustomerAudience persistence, controlled synthetic Order stream and scope only.
// Does not prove actual Order provider, HTTP, permissions or current StoreContext registry.
public sealed partial class AudienceBulkProviderTests(ITestOutputHelper output)
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly string Fingerprint = new('A', 64);
    private static readonly GridQueryRequest Filter = new(1, 20, null, [], []);
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public Task Stage_confirm_and_replay_15000() => ScaleAsync(15_000);

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public Task Stage_confirm_and_replay_500000() => ScaleAsync(500_000);

    private async Task ScaleAsync(int count)
    {
        await using var f = await Fixture.CreateAsync(count);
        using var process = Process.GetCurrentProcess();
        var timer = Stopwatch.StartNew();
        var commands = f.Probe.Count;
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var expected = await f.Preview.PreviewAsync(request, Ct);
        Assert.Equal(count, expected.MatchedCount);
        output.WriteLine($"preview {count}: {timer.ElapsedMilliseconds} ms; SQL commands={f.Probe.Count - commands}");
        commands = f.Probe.Count;
        timer.Restart();
        var identity = await f.PrepareAsync(request, expected);
        output.WriteLine($"stage {count}: {timer.ElapsedMilliseconds} ms; SQL commands={f.Probe.Count - commands}");
        await using var reader = f.Open();
        Assert.Equal(count, await reader.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));
        Assert.Equal(0, await f.Periods(reader).CountAsync());
        if (count == 15_000)
        {
            f.Directory.DeniedUserId = Id(count);
            await Assert.ThrowsAsync<ContractOperationException>(() => f.Commit.CommitAsync(identity, 1, Filter, Ct));
            Assert.Equal(0, await f.Periods(reader).CountAsync());
            Assert.Equal(count, await reader.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));
            f.Directory.DeniedUserId = null;
        }
        // Exercise sub-microsecond clock precision on both real PostgreSQL scale paths.
        f.AdvanceClock(TimeSpan.FromTicks(7));
        var streams = f.Directory.MatchingStreamCalls;
        var batches = f.Directory.AdmissionBatchCalls;
        timer.Restart();
        commands = f.Probe.Count;
        AudienceBulkReceipt receipt;
        f.Probe.ResetFailure();
        try { receipt = await f.Commit.CommitAsync(identity, 1, Filter, Ct); }
        catch (PostgresException ex) when (ex.SqlState == "53200")
        {
            // The failed owner transaction has already been disposed. Prove that no
            // membership or terminal receipt survived; leave the original failure visible.
            var failedPhase = f.Probe.LastFailure;
            output.WriteLine("resource failure SQL phase: " + failedPhase);
            await using var rollbackReader = f.Open();
            Assert.Equal(0, await f.States(rollbackReader).CountAsync());
            Assert.Equal(0, await f.Periods(rollbackReader).CountAsync());
            Assert.Equal(count, await rollbackReader.Set<AudienceBulkStagedCustomer>()
                .CountAsync(x => x.OperationId == identity.OperationId));
            var pending = await rollbackReader.Set<AudienceBulkOperation>().AsNoTracking()
                .SingleAsync(x => x.OperationId == identity.OperationId);
            Assert.Equal(AudienceBulkOperationStatus.Prepared, pending.Status);
            Assert.Equal(1L, pending.Revision);
            Assert.Null(pending.ChangedCount);
            Assert.Null(pending.FinishedAt);
            output.WriteLine("53200 rollback verified: no states/periods/receipt; exact stage retained.");
            throw;
        }
        finally
        {
            process.Refresh();
            output.WriteLine($"confirm attempt {count}: {timer.ElapsedMilliseconds} ms; SQL commands={f.Probe.Count - commands}; process peak working set bytes={process.PeakWorkingSet64}; managed heap bytes={GC.GetTotalMemory(false)}");
            if (f.Probe.LastFailure is { } failure) output.WriteLine("confirm failed SQL phase: " + failure);
        }
        var confirmCommands = f.Probe.Count - commands;
        output.WriteLine($"confirm {count}: {timer.ElapsedMilliseconds} ms; SQL commands={confirmCommands}");
        Assert.InRange(confirmCommands, 1, 30);
        Assert.Equal(count, receipt.ChangedCount);
        Assert.Equal(0L, receipt.CommittedAt.Ticks % 10);
        Assert.Equal(streams + 1, f.Directory.MatchingStreamCalls);
        Assert.Equal(batches, f.Directory.AdmissionBatchCalls);
        timer.Restart();
        commands = f.Probe.Count;
        Assert.Equal(count, await f.States(reader).CountAsync());
        Assert.Equal(count, await f.States(reader).CountAsync(x => x.Revision == 1));
        Assert.Equal(0, await reader.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == identity.OperationId));
        var op = await reader.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == identity.OperationId);
        Assert.Equal(receipt, op.ReadReceipt());

        // Independent ordered SQL stream, not a generated-series anti-join with stale estimates.
        // Check every ID, revision (via the state FK and exact state count), UUID version/variant and owner reference.
        var seen = 0;
        var history = f.Periods(reader).OrderBy(x => x.CustomerUserId)
            .Select(x => new { x.CustomerUserId, x.Id, x.ReferenceId, x.To, x.Kind }).AsAsyncEnumerable();
        await foreach (var row in history.WithCancellation(Ct))
        {
            Assert.Equal(Id(++seen), row.CustomerUserId);
            Assert.Equal(f.Group!.Value, row.ReferenceId);
            Assert.Equal(AudienceReferenceKind.CustomerGroup, row.Kind);
            Assert.Null(row.To);
            var uuid = row.Id.ToString("N");
            Assert.Equal('7', uuid[12]);
            Assert.Contains(uuid[16], "89ab");
        }
        Assert.Equal(count, seen);
        process.Refresh();
        output.WriteLine($"independent reread {count}: {timer.ElapsedMilliseconds} ms; SQL commands={f.Probe.Count - commands}; process peak working set bytes={process.PeakWorkingSet64}; managed heap bytes={GC.GetTotalMemory(false)}");
        streams = f.Directory.MatchingStreamCalls;
        Assert.Equal(receipt, await f.Commit.CommitAsync(identity, 1, Filter, Ct));
        Assert.Equal(streams, f.Directory.MatchingStreamCalls);

        // The actual owner member-directory must not do one Order query per 200 members
        // for a large reference. Validate its exact total and final page with an admitted ID removed.
        var members = new AudienceMemberDirectory(reader, f.GuardForTest, f.Directory);
        f.Directory.DeniedUserId = Id(count);
        var selectedStreams = f.Directory.SelectedStreamCalls;
        commands = f.Probe.Count;
        timer.Restart();
        var lastPage = await members.ListAsync(f.Scope, AudienceReferenceKind.CustomerGroup,
            f.Group!.Value, null, count / 20, 20, Ct);
        Assert.Equal(count - 1, lastPage.TotalCount);
        Assert.Equal(19, lastPage.Rows.Count);
        Assert.Equal(Id(count - 19), lastPage.Rows[0].CustomerUserId);
        Assert.Equal(Id(count - 1), lastPage.Rows[^1].CustomerUserId);
        Assert.All(lastPage.Rows, row => Assert.Equal(1L, row.Revision));
        Assert.Equal(streams + 1, f.Directory.MatchingStreamCalls);
        Assert.Equal(selectedStreams, f.Directory.SelectedStreamCalls);
        Assert.InRange(f.Probe.Count - commands, 1, 10);
        output.WriteLine($"large member page {count}: {timer.ElapsedMilliseconds} ms; SQL commands={f.Probe.Count - commands}; exact admitted total={lastPage.TotalCount}");
        f.Directory.DeniedUserId = null;
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Four_actions_match_explicit_domain_path_and_preserve_history()
    {
        await using var bulk = await Fixture.CreateAsync(3);
        await using var ordinary = await Fixture.CreateAsync(3);
        var actions = new[] {
            (AudienceAssignmentAction.SetLevel, bulk.Level, ordinary.Level),
            (AudienceAssignmentAction.SetLevel, bulk.Level, ordinary.Level),
            (AudienceAssignmentAction.SetLevel, bulk.OtherLevel, ordinary.OtherLevel),
            (AudienceAssignmentAction.AddGroup, bulk.Group, ordinary.Group),
            (AudienceAssignmentAction.AddGroup, bulk.OtherGroup, ordinary.OtherGroup),
            (AudienceAssignmentAction.RemoveGroup, bulk.Group, ordinary.Group),
            (AudienceAssignmentAction.RemoveGroup, bulk.Group, ordinary.Group),
            (AudienceAssignmentAction.ClearLevel, (Guid?)null, (Guid?)null)
        };
        var versions = Enumerable.Range(1, 3).Select(i => new AudienceCustomerRevision(Id(i), 0)).ToArray();
        foreach (var (action, bulkTarget, ordinaryTarget) in actions)
        {
            var request = bulk.Request(action, bulkTarget);
            var id = await bulk.PrepareAsync(request, await bulk.Preview.PreviewAsync(request, Ct));
            var actual = await bulk.Commit.CommitAsync(id, 1, Filter, Ct);
            var expected = await ordinary.Assign.ApplyAsync(ordinary.Scope, ordinary.Actor, action, ordinaryTarget, versions, Ct);
            Assert.Equal(expected.ChangedCount, actual.ChangedCount);
            versions = expected.Customers.ToArray();
            await using var br = bulk.Open();
            await using var er = ordinary.Open();
            Assert.Equal(await ordinary.ProjectStates(er), await bulk.ProjectStates(br));
            Assert.Equal(await ordinary.ProjectHistory(er), await bulk.ProjectHistory(br));
        }
        await using var r = bulk.Open();
        Assert.Equal(3, await bulk.Periods(r).CountAsync(x => x.To == null && x.ReferenceId == bulk.OtherGroup));
        Assert.Equal(12, await bulk.Periods(r).CountAsync());
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Stale_last_revision_rejects_entire_confirmation_and_preserves_stage()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var id = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        await f.Assign.ApplyAsync(f.Scope, f.Actor, AudienceAssignmentAction.SetLevel, f.Level,
            [new(Id(201), 0)], Ct);
        await Assert.ThrowsAsync<ContractOperationException>(() => f.Commit.CommitAsync(id, 1, Filter, Ct));
        await using var r = f.Open();
        Assert.Equal(1, await f.States(r).CountAsync());
        Assert.Equal(1, await f.Periods(r).CountAsync());
        Assert.Equal(201, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == id.OperationId));
        Assert.Equal(AudienceBulkOperationStatus.Prepared, (await r.Set<AudienceBulkOperation>()
            .AsNoTracking().SingleAsync(x => x.OperationId == id.OperationId)).Status);
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Cancel_replay_and_expiry_cleanup_preserve_other_scope_and_receipt()
    {
        await using var f = await Fixture.CreateAsync(401);
        await using var other = await Fixture.CreateAsync(401);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var expected = await f.Preview.PreviewAsync(request, Ct);
        var cancelled = await f.PrepareAsync(request, expected);
        var cancel = await f.Lifecycle.CancelAsync(cancelled, 1, Ct);
        Assert.Equal(AudienceBulkOperationStatus.Cancelled, cancel.Status);
        Assert.Equal(cancel, await f.Lifecycle.CancelAsync(cancelled, 1, Ct));
        await Assert.ThrowsAsync<ContractOperationException>(() => f.Commit.CommitAsync(cancelled, 1, Filter, Ct));
        await Assert.ThrowsAsync<ContractOperationException>(() => f.Lifecycle.CancelAsync(cancelled with { Actor = Guid.NewGuid() }, 1, Ct));
        var success = await f.PrepareAsync(request, expected);
        var receipt = await f.Commit.CommitAsync(success, 1, Filter, Ct);
        var next = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        var foreignRequest = other.Request(AudienceAssignmentAction.AddGroup, other.Group);
        var foreign = await other.PrepareAsync(foreignRequest, await other.Preview.PreviewAsync(foreignRequest, Ct));
        Assert.Null(await f.Lifecycle.ExpireNextAsync(f.Scope, Ct));
        f.AdvanceClock(TimeSpan.FromHours(1));
        await Assert.ThrowsAsync<ContractOperationException>(() => f.Commit.CommitAsync(next, 1, Filter, Ct));
        await using var r = f.Open();
        foreach (var expectedRemoved in new[] { 200, 200, 1 })
        {
            var pass = await f.Lifecycle.ExpireNextAsync(f.Scope, Ct);
            Assert.NotNull(pass);
            Assert.Equal(next.OperationId, pass!.OperationId);
            Assert.Equal(expectedRemoved, pass.RemovedRows);
            Assert.Equal(expectedRemoved == 200 && await r.Set<AudienceBulkStagedCustomer>()
                .CountAsync(x => x.OperationId == next.OperationId) == 201, pass.Transitioned);
        }
        Assert.Null(await f.Lifecycle.ExpireNextAsync(f.Scope, Ct));
        Assert.Equal(401, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == foreign.OperationId));
        Assert.Equal(0, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == cancelled.OperationId || x.OperationId == next.OperationId));
        Assert.Equal(401, await f.Periods(r).CountAsync(x => x.To == null));
        Assert.Equal(receipt, await f.Commit.CommitAsync(success, 1, Filter, Ct));
        Assert.Equal(AudienceBulkOperationStatus.Expired, (await r.Set<AudienceBulkOperation>().AsNoTracking()
            .SingleAsync(x => x.OperationId == next.OperationId)).Status);
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public async Task Concurrent_confirmation_and_cancellation_have_one_terminal_outcome()
    {
        await using var f = await Fixture.CreateAsync(201);
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var id = await f.PrepareAsync(request, await f.Preview.PreviewAsync(request, Ct));
        await using var other = f.Open();
        async Task<bool> Attempt(Func<Task> work)
        {
            try { await work(); return true; }
            catch (ContractOperationException ex)
            {
                Assert.Equal("customer-audience.conflict", ex.Code);
                return false;
            }
        }
        var results = await Task.WhenAll(
            Attempt(async () => { await f.Commit.CommitAsync(id, 1, Filter, Ct); }),
            Attempt(async () => { await f.CreateLifecycle(other).CancelAsync(id, 1, Ct); }));
        Assert.Single(results.Where(x => x));
        await using var r = f.Open();
        var op = await r.Set<AudienceBulkOperation>().AsNoTracking().SingleAsync(x => x.OperationId == id.OperationId);
        Assert.Equal(results[0] ? AudienceBulkOperationStatus.Committed : AudienceBulkOperationStatus.Cancelled, op.Status);
        Assert.Equal(results[0] ? 201 : 0, await f.Periods(r).CountAsync());
        Assert.Equal(0, await r.Set<AudienceBulkStagedCustomer>().CountAsync(x => x.OperationId == id.OperationId));
        Assert.Equal(2L, op.Revision);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly DbContextOptions<CustomerAudienceDbContext> options;
        private readonly CustomerAudienceDbContext db;
        private readonly MutableClock clock = new();
        private readonly Commerce commerce;
        private readonly AudienceScopeGuard guard;
        public AudienceScope Scope { get; }
        public CommerceContext Context => commerce.Current;
        public IClock Clock => clock;
        public AudienceProviderProbe Probe { get; }
        public Guid Actor { get; } = Guid.NewGuid();
        public Guid? Level { get; } = Guid.NewGuid();
        public Guid? OtherLevel { get; } = Guid.NewGuid();
        public Guid? Group { get; } = Guid.NewGuid();
        public Guid? OtherGroup { get; } = Guid.NewGuid();
        public ControlledDirectory Directory { get; }
        public AudienceBulkPreviewDirectory Preview { get; }
        public AudienceBulkCommitDirectory Commit { get; }
        public AudienceAssignmentDirectory Assign { get; }
        public AudienceBulkLifecycleDirectory Lifecycle { get; }

        private Fixture(DbContextOptions<CustomerAudienceDbContext> options, string database, int count, AudienceProviderProbe probe)
        {
            this.options = options;
            Probe = probe;
            db = Open();
            // A unique private synthetic market key isolates all fixture rows, even in SingleStore.
            // This is not a real configured market or proof of actual market routing.
            Scope = new(database == "tooba_alpha" ? "store-alpha" : null, "T" + Guid.NewGuid().ToString("N")[..15], null);
            var connection = new ConnectionReference("fixture");
            var tenant = Scope.TenantId is { } t ? new TenantContext(new(t), TenantStatus.Active, connection,
                null, null, null, "fixture", null) : null;
            var context = new CommerceContext(new(tenant is null ? ToobaEdition.Marketplace : ToobaEdition.SingleStore, "fixture"),
                tenant, connection, "fixture");
            commerce = new Commerce(context);
            guard = new AudienceScopeGuard(commerce, new Store(new(Scope.Market, null, null)));
            Directory = new(count);
            Preview = new(db, guard, Directory, clock);
            Commit = new(db, guard, Directory, clock);
            Assign = new(db, guard, Directory, clock, new UuidV7IdGenerator());
            Lifecycle = CreateLifecycle(db);
        }

        public static async Task<Fixture> CreateAsync(int count)
        {
            var raw = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_CONNECTION");
            var expectedDb = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_DB");
            var expectedHost = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_HOST");
            var expectedPort = Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_PORT");
            if (Environment.GetEnvironmentVariable("TOOBA_CUSTOMER_PROVIDER_OPT_IN") != "CONFIRMED_DEV"
                || string.IsNullOrWhiteSpace(raw) || string.IsNullOrWhiteSpace(expectedHost)
                || expectedDb is not ("tooba_alpha" or "tooba_marketplace") || !int.TryParse(expectedPort, out var port))
                throw new InvalidOperationException("Explicit existing DEV database preflight required.");
            var cs = new NpgsqlConnectionStringBuilder(raw);
            if (cs.Database != expectedDb || cs.Host != expectedHost || cs.Port != port || cs.Host.Contains(','))
                throw new InvalidOperationException("Connection does not match confirmed DEV target.");
            var builder = new DbContextOptionsBuilder<CustomerAudienceDbContext>();
            var instrumentation = new AudienceProviderProbe();
            builder.AddInterceptors(instrumentation);
            ToobaNpgsql.ConfigureModuleContext(builder, cs.ConnectionString, CustomerAudienceDbContext.Schema, typeof(CustomerAudienceDbContext));
            await using (var probe = new CustomerAudienceDbContext(builder.Options))
            {
                Assert.Equal(expectedDb, await probe.Database.SqlQuery<string>($"""SELECT current_database()::text AS "Value" """).SingleAsync());
                var systemId = Environment.GetEnvironmentVariable("TOOBA_S08_PG_SYSTEM_ID");
                Assert.False(string.IsNullOrWhiteSpace(systemId));
                Assert.Equal(systemId, await probe.Database.SqlQuery<string>($"""SELECT system_identifier::text AS "Value" FROM pg_control_system()""").SingleAsync());
                Assert.True(await probe.Database.SqlQuery<bool>($"""SELECT has_database_privilege(current_user, current_database(), 'TEMP') AS "Value" """).SingleAsync());
                Assert.Contains("20261208080101_AddAudienceBulkOperations", await probe.Database.GetAppliedMigrationsAsync());
            }
            var f = new Fixture(builder.Options, expectedDb, count, instrumentation);
            try
            {
                foreach (var (id, kind, code) in new[] { (f.Level, AudienceReferenceKind.MembershipLevel, "L1"),
                    (f.OtherLevel, AudienceReferenceKind.MembershipLevel, "L2"),
                    (f.Group, AudienceReferenceKind.CustomerGroup, "G1"),
                    (f.OtherGroup, AudienceReferenceKind.CustomerGroup, "G2") })
                    f.db.Masters.Add(AudienceMaster.Create(id!.Value, f.Scope, kind, code,
                        [new(Guid.NewGuid(), code)], f.clock.UtcNow));
                await f.db.SaveChangesAsync();
                f.db.ChangeTracker.Clear();
                return f;
            }
            catch { await f.DisposeAsync(); throw; }
        }

        public CustomerAudienceDbContext Open() => new(options);
        public AudienceScopeGuard GuardForTest => guard;
        public AudienceBulkLifecycleDirectory CreateWorkerLifecycle() => new(db, guard, clock, commerce);
        public AudienceBulkLifecycleDirectory CreateLifecycle(CustomerAudienceDbContext c) => new(c, guard, clock, commerce);
        public AudienceBulkCommitDirectory CreateCommit(CustomerAudienceDbContext c) => new(c, guard, Directory, clock);
        public AudienceBulkLifecycleDirectory WorkerLifecycle => CreateWorkerLifecycle();
        public Microsoft.Extensions.Configuration.IConfiguration Configuration => new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        public void AdvanceClock(TimeSpan duration) => clock.UtcNow = clock.UtcNow.Add(duration);
        public PreviewAudienceBulkAssignmentQuery Request(AudienceAssignmentAction action, Guid? reference) =>
            new(Scope, Actor, action, reference, Filter);
        public async Task<AudienceBulkIdentity> PrepareAsync(PreviewAudienceBulkAssignmentQuery request, AudienceBulkPreview expected)
        {
            var key = Guid.NewGuid();
            var result = await Preview.PrepareAsync(request, key, expected, clock.UtcNow.AddHours(1), Ct);
            Assert.Equal(expected.MatchedCount, result.MatchedCount);
            return new(key, Scope, Actor, request.Action, request.ReferenceId, expected.TargetRevision,
                expected.QueryFingerprint, expected.SelectionFingerprint, expected.MatchedCount);
        }
        public IQueryable<AudienceAssignmentPeriod> Periods(CustomerAudienceDbContext c) =>
            c.Set<AudienceAssignmentPeriod>().AsNoTracking().Where(x => x.Market == Scope.Market && x.TenantKey == (Scope.TenantId ?? "") && x.SellerKey == Guid.Empty);
        public IQueryable<AudienceCustomerState> States(CustomerAudienceDbContext c) =>
            c.Set<AudienceCustomerState>().AsNoTracking().Where(x => x.Market == Scope.Market && x.TenantKey == (Scope.TenantId ?? "") && x.SellerKey == Guid.Empty);
        public async Task<string[]> ProjectStates(CustomerAudienceDbContext c) =>
            (await States(c).OrderBy(x => x.CustomerUserId).ToArrayAsync()).Select(x => $"{x.CustomerUserId}:{x.Revision}").ToArray();
        public async Task<string[]> ProjectHistory(CustomerAudienceDbContext c)
        {
            var rows = await Periods(c).ToArrayAsync();
            return rows.Select(x => $"{x.CustomerUserId}:{x.Kind}:{(x.ReferenceId == Level ? "L1" : x.ReferenceId == OtherLevel ? "L2" : x.ReferenceId == Group ? "G1" : "G2")}:{x.From:O}:{x.To:O}:{x.AssignedBy == Actor}:{x.EndedBy == Actor}")
                .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        }

        // Fixture cleanup is not a business transaction. Each bounded DELETE is
        // committed separately so a later failure cannot resurrect all previously removed rows.
        // Keep the operation/master keys until their dependent rows are gone.
        private const int CleanupBatchSize = 5_000;

        private static async Task DrainAsync<T>(IQueryable<T> owned, Func<Task<int>> deleteBatch, string phase = "staged")
            where T : class
        {
            var remaining = await owned.CountAsync();
            var initial = remaining;
            var batches = 0;
            var timer = Stopwatch.StartNew();
            try
            {
                while (remaining > 0)
                {
                    var deleted = await deleteBatch();
                    Assert.InRange(deleted, 1, Math.Min(remaining, CleanupBatchSize));
                    remaining -= deleted;
                    batches++;
                }
                Assert.False(await owned.AnyAsync());
                Console.WriteLine($"Fixture drain {phase}: {initial} rows, {batches} batches, {timer.ElapsedMilliseconds} ms.");
            }
            catch
            {
                Console.Error.WriteLine($"Fixture drain failed {phase}: initial={initial}; remaining={remaining}; completed batches={batches}; elapsed={timer.ElapsedMilliseconds} ms.");
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var c = Open();
                var tenant = Scope.TenantId ?? "";
                var market = Scope.Market;
                var seller = Guid.Empty;
                var ops = c.Set<AudienceBulkOperation>().Where(x => x.Market == market
                    && x.TenantKey == tenant && x.SellerKey == seller && x.Actor == Actor);
                var operationIds = await ops.Select(x => x.OperationId).ToArrayAsync();
                var staged = c.Set<AudienceBulkStagedCustomer>().Where(x => ops.Any(o => o.OperationId == x.OperationId));
                await DrainAsync(staged, () => c.Database.ExecuteSqlInterpolatedAsync($"""
                    WITH batch AS (
                        SELECT r.operation_id, r.customer_user_id
                        FROM customer_audience.audience_bulk_rows r
                        JOIN customer_audience.audience_bulk_operations o ON o.operation_id = r.operation_id
                        WHERE o.tenant_key = {tenant} AND o.market = {market}
                          AND o.seller_key = {seller} AND o.actor = {Actor}
                        ORDER BY r.operation_id, r.customer_user_id LIMIT {CleanupBatchSize}
                    )
                    DELETE FROM customer_audience.audience_bulk_rows r USING batch b
                    WHERE r.operation_id = b.operation_id AND r.customer_user_id = b.customer_user_id
                    """));
                // Separate bounded key discovery from mutation. The previous DELETE ... USING
                // combined the scope scan and target join in one plan and timed out in both editions.
                // This keeps the owned-scope predicate and primary-key membership on each DELETE.
                await DrainAsync(Periods(c), async () =>
                {
                    var keys = await Periods(c).OrderByDescending(x => x.CustomerUserId)
                        .ThenByDescending(x => x.From).ThenByDescending(x => x.Id)
                        .Select(x => x.Id).Take(CleanupBatchSize).ToArrayAsync();
                    return await Periods(c).Where(x => keys.Contains(x.Id)).ExecuteDeleteAsync();
                }, "periods");
                await DrainAsync(States(c), async () =>
                {
                    var keys = await States(c).OrderByDescending(x => x.CustomerUserId)
                        .Select(x => x.CustomerUserId).Take(CleanupBatchSize).ToArrayAsync();
                    return await States(c).Where(x => keys.Contains(x.CustomerUserId)).ExecuteDeleteAsync();
                }, "states");

                // Only small exact-key metadata remains. Its deletion is atomic.
                var masters = new[] { Level!.Value, OtherLevel!.Value, Group!.Value, OtherGroup!.Value };
                await using (var tx = await c.Database.BeginTransactionAsync())
                {
                    await ops.ExecuteDeleteAsync();
                    await c.Set<AudienceMasterLabel>().Where(x => masters.Contains(x.MasterId)).ExecuteDeleteAsync();
                    await c.Masters.Where(x => masters.Contains(x.Id) && x.Market == market
                        && x.TenantKey == tenant && x.SellerKey == seller).ExecuteDeleteAsync();
                    await tx.CommitAsync();
                }
                // Verify committed cleanup independently, not through the mutation context.
                await using var verification = Open();
                Assert.False(await verification.Set<AudienceBulkOperation>().AnyAsync(x => x.Market == market
                    && x.TenantKey == tenant && x.SellerKey == seller && x.Actor == Actor));
                Assert.False(await verification.Set<AudienceBulkStagedCustomer>().AnyAsync(x => operationIds.Contains(x.OperationId)));
                Assert.False(await verification.Set<AudienceMasterLabel>().AnyAsync(x => masters.Contains(x.MasterId)));
                Assert.False(await Periods(verification).AnyAsync());
                Assert.False(await States(verification).AnyAsync());
                Assert.False(await verification.Masters.AnyAsync(x => masters.Contains(x.Id)));
            }
            catch
            {
                // Exact synthetic scope and fixture keys; no connection or personal data.
                Console.Error.WriteLine($"Fixture cleanup incomplete: market={Scope.Market}; tenant={Scope.TenantId}; actor={Actor}; masters={Level},{OtherLevel},{Group},{OtherGroup}");
                throw;
            }
            finally { await db.DisposeAsync(); }
        }
    }

    private sealed class MutableClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed record Commerce(CommerceContext Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext Current) : ICurrentStoreCommerceContext;

    private sealed class ControlledDirectory(int count) : IAdminCustomerSelectionSource
    {
        public bool Denied { get; set; }
        public int MatchingStreamCalls { get; private set; }
        public int SelectedStreamCalls { get; private set; }
        public int AdmissionBatchCalls { get; private set; }
        public Guid? DeniedUserId { get; set; }
        public Guid? ReplacementLastUser { get; set; }
        public Action<int>? BeforeYield { get; set; }
        private bool Admitted(Guid id) => !Denied && id != DeniedUserId && id.CompareTo(Id(1)) >= 0 && id.CompareTo(Id(count)) <= 0;
        public async IAsyncEnumerable<Guid> Stream(int size, [EnumeratorCancellation] CancellationToken token)
        {
            await Task.Yield();
            for (var i = 1; i <= size; i++)
            {
                BeforeYield?.Invoke(i);
                token.ThrowIfCancellationRequested();
                yield return Id(i);
            }
        }
        public IAsyncEnumerable<Guid> ReadMatchingCustomerUserIdsAsync(GridQueryRequest request, CancellationToken cancellationToken = default, AdminCustomerSelectionScope? scope = null)
        {
            MatchingStreamCalls++;
            return AllowedStream(cancellationToken);
        }
        private async IAsyncEnumerable<Guid> AllowedStream([EnumeratorCancellation] CancellationToken token)
        {
            await foreach (var id in Stream(count, token))
                if (Admitted(id)) yield return id;
            if (ReplacementLastUser is { } replacement) yield return replacement;
        }
        public AdminCustomerMatchingQuery PrepareMatchingQuery(GridQueryRequest request, AdminCustomerSelectionScope? scope = null) => new(request,
            string.IsNullOrEmpty(request.Search) ? Fingerprint : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request.Search))));
        public Task<int> CountMatchingAsync(GridQueryRequest request, CancellationToken cancellationToken, AdminCustomerSelectionScope? scope = null) => Task.FromResult(Denied ? 0 : count - (DeniedUserId.HasValue ? 1 : 0));
        public async IAsyncEnumerable<Guid> ReadMatchingSelectedUserIdsAsync(GridQueryRequest request, AdminCustomerSelectionScope scope, IAsyncEnumerable<Guid[]> selectedBatches, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            SelectedStreamCalls++;
            await foreach (var batch in selectedBatches.WithCancellation(cancellationToken))
            {
                Assert.InRange(batch.Length, 1, 200);
                foreach (var id in batch.Where(Admitted)) yield return id;
            }
        }
        public Task<GridPageResponse<AdminCustomerSelectionCandidate>> ReadCandidatePageAsync(GridQueryRequest request, AdminCustomerSelectionScope scope, CancellationToken cancellationToken) => throw new NotSupportedException("Not part of this controlled provider fixture.");
        public Task<IReadOnlyList<AdminCustomerSelectionCandidate>> ReadByUserIdsAsync(IReadOnlyCollection<Guid> customerUserIds, CancellationToken cancellationToken, AdminCustomerSelectionScope? scope = null)
        {
            Assert.InRange(customerUserIds.Count, 1, 20);
            return Task.FromResult<IReadOnlyList<AdminCustomerSelectionCandidate>>(customerUserIds.Where(Admitted).Select(id => new AdminCustomerSelectionCandidate(id, "fixture", null, 1, DateTimeOffset.UnixEpoch, "active")).ToArray());
        }
        public Task<IReadOnlyList<Guid>> ReadAdmittedUserIdsAsync(IReadOnlyCollection<Guid> customerUserIds, AdminCustomerSelectionScope scope, CancellationToken cancellationToken)
        {
            AdmissionBatchCalls++;
            Assert.InRange(customerUserIds.Count, 1, 200);
            return Task.FromResult<IReadOnlyList<Guid>>(customerUserIds.Where(Admitted).ToArray());
        }
    }
}
