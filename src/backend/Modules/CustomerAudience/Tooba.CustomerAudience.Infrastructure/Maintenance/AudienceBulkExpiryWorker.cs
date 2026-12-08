using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.Persistence;

namespace Tooba.CustomerAudience.Infrastructure.Maintenance;

// Same platform target/context/scope mechanism as Cart and Order; no independent scheduler,
// connection, host, market defaults or HTTP identity. Registration is explicit opt-in.
internal sealed class AudienceBulkExpiryWorker(IOutboxPollTargetSource targets, IWorkerCommerceContextFactory contextFactory,
    IServiceScopeFactory scopes, IIdGenerator ids, IConfiguration configuration,
    ILogger<AudienceBulkExpiryWorker> logger) : BackgroundService
{
    internal const string Section = "CustomerAudience:Bulk:Maintenance";
    private const int PassesPerTarget = 20;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = configuration.GetValue<int?>(Section + ":PollIntervalSeconds") ?? 5;
        if (interval is < 5 or > 3600)
        {
            logger.LogError("Customer audience maintenance has an invalid poll interval; not starting.");
            return;
        }

        // Alternation persists across cycles, even when only one useful pass is found.
        var preferResidue = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            var backlog = false;
            try
            {
                foreach (var target in targets.GetTargets())
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    try
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        var services = scope.ServiceProvider;
                        var current = contextFactory.FromPollTarget(target, ids.NewId().ToString("N"));
                        var tenant = AudienceBulkMaintenanceScope.RequireTenantKey(current);
                        if (current.Edition.Edition != target.Edition
                            || current.DatabaseConnectionReference != target.ConnectionReference
                            || !string.Equals(tenant, target.TenantId ?? "", StringComparison.Ordinal))
                            throw new InvalidOperationException("Customer audience maintenance target mismatch.");
                        services.GetRequiredService<ICommerceContextAssigner>().Assign(current);
                        var directory = services.GetRequiredService<AudienceBulkLifecycleDirectory>();
                        var expired = 0;
                        var deleted = 0;
                        for (var pass = 0; pass < PassesPerTarget; pass++)
                        {
                            stoppingToken.ThrowIfCancellationRequested();
                            var result = await directory.ExpireForWorkerAsync(preferResidue, stoppingToken);
                            preferResidue = !preferResidue;
                            if (result is null) break;
                            if (result.Transitioned) expired++;
                            deleted += result.RemovedRows;
                            if (pass == PassesPerTarget - 1) backlog = true;
                        }
                        if (expired != 0 || deleted != 0)
                            logger.LogInformation("Customer audience maintenance: Expired={Expired}, Deleted={Deleted}", expired, deleted);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                    catch (Exception ex)
                    {
                        // A failure on one target does not prevent servicing the remaining targets.
                        logger.LogWarning("Customer audience maintenance target failed. ErrorType={ErrorType}", ex.GetType().Name);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning("Customer audience maintenance cycle failed. ErrorType={ErrorType}", ex.GetType().Name);
            }

            try { await Task.Delay(backlog ? TimeSpan.FromMilliseconds(50) : TimeSpan.FromSeconds(interval), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
