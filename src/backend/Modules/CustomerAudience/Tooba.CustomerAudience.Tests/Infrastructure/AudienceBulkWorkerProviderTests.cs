using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.DependencyInjection;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.CustomerAudience.Infrastructure.Maintenance;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.CustomerAudience.Tests.Infrastructure;

public sealed partial class AudienceBulkProviderTests
{
    [Fact]
    public void Maintenance_registration_is_explicit_and_disabled_by_default()
    {
        var off = new ServiceCollection();
        new CustomerAudienceModule().AddServices(off, new ConfigurationBuilder().Build(), null!);
        Assert.DoesNotContain(off, d => d.ServiceType == typeof(IHostedService)
            && d.ImplementationType == typeof(AudienceBulkExpiryWorker));
        var on = new ServiceCollection();
        new CustomerAudienceModule().AddServices(on, WorkerConfig(), null!);
        Assert.Single(on.Where(d => d.ServiceType == typeof(IHostedService)
            && d.ImplementationType == typeof(AudienceBulkExpiryWorker)));
    }

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public Task Actual_scoped_worker_cleans_15000_rows() => WorkerCleanupAsync(15_000);

    [AudienceProviderFact]
    [Trait("Evidence", "CustomerAudiencePostgres")]
    public Task Actual_scoped_worker_cleans_500000_rows() => WorkerCleanupAsync(500_000);

