using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Original scanned identity; no lock, no permission. Verified Order proof must match it.
internal sealed record PromotionTerminalTarget(CampaignPolicyScope Scope, CampaignPlanSubject Subject,
    Guid CartId, DateTimeOffset ExpiresAt);

/// <summary>Independent transaction and exact receipt recovery. No default terminal authority,
/// no API registration. Each attempt renews evidence outside any Promotion transaction.</summary>
internal sealed class PromotionTerminalExecutor(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, IIntegrationEventSerializer events,
    PromotionTerminalOwnerAuthority authority, ILogger<PromotionTerminalExecutor> logger)
{
    private const int MaxAttempts = 3;
    private static PromotionTerminalWriteResult Unavailable() => new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
    private static PromotionTerminalWriteResult Unknown() => new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);

    internal async Task<PromotionTerminalWriteResult> ExecuteAsync(PromotionTerminalCommand command,
        CampaignRewardWorkBudget budget, CancellationToken token, PromotionTerminalTarget? target = null, bool skipLocked = false)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await ExecuteCoreAsync(command, budget, token, target, skipLocked);
        PromotionClaimTelemetry.Operation("terminal", PromotionClaimTelemetry.Outcome(result.ErrorCode), start);
        return result;
    }

    private async Task<PromotionTerminalWriteResult> ExecuteCoreAsync(PromotionTerminalCommand command,
        CampaignRewardWorkBudget budget, CancellationToken token, PromotionTerminalTarget? target, bool skipLocked)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        var authenticated = user.IsAuthenticated;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && user.UserId == actor && user.IsAuthenticated == authenticated;
        if (!Current() || command is null || budget is null || skipLocked && command.Operation != PromotionClaimOperation.Expire
            || command.Operation == PromotionClaimOperation.Expire && (target is null || authenticated || actor is not null))
            return Unavailable();

        PromotionTerminalTarget? identity = target;
        var lookup = new OrderPromotionTerminalLookup(command.OperationId, command.CheckoutId, command.ClaimId,
            command.OrderIntentId, target?.CartId);
        async Task<PromotionTerminalOwnerAuthority.Verified?> AuthorizeAsync()
        {
            if (!Current()) return null;
            var proof = await authority.ReadAsync(lookup, command, budget, token);
            if (!Current() || proof is null || proof.Proof.CartId is not Guid cart) return null;
            var observed = new PromotionTerminalTarget(proof.Scope, proof.Subject, cart, proof.ExpiresAt);
            if (identity is not null && identity != observed) return null;
            identity ??= observed;
            return proof;
        }
        bool CorrectDatabase(PromotionDbContext db) => Current() && db.Database.IsNpgsql()
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);

        async Task<PromotionTerminalWriteResult> AttemptAsync(PromotionTerminalOwnerAuthority.Verified auth)
        {
            PromotionTerminalWriteResult? result = null;
            try
            {
                await using var db = new PromotionDbContext(options);
                if (!CorrectDatabase(db)) return Unavailable();
                result = await new PromotionTerminalWriter(db, commerce, stores, user, clock, events)
                    .ExecuteAsync(auth.Scope, auth.Proof, auth.Subject, command, budget, skipLocked, token);
                return result;
            }
            catch (Exception ex) when (result is not null)
            {
                logger.LogWarning("Promotion terminal context disposal failed: {FailureType}", ex.GetType().Name);
                return result!;
            }
        }

        async Task<PromotionTerminalWriteResult> RecoverUnknownAsync()
        {
            PromotionTerminalWriteResult? recovered = null;
            try
            {
                if (token.IsCancellationRequested) return Unknown();
                var auth = await AuthorizeAsync();
                if (auth is null) return Unknown();
                await using var db = new PromotionDbContext(options);
                if (!CorrectDatabase(db)) return Unknown();
                var receipts = new PromotionTerminalReceiptStore(db, commerce, stores, user, clock);
                var key = receipts.Bind(auth.Scope, auth.Proof, auth.Subject, command, budget, token);
                if (key is null) return Unknown();
                var row = await receipts.LookupPrimaryAsync(key, token);
                if (!Current() || row.Disposition != TerminalReceiptDisposition.Replay || row.Stored is null
                    || PromotionTerminalReceiptStore.Decode(key, row.Stored) is not { } receipt) return Unknown();
                recovered = new(receipt, receipt.RejectionCode);
                return recovered;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Promotion terminal receipt recovery incomplete: {FailureType}", ex.GetType().Name);
                return recovered is not null && Current() ? recovered : Unknown();
            }
        }

        for (var attempt = 1; attempt <= MaxAttempts; ++attempt)
        {
            token.ThrowIfCancellationRequested();
            PromotionTerminalWriteResult result;
            try
            {
                var auth = await AuthorizeAsync();
                if (auth is null) return Unavailable();
                result = await AttemptAsync(auth);
            }
            catch (Exception ex) when (ex is ContractOperationException or CampaignCompositionBudgetExceededException or NpgsqlException)
            {
                token.ThrowIfCancellationRequested();
                return Unavailable();
            }
            if (result.ErrorCode == PromotionErrorCodes.CheckoutV2UnknownOutcome)
            {
                var resolved = await RecoverUnknownAsync(); // single primary lookup; never rerun effects
                return Current() ? resolved : Unknown();
            }
            if (!Current()) return result.Receipt is not null ? Unknown() : Unavailable();
            if (result.Receipt is not null || result.ErrorCode != PromotionErrorCodes.CheckoutV2Retryable || attempt == MaxAttempts || skipLocked)
                return result;
            // Only a known transaction abort. No lock or context is held during the delay.
            await Task.Delay(TimeSpan.FromMilliseconds((20 << (attempt - 1)) + Random.Shared.Next(0, 21)), token);
        }
        return Unavailable();
    }
}
