using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NodaTime;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Observability.Correlation;
using Tooba.BuildingBlocks.Observability.Messaging;
using Tooba.BuildingBlocks.Observability.Tracing;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Host.Outbox;

/// <summary>
/// یک دور poll: Tenantها جدا، شکست یکی دیگری را خراب نمی‌کند، زمینه از پیام است نه Host.
/// </summary>
internal sealed class OutboxDispatcher
{
    private static readonly Counter<long> TenantFailures = ToobaTelemetry.Meter.CreateCounter<long>("tooba.outbox.tenant_failures");
    private static readonly Counter<long> Retries = ToobaTelemetry.Meter.CreateCounter<long>("tooba.outbox.retries");
    private static readonly Counter<long> DeadLetters = ToobaTelemetry.Meter.CreateCounter<long>("tooba.outbox.dead_letters");
    private static readonly Counter<long> Processed = ToobaTelemetry.Meter.CreateCounter<long>("tooba.outbox.processed");

    private readonly IOutboxPollTargetSource _targets;
    private readonly IEnumerable<IOutboxModuleRegistration> _modules;
    private readonly IOutboxDispatcherStore _store;
    private readonly IIntegrationEventSerializer _serializer;
    private readonly IDatabaseConnectionResolver _connections;
    private readonly WorkerCommerceContextFactory _workerContext;
    private readonly IWorkerStoreCommerceContextFactory _workerStoreContext;
    private readonly IServiceScopeFactory _scopes;
    private readonly OutboxHostOptions _options;
    private readonly ILogger<OutboxDispatcher> _logger;

    /// <summary>
    /// dispatcher را به store، serializer و DI وصل می‌کند.
    /// </summary>
    public OutboxDispatcher(
        IOutboxPollTargetSource targets,
        IEnumerable<IOutboxModuleRegistration> modules,
        IOutboxDispatcherStore store,
        IIntegrationEventSerializer serializer,
        IDatabaseConnectionResolver connections,
        WorkerCommerceContextFactory workerContext,
        IWorkerStoreCommerceContextFactory workerStoreContext,
        IServiceScopeFactory scopes,
        IOptions<OutboxHostOptions> options,
        ILogger<OutboxDispatcher> logger)
    {
        _targets = targets;
        _modules = modules;
        _store = store;
        _serializer = serializer;
        _connections = connections;
        _workerContext = workerContext;
        _workerStoreContext = workerStoreContext;
        _scopes = scopes;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// همهٔ اهداف فعال را یک‌بار poll می‌کند. /ready به نتیجهٔ این حلقه وابسته نیست.
    /// </summary>
    public async Task DispatchOnceAsync(CancellationToken cancellationToken)
    {
        foreach (var target in _targets.GetTargets())
        {
            try
            {
                await DispatchTargetAsync(target, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                TenantFailures.Add(1);
                _logger.LogWarning(
                    "Outbox poll failed for one tenant/target. TenantId={TenantId} ErrorType={ErrorType}",
                    target.TenantId ?? string.Empty,
                    ex.GetType().Name);
            }
        }
    }

    private async Task<int> DispatchTargetAsync(OutboxPollTarget target, CancellationToken cancellationToken)
    {
        var processed = 0;
        _workerContext.ValidateTarget(target);
        var connectionString = _connections.Resolve(target.ConnectionReference);
        foreach (var module in _modules)
        {
            IReadOnlyList<OutboxMessage> claimed;
            try
            {
                claimed = await _store.ClaimAsync(
                    connectionString,
                    module.Schema,
                    module.TableName,
                    _options.BatchSize,
                    _options.LockSeconds,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                TenantFailures.Add(1);
                _logger.LogWarning(
                    ex,
                    "Outbox claim failed for one module. TenantId={TenantId} Schema={Schema} ErrorType={ErrorType}",
                    target.TenantId ?? string.Empty,
                    module.Schema,
                    ex.GetType().Name);
                continue;
            }

            foreach (var message in claimed)
            {
                var correlationId = MessagingCorrelation.ResolveForPublish(message.CorrelationId, message.Id);
                using var correlationScope = CorrelationIdContext.BeginScope(correlationId);
                using var activity = ToobaTelemetry.ActivitySource.StartActivity("tooba.outbox.dispatch");
                ToobaTraceEnricher.Enrich(activity, correlationId, requestKind: TracingRequestKinds.Message);
                activity?.SetTag("tooba.event_type", message.EventType);
                activity?.SetTag("tooba.tenant_id", message.TenantId ?? string.Empty);
                activity?.SetTag("tooba.module_schema", module.Schema);

                try
                {
                    if (message.TenantId != target.TenantId || message.DeploymentId != target.DeploymentId
                        || message.Edition != target.Edition.ToString())
                        throw new InvalidOperationException("Outbox row does not belong to the polled database.");

                    // Ensure deserialized metadata carries durable correlation for delayed publish.
                    var integration = _serializer.Deserialize(message);
                    var metaProp = integration.GetType().GetProperty(nameof(IIntegrationEvent.Metadata));
                    if (metaProp?.GetValue(integration) is EventMetadata meta
                        && string.IsNullOrWhiteSpace(meta.CorrelationId))
                    {
                        metaProp.SetValue(integration, meta with { CorrelationId = correlationId });
                    }

                    if (integration.Metadata.TenantId != target.TenantId
                        || integration.Metadata.DeploymentId != target.DeploymentId
                        || integration.Metadata.Edition != target.Edition)
                        throw new InvalidOperationException("Outbox payload does not belong to the polled database.");

                    await using var scope = _scopes.CreateAsyncScope();
                    var assigner = scope.ServiceProvider.GetRequiredService<ICommerceContextAssigner>();
                    assigner.Assign(_workerContext.FromOutbox(message, correlationId));
                    var storeAssigner = scope.ServiceProvider.GetRequiredService<IStoreCommerceContextAssigner>();
                    storeAssigner.Assign(_workerStoreContext.FromTarget(target.Edition, target.TenantId));
                    var publisher = scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher>();
                    await publisher.PublishAsync(integration, cancellationToken).ConfigureAwait(false);
                    await _store.MarkProcessedAsync(
                        connectionString,
                        module.Schema,
                        module.TableName,
                        message.Id,
                        cancellationToken).ConfigureAwait(false);
                    Processed.Add(1);
                    processed++;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    var sanitized = OutboxErrorSanitizer.Sanitize(ex);
                    if (message.AttemptCount >= _options.MaxAttempts)
                    {
                        DeadLetters.Add(1);
                        await _store.MarkDeadLetterAsync(
                            connectionString,
                            module.Schema,
                            module.TableName,
                            message.Id,
                            sanitized,
                            cancellationToken).ConfigureAwait(false);
                        _logger.LogWarning(
                            "Outbox message dead-lettered. EventType={EventType} TenantId={TenantId} ErrorType={ErrorType}",
                            message.EventType,
                            message.TenantId ?? string.Empty,
                            ex.GetType().Name);
                    }
                    else
                    {
                        Retries.Add(1);
                        var delay = _options.RetryBaseDelaySeconds * (1 << Math.Min(message.AttemptCount - 1, 8));
                        var next = SystemClock.Instance.GetCurrentInstant()
                            .Plus(Duration.FromSeconds(Math.Max(delay, _options.RetryBaseDelaySeconds)));
                        await _store.MarkRetryAsync(
                            connectionString,
                            module.Schema,
                            module.TableName,
                            message.Id,
                            next,
                            sanitized,
                            cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }

        return processed;
    }
}