    private async Task WorkerCleanupAsync(int count)
    {
        await using var f = await Fixture.CreateAsync(count);
        // No global cleanup on a shared DEV database: refuse any non-fixture due/residue.
        // The permanent Host worker must remain OFF; no background service on that process is changed.
        await using var reader = f.Open();
        var request = f.Request(AudienceAssignmentAction.AddGroup, f.Group);
        var expected = await f.Preview.PreviewAsync(request, Ct);
        var expired = await f.PrepareAsync(request, expected);
        await using var shortFixture = await Fixture.CreateAsync(1);
        var shortRequest = shortFixture.Request(AudienceAssignmentAction.AddGroup, shortFixture.OtherGroup);
        var shortId = await shortFixture.PrepareAsync(shortRequest, await shortFixture.Preview.PreviewAsync(shortRequest, Ct));
        // Preserve an existing successful receipt without adding another huge membership mutation.
        await using var receiptFixture = await Fixture.CreateAsync(1);
        var successful = receiptFixture.Request(AudienceAssignmentAction.AddGroup, receiptFixture.Group);
        var success = await receiptFixture.PrepareAsync(successful, await receiptFixture.Preview.PreviewAsync(successful, Ct));
        var receipt = await receiptFixture.Commit.CommitAsync(success, 1, Filter, Ct);
        f.AdvanceClock(TimeSpan.FromHours(1));
        var tenant = f.Scope.TenantId ?? "";
        var now = f.Clock.UtcNow;
        var operations = reader.Set<AudienceBulkOperation>().AsNoTracking();
        var staged = reader.Set<AudienceBulkStagedCustomer>().AsNoTracking();
        Assert.False(await operations.AnyAsync(x => x.TenantKey == tenant &&
            x.OperationId != expired.OperationId && x.OperationId != shortId.OperationId &&
            ((x.Status == AudienceBulkOperationStatus.Prepared && x.ExpiresAt <= now) ||
             (x.Status == AudienceBulkOperationStatus.Expired && staged.Any(r => r.OperationId == x.OperationId)))),
            "Unrelated due operations exist; no tenant-wide worker test permitted.");
        // Keep a second due operation small to exercise alternation and finite-backlog progress.
        // Both operations are genuinely prepared in independently owned fixture markets.
        var config = WorkerConfig();
        var services = new ServiceCollection();
        var workerProbe = new AudienceProviderProbe();
        var logger = new WorkerLog(workerProbe);
        var batchSizes = new System.Collections.Concurrent.ConcurrentQueue<int>();
        workerProbe.AfterCleanupBatch = batchSizes.Enqueue;
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<IClock>(f.Clock);
        services.AddSingleton<IIdGenerator, UuidV7IdGenerator>();
        services.AddSingleton<ILogger<AudienceBulkExpiryWorker>>(logger);
        services.AddScoped<WorkerContext>();
        services.AddScoped<ICurrentCommerceContext>(sp => sp.GetRequiredService<WorkerContext>());
        services.AddScoped<ICommerceContextAssigner>(sp => sp.GetRequiredService<WorkerContext>());
        services.AddSingleton<ICurrentStoreCommerceContext>(new Store(new(f.Scope.Market, null, null)));
        var context = f.Context;
        var target = new OutboxPollTarget(context.Edition.Edition, context.Tenant?.TenantId.Value,
            context.DatabaseConnectionReference, context.Edition.DeploymentId);
        // First target is deliberately invalid; the valid second target must still progress.
        var bad = target with { ConnectionReference = new ConnectionReference("invalid-fixture-reference") };
        var polls = new PollTargets([bad, target]);
        services.AddSingleton<IOutboxPollTargetSource>(polls);
        services.AddSingleton<IWorkerCommerceContextFactory>(new WorkerContextFactory(context));
        services.AddSingleton<IDatabaseConnectionResolver>(new FixtureConnectionResolver(
            context.DatabaseConnectionReference, reader.Database.GetConnectionString()!));
        new CustomerAudienceModule().AddServices(services, config, null!);
        // Replace only the options factory to attach test instrumentation; same module
        // context/connection resolver and provider configuration as CustomerAudienceModule.
        services.AddScoped<DbContextOptions<CustomerAudienceDbContext>>(sp =>
        {
            var builder = new DbContextOptionsBuilder<CustomerAudienceDbContext>();
            var resolved = ToobaNpgsql.ResolveForContext(sp.GetRequiredService<ICurrentCommerceContext>(),
                sp.GetRequiredService<IDatabaseConnectionResolver>());
            ToobaNpgsql.ConfigureModuleContext(builder, resolved, CustomerAudienceDbContext.Schema, typeof(CustomerAudienceDbContext));
            builder.AddInterceptors(workerProbe);
            return builder.Options;
        });
        await using var provider = services.BuildServiceProvider();
        var worker = Assert.IsType<AudienceBulkExpiryWorker>(Assert.Single(provider.GetServices<IHostedService>()));
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var timer = Stopwatch.StartNew();
        var commandStart = workerProbe.Count;
        await worker.StartAsync(timeout.Token);
        try
        {
            while (logger.Snapshot().Sum(x => x.Deleted) < count + 1 ||
                await staged.AnyAsync(x => x.OperationId == expired.OperationId || x.OperationId == shortId.OperationId, timeout.Token))
                await Task.Delay(100, timeout.Token);
            // The final partial round must retain the configured idle delay. Observe the
            // next real poll instead of inferring a delay from an empty directory result.
            var finalRound = logger.Snapshot()[^1];
            while (!polls.Snapshot().Any(t => t > finalRound.At))
                await Task.Delay(50, timeout.Token);
        }
        finally { await worker.StopAsync(CancellationToken.None); }
        var terminal = await operations.Where(x => x.OperationId == expired.OperationId || x.OperationId == shortId.OperationId).ToArrayAsync();
        Assert.Equal(2, terminal.Length);
        Assert.All(terminal, op => { Assert.Equal(AudienceBulkOperationStatus.Expired, op.Status); Assert.Null(op.ChangedCount); Assert.Equal(2L, op.Revision); });
        Assert.Equal(0, await f.Periods(reader).CountAsync());
        Assert.Equal(receipt, await receiptFixture.Commit.CommitAsync(success, 1, Filter, Ct));
        Assert.True(logger.Warnings > 0);
        var rounds = logger.Snapshot();
        Assert.NotEmpty(rounds);
        Assert.Equal(count + 1, rounds.Sum(x => x.Deleted));
        Assert.All(rounds, round => Assert.InRange(round.Deleted, 1, 40_000));
        Assert.Equal(2, rounds.Sum(x => x.Expired));
        Assert.Equal(2, rounds[0].Expired);
        Assert.NotEmpty(batchSizes);
        Assert.All(batchSizes, size => Assert.InRange(size, 1, 2000));
        Assert.Equal(count + 1, batchSizes.Sum());
        Assert.All(rounds, round => Assert.InRange(round.Passes, 1, 20));
        Assert.All(rounds, round => Assert.True(round.Commands > 0));
        var starts = polls.Snapshot();
        foreach (var round in rounds)
        {
            var next = starts.First(t => t > round.At);
            var delay = Stopwatch.GetElapsedTime(round.At, next);
            if (round.Passes == 20) Assert.True(delay < TimeSpan.FromSeconds(5), "Saturated round slept the idle interval.");
            else Assert.True(delay >= TimeSpan.FromSeconds(4.5), "Partial round did not retain idle interval.");
            output.WriteLine($"worker interval after {round.Passes} passes: {delay.TotalMilliseconds:F0} ms");
        }
        output.WriteLine($"worker cleanup {count}: {timer.ElapsedMilliseconds} ms; rounds={rounds.Length}; worker SQL commands={workerProbe.Count - commandStart}; invalid target warnings={logger.Warnings}");
        foreach (var round in rounds) output.WriteLine($"round expired={round.Expired} deleted={round.Deleted} passes={round.Passes} SQL commands={round.Commands} at monotonic tick {round.At}");
    }

