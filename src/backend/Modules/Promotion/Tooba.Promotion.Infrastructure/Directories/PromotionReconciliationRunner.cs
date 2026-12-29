using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Only the future authenticated scheduled recovery lane implements this port.
/// It must verify the exact worker, database and store/market scope, not merely a null user.
/// No fallback/provider or hosted job is registered in S14-09.</summary>
internal interface IPromotionReconciliationScopeAuthority
{
    Task<bool> MayReconcileAsync(CampaignPolicyScope scope, CancellationToken token);
}

internal sealed record PromotionReconciliationRun(PromotionReconciliationPage? Page, bool AdmissionStopConfirmed,
    PromotionReconciliationCursor? Next, bool ReachedEnd);

/// <summary>One independently authorized background page. A failing/timeout audit is
/// incomplete. On proven drift, persist the deny latch after leaving the read-only snapshot;
/// do not advance the cursor until the stop is confirmed. No balance repair.</summary>
internal sealed class PromotionReconciliationRunner(PromotionReconciliationReader reader, PromotionReconciliationStopStore stops,
    IEnumerable<IPromotionReconciliationScopeAuthority> authorities, CampaignRewardEvaluationSettings settings,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user,
    ILogger<PromotionReconciliationRunner> logger)
{
    internal async Task<PromotionReconciliationRun> RunAsync(CampaignPolicyScope scope, PromotionReconciliationCursor? cursor,
        int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && !user.IsAuthenticated && user.UserId is null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        var start = Stopwatch.GetTimestamp();
        var providers = authorities.Take(2).ToArray();
        if (!Current() || providers.Length != 1 || !await providers[0].MayReconcileAsync(scope, token) || !Current())
            return new(null, false, cursor, false);
        var page = await reader.ReadAsync(scope, cursor, limit, new CampaignRewardWorkBudget(settings), token);
        if (page is null || !Current())
        {
            PromotionClaimTelemetry.Reconciliation("incomplete", 0, start);
            return new(null, false, cursor, false);
        }
        bool stopped = false;
        if (page.Evidence is { } evidence)
        {
            // Separate small fresh budget; an expensive audit must not exhaust the stop command's budget.
            try { stopped = Current() && await stops.StopAsync(evidence, new CampaignRewardWorkBudget(settings), token); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogCritical("Promotion proven discrepancy, admission stop failed: {FailureType}", ex.GetType().Name);
            }
            PromotionClaimTelemetry.Reconciliation(stopped ? "stopped" : "stop_unconfirmed", evidence.Findings, start);
            if (!stopped || !Current())
            {
                logger.LogCritical("Promotion reconciliation admission stop unconfirmed; do not advance incident cursor");
                return new(page, false, cursor, false);
            }
        }
        else PromotionClaimTelemetry.Reconciliation("checked", 0, start);
        return new(page, stopped, page.Next, page.Next is null);
    }
}
