using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Full in-process claim reserve entry. Only the exact durable Order intent may
/// supply the accepted identity and subject. The existing accepted-reserve executor independently
/// reauthorizes the canonical request and recovers receipts before touching current plan facts.
/// No speculative recomputation, caller namespace, or fallback to the legacy evaluator.</summary>
internal sealed class PromotionClaimReserveUseCase(IEnumerable<IOrderPromotionReserveIntentReader> owners,
    IEnumerable<IPromotionAcceptedReserveV2> accepted, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user,
    CampaignRewardEvaluationSettings settings, ILogger<PromotionClaimReserveUseCase> logger)
    : IPromotionReserveClaimOperation
{
    public async Task<Result<PromotionClaimReceipt>> ReserveAsync(ReservePromotionClaimRequest input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var budget = new CampaignRewardWorkBudget(settings);
        ReservePromotionClaimRequest request;
        try
        {
            var max = (int)Math.Min(int.MaxValue, Math.Min(budget.RemainingWork, budget.RemainingSnapshotBytes / 256));
            if (max <= 0) return Failed(PromotionErrorCodes.CheckoutV2Unavailable);
            request = PromotionCheckoutV2Validation.FreezeReserve(input, max);
            budget.ChargeWork(request.Selections.Gifts.Count);
            budget.ChargePayload(256L * request.Selections.Gifts.Count);
        }
        catch (ContractOperationException) { return Failed(PromotionErrorCodes.CheckoutV2Invalid); }
        catch (Tooba.Promotion.Domain.Policies.CampaignCompositionBudgetExceededException)
        { return Failed(PromotionErrorCodes.CheckoutV2Unavailable); }

        var context = commerce.Current;
        var store = stores.Current;
        var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && actor is Guid id && id != Guid.Empty && user.IsAuthenticated && user.UserId == actor
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current);
        if (!Current() || request.GuestSecret is not null) return Failed(PromotionErrorCodes.CheckoutV2Unavailable);
        bool dispatched = false;
        try
        {
            // Exact single provider, no silent last-registration-wins or legacy fallback.
            var source = owners.Take(2).ToArray();
            var execution = accepted.Take(2).ToArray();
            if (source.Length != 1 || execution.Length != 1) return Failed(PromotionErrorCodes.CheckoutV2Unavailable);
            // One indexed owner routing read. Executor independently verifies the exact
            // canonical intent on every attempt; it does not reuse this lookup as authority.
            var fact = await source[0].ReadAsync(new(request.OperationId, request.OrderIntentId, request.ClaimId,
                request.CheckoutId, request.CartId), token);
            token.ThrowIfCancellationRequested();
            if (!Current() || fact is null || fact.ActorUserId != actor || fact.CustomerId == Guid.Empty
                || fact.OperationId != request.OperationId || fact.ClaimId != request.ClaimId || fact.IntentId != request.OrderIntentId
                || fact.CheckoutId != request.CheckoutId || fact.CartId != request.CartId || fact.CartVersion != request.CartVersion
                || fact.IntentSchemaVersion != request.IntentSchemaVersion || fact.AcceptedPlanFingerprint != request.AcceptedPlanFingerprint
                || fact.PolicyVersion != request.PolicyVersion
                || fact.Material is not { Version: 1 or 2, Scope: not null, Selections: not null } material
                || (material.Version == 2) != material.Selections.ProtectedCouponReference.HasValue
                || material.Selections.ProtectedCouponReference != request.Selections.ProtectedCouponReference
                || material.Selections.ShippingSelectionRevision != request.Selections.ShippingSelectionRevision
                || material.Scope.Edition != context!.Edition.Edition.ToString())
                return Failed(PromotionErrorCodes.CheckoutV2Unavailable);
            var scope = new CampaignPolicyScope(material.Scope.DeploymentId, context!.Edition.Edition,
                material.Scope.TenantId, material.Scope.StoreId, material.Scope.Market);
            if (!CampaignEconomicScopeAuthority.Matches(scope, context, store))
                return Failed(PromotionErrorCodes.CheckoutV2Unavailable);
            var identity = new PromotionAcceptedReserveIdentity(scope.DeploymentId, material.Scope.Edition, scope.TenantId,
                scope.StoreId, scope.Market, material.PolicyFingerprint, material.PlanId, material.Generation,
                material.Currency, material.CurrencyScale, material.ValidFrom, material.ValidUntil, material.AcceptanceReference);
            // Replay-only is intentionally not filtered here. The independent executor will
            // allow exact durable receipt recovery but reject acquisition of a new hold.
            dispatched = true;
            var attempt = await execution[0].ReserveAcceptedAsync(request, identity, fact.CustomerId, token);
            if (!Current()) return Failed(PromotionErrorCodes.CheckoutV2UnknownOutcome);
            return Map(request, identity, attempt);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never leak raw owner/SQL/selection detail. After dispatch, loss of a response
            // cannot be converted into a known rejection; the caller must recover intent.
            logger.LogWarning("Promotion claim route failed: {FailureType}", ex.GetType().Name);
            return Failed(dispatched ? PromotionErrorCodes.CheckoutV2UnknownOutcome : PromotionErrorCodes.CheckoutV2Unavailable);
        }
    }

    internal static Result<PromotionClaimReceipt> Map(ReservePromotionClaimRequest request,
        PromotionAcceptedReserveIdentity identity, PromotionAcceptedReserveAttempt? attempt)
    {
        if (attempt is null) return Failed(PromotionErrorCodes.CheckoutV2UnknownOutcome);
        if (attempt.Receipt is { } receipt)
        {
            if (receipt.OperationId != request.OperationId || receipt.ClaimId != request.ClaimId)
                return Failed(PromotionErrorCodes.CheckoutV2UnknownOutcome);
            if (attempt.ErrorCode is null && receipt.RejectionCode is null && receipt.EventId is Guid evt && evt != Guid.Empty
                && receipt.Claim is { Status: PromotionClaimStatus.Reserved, Version: 1 } claim
                && claim.ClaimId == request.ClaimId && claim.CheckoutId == request.CheckoutId
                && claim.ExpiresAt == identity.AcceptedUntil)
                return Result.Success(receipt);
            if (receipt.Claim is null && receipt.EventId is null && receipt.RejectionCode == attempt.ErrorCode
                && KnownFailure(attempt.ErrorCode))
                return Failed(attempt.ErrorCode!);
            return Failed(PromotionErrorCodes.CheckoutV2UnknownOutcome);
        }
        // A business rejection is final only when backed by a durable matching receipt.
        return Failed(attempt.ErrorCode is PromotionErrorCodes.CheckoutV2Invalid
            or PromotionErrorCodes.CheckoutV2Unavailable or PromotionErrorCodes.CheckoutV2Retryable
            or PromotionErrorCodes.CheckoutV2UnknownOutcome
                ? attempt.ErrorCode : PromotionErrorCodes.CheckoutV2UnknownOutcome);
    }

    private static bool KnownFailure(string? code) => code is PromotionErrorCodes.CheckoutV2Invalid
        or PromotionErrorCodes.CheckoutV2Unavailable or PromotionErrorCodes.CheckoutV2Stale
        or PromotionErrorCodes.CheckoutV2Capacity or PromotionErrorCodes.CheckoutV2Conflict
        or PromotionErrorCodes.CheckoutV2Retryable or PromotionErrorCodes.CheckoutV2UnknownOutcome;

    private static Result<PromotionClaimReceipt> Failed(string code) => Result.Failure<PromotionClaimReceipt>(new SemanticError(code));
}
