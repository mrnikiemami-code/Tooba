using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record PromotionExpirySweepResult(bool Available, int Scanned, int ConfirmedExpired, int Conflict,
    int Deferred, int Unknown, PromotionExpiryCursor? Next);

/// <summary>One bounded sweep, no hosted registration or implicit scheduler. A verified
/// service-owned scope and real Order expiry barrier are mandatory for every mutation.
/// Deferred or ambiguous operations retain their deterministic ID for a later sweep.</summary>
internal sealed class PromotionExpiryReaper(PromotionExpiryScanner scanner, PromotionTerminalExecutor executor,
    PromotionTerminalOwnerAuthority authority, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, PromotionExpiryWorkerAuthority worker)
{
    internal async Task<PromotionExpirySweepResult> SweepAsync(CampaignPolicyScope scope, PromotionExpiryCursor? after,
        int limit, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && !user.IsAuthenticated && user.UserId is null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current() || budget is null || !authority.HasSingleProvider) return new(false, 0, 0, 0, 0, 0, after);
        var page = await scanner.ScanAsync(scope, after, limit, budget, token);
        if (page is null || !Current()) return new(false, 0, 0, 0, 0, 0, after);
        int expired = 0, conflict = 0, deferred = 0, unknown = 0;
        var cursor = after;
        // Sequential and bounded to avoid stampeding the same hot bucket or pool. No
        // transaction is held while consulting Order. No pricing/re-evaluation.
        foreach (var candidate in page.Candidates)
        {
            token.ThrowIfCancellationRequested();
            if (!Current()) return new(false, expired + conflict + deferred + unknown, expired, conflict, deferred, unknown, cursor);
            Guid operation;
            try { operation = CampaignClaimIntentHash.ExpireOperationId(scope, candidate.ClaimId, candidate.Version, budget, token); }
            catch (CampaignCompositionBudgetExceededException)
            {
                token.ThrowIfCancellationRequested();
                return new(false, expired + conflict + deferred + unknown, expired, conflict, deferred, unknown, cursor);
            }
            var command = new PromotionTerminalCommand(PromotionClaimOperation.Expire, operation, candidate.ClaimId,
                candidate.CheckoutId, candidate.OrderIntentId, candidate.Version, null, null, PromotionClaimReleaseReason.Unspecified);
            using var lease = worker.Enter(candidate, operation);
            if (lease is null)
            {
                ++deferred;
                cursor = new(scope, candidate.Target.ExpiresAt, candidate.ClaimId);
                continue;
            }
            var result = await executor.ExecuteAsync(command, budget, token, candidate.Target, skipLocked: true);
            if (result.Receipt?.Claim is { Status: PromotionClaimStatus.Expired, Version: 2 } && result.ErrorCode is null)
                ++expired; // includes exact replay, not a count of newly changed rows
            else if (result.ErrorCode == PromotionErrorCodes.CheckoutV2Conflict) ++conflict;
            else if (result.ErrorCode == PromotionErrorCodes.CheckoutV2UnknownOutcome) ++unknown;
            else ++deferred; // denied barrier, skipped lock, early time or technical failure
            cursor = new(scope, candidate.Target.ExpiresAt, candidate.ClaimId);
        }
        return new(Current(), page.Candidates.Count, expired, conflict, deferred, unknown, page.Next);
    }
}