    private static IConfiguration WorkerConfig() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?> { ["CustomerAudience:Bulk:Maintenance:Enabled"] = "true",
            ["CustomerAudience:Bulk:Maintenance:PollIntervalSeconds"] = "5" }).Build();

    private sealed class WorkerContext : ICurrentCommerceContext, ICommerceContextAssigner
    {
        public CommerceContext? Current { get; private set; }
        public void Assign(CommerceContext context) => Current = context;
    }

    private sealed class PollTargets(IReadOnlyList<OutboxPollTarget> targets) : IOutboxPollTargetSource
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<long> starts = new();
        public long[] Snapshot() => starts.ToArray();
        public IReadOnlyList<OutboxPollTarget> GetTargets()
        {
            starts.Enqueue(Stopwatch.GetTimestamp());
            return targets;
        }
    }

    private sealed record WorkerContextFactory(CommerceContext Context) : IWorkerCommerceContextFactory
    {
        public CommerceContext FromPollTarget(OutboxPollTarget target, string traceId) => Context with { TraceId = traceId };
    }

    private sealed record FixtureConnectionResolver(ConnectionReference Expected, string Connection) : IDatabaseConnectionResolver
    {
        public string Resolve(ConnectionReference reference) => reference == Expected ? Connection :
            throw new InvalidOperationException("Unapproved fixture connection.");
    }

    private sealed class WorkerLog(AudienceProviderProbe probe) : ILogger<AudienceBulkExpiryWorker>
    {
        private readonly List<(int Expired, int Deleted, long At, int Passes, int Commands)> rounds = [];
        private int lastCommands;
        private int lastPasses;
        private int warnings;
        public int Warnings => Volatile.Read(ref warnings);
        public (int Expired, int Deleted, long At, int Passes, int Commands)[] Snapshot() { lock (rounds) return rounds.ToArray(); }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning) Interlocked.Increment(ref warnings);
            if (state is not IEnumerable<KeyValuePair<string, object?>> fields) return;
            var values = fields.ToDictionary(x => x.Key, x => x.Value);
            if (values.TryGetValue("Expired", out var e) && e is int expired &&
                values.TryGetValue("Deleted", out var d) && d is int deleted)
                lock (rounds)
                {
                    var commands = probe.Count;
                    var passes = probe.CleanupPasses;
                    rounds.Add((expired, deleted, Stopwatch.GetTimestamp(), passes - lastPasses, commands - lastCommands));
                    lastCommands = commands;
                    lastPasses = passes;
                }
        }
    }
}
