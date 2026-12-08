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
        var logger = new WorkerLog();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<IClock>(f.Clock);
        services.AddSingleton<IIdGenerator, UuidV7IdGenerator>();
        services.AddSingleton<ILogger<AudienceBulkExpiryWorker>>(logger);
        services.AddScoped<WorkerContext>();
        services.AddScoped<ICurrentCommerceContext>(sp => sp.GetRequiredService<WorkerContext>());
        services.AddScoped<ICommerceContextAssigner>(sp => sp.GetRequiredService<WorkerContext>());
        var context = f.Context;
        var target = new OutboxPollTarget(context.Edition.Edition, context.Tenant?.TenantId.Value,
            context.DatabaseConnectionReference, context.Edition.DeploymentId);
        // First target is deliberately invalid; the valid second target must still progress.
        var bad = target with { ConnectionReference = new ConnectionReference("invalid-fixture-reference") };
        services.AddSingleton<IOutboxPollTargetSource>(new PollTargets([bad, target]));
        services.AddSingleton<IWorkerCommerceContextFactory>(new WorkerContextFactory(context));
        services.AddSingleton<IDatabaseConnectionResolver>(new FixtureConnectionResolver(
            context.DatabaseConnectionReference, reader.Database.GetConnectionString()!));
        new CustomerAudienceModule().AddServices(services, config, null!);
        services.AddDbContext<CustomerAudienceDbContext>(options => options.AddInterceptors(f.Probe));
        await using var provider = services.BuildServiceProvider();
        var worker = Assert.IsType<AudienceBulkExpiryWorker>(Assert.Single(provider.GetServices<IHostedService>()));
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var timer = Stopwatch.StartNew();
        var commandStart = f.Probe.Count;
        await worker.StartAsync(timeout.Token);
        try
        {
            while (await staged.AnyAsync(x => x.OperationId == expired.OperationId || x.OperationId == shortId.OperationId, timeout.Token))
                await Task.Delay(100, timeout.Token);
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
        output.WriteLine($"worker cleanup {count}: {timer.ElapsedMilliseconds} ms; rounds={rounds.Length}; SQL commands including independent polling={f.Probe.Count - commandStart}; invalid target warnings={logger.Warnings}");
        foreach (var round in rounds) output.WriteLine($"round expired={round.Expired} deleted={round.Deleted} at {round.At}ms");
    }

    private static IConfiguration WorkerConfig() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?> { ["CustomerAudience:Bulk:Maintenance:Enabled"] = "true",
            ["CustomerAudience:Bulk:Maintenance:PollIntervalSeconds"] = "5" }).Build();

    private sealed class WorkerContext : ICurrentCommerceContext, ICommerceContextAssigner
    {
        public CommerceContext? Current { get; private set; }
        public void Assign(CommerceContext context) => Current = context;
    }

    private sealed record PollTargets(IReadOnlyList<OutboxPollTarget> Targets) : IOutboxPollTargetSource
    {
        public IReadOnlyList<OutboxPollTarget> GetTargets() => Targets;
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

    private sealed class WorkerLog : ILogger<AudienceBulkExpiryWorker>
    {
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<(int Expired, int Deleted, long At)> rounds = [];
        private int warnings;
        public int Warnings => Volatile.Read(ref warnings);
        public (int Expired, int Deleted, long At)[] Snapshot() { lock (rounds) return rounds.ToArray(); }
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
                lock (rounds) rounds.Add((expired, deleted, clock.ElapsedMilliseconds));
        }
    }
}
