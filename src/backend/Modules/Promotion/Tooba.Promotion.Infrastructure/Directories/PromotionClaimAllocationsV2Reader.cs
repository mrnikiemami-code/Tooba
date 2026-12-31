using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// H1 owner adapter candidate. Deliberately no DI/endpoint registration until the
// manifest schema, original atomic writer integration and H0–H4 freeze are approved.
// Only the exact authenticated Order recovery fact is usable; no guest, worker,
// cross-seller, raw claim/operation-ID or legacy evaluator fallback.
internal sealed class PromotionClaimAllocationsV2Reader(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, IEnumerable<IOrderPromotionClaimRecoveryReader> owners,
    IPromotionClaimAuthorizer reserveAuthority, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, CampaignRewardEvaluationSettings settings,
    ILogger<PromotionClaimAllocationsV2Reader> logger) : IPromotionClaimAllocationsV2
{
    internal static bool Valid(ReadPromotionClaimAllocationsRequest? request) =>
        request is not null && request.ClaimId != Guid.Empty && request.CheckoutId != Guid.Empty
        && request.CartId != Guid.Empty && request.CartVersion > 0 && request.OrderIntentId != Guid.Empty
        && request.ReserveOperationId != Guid.Empty && request.PolicyVersion > 0
        && CampaignCanonicalWriter.IsFingerprint(request.AcceptedPlanFingerprint);

    internal static bool MatchesOwner(ReadPromotionClaimAllocationsRequest request,
        OrderPromotionReserveAuthority? fact, Guid? actor) =>
        actor is Guid a && a != Guid.Empty && fact is { ReplayOnly: true }
        && fact.ActorUserId == a && fact.CustomerId != Guid.Empty
        && fact.OperationId == request.ReserveOperationId && fact.ClaimId == request.ClaimId
        && fact.IntentId == request.OrderIntentId && fact.CheckoutId == request.CheckoutId
        && fact.CartId == request.CartId && fact.CartVersion == request.CartVersion
        && fact.AcceptedPlanFingerprint == request.AcceptedPlanFingerprint && fact.PolicyVersion == request.PolicyVersion;

    public async Task<Result<PromotionClaimAllocationsSnapshot>> ReadAsync(ReadPromotionClaimAllocationsRequest request,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Valid(request)) return Failed(PromotionErrorCodes.CheckoutV2Invalid);
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && actor is Guid id && id != Guid.Empty && user.IsAuthenticated && user.UserId == actor
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current);
        bool Routed(PromotionDbContext db) => Current() && db.Database.IsNpgsql()
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);
        if (!Current()) return Unavailable();
        var budget = new CampaignRewardWorkBudget(settings);
        try
        {
            var providers = owners.Take(2).ToArray();
            if (providers.Length != 1) return Unavailable();
            // The Order recovery contract requires exactly one original ID. Read
            // by the original operation, then compare every other caller identity.
            var fact = await providers[0].ReadRecoveryAsync(
                new(request.CheckoutId, request.CartId, null, request.ReserveOperationId), token);
            if (!Current() || fact is null || !MatchesOwner(request, fact, actor)
                || fact.Material is not { Version: 1 or 2, Scope: not null, Selections: { Gifts: not null } choices } material
                || (material.Version == 2) != choices.ProtectedCouponReference.HasValue
                || material.Scope.Edition != context!.Edition.Edition.ToString()) return Unavailable();
            var s = material.Scope;
            var scope = new CampaignPolicyScope(s.DeploymentId, context!.Edition.Edition, s.TenantId, s.StoreId, s.Market);
            if (!CampaignEconomicScopeAuthority.Matches(scope, context, store)) return Unavailable();
            var max = (int)Math.Min(int.MaxValue, Math.Min(budget.RemainingWork, budget.RemainingSnapshotBytes / 256));
            if (max <= 0 || choices.Gifts.Count > max || choices.Gifts.Any(x => x is null)) return Unavailable();
            budget.ChargeWork(choices.Gifts.Count);
            budget.ChargePayload(256L * choices.Gifts.Count);
            var reserve = PromotionCheckoutV2Validation.FreezeReserve(new(fact.OperationId, fact.ClaimId, fact.CheckoutId,
                fact.IntentId, fact.CartId, fact.CartVersion, fact.IntentSchemaVersion, fact.AcceptedPlanFingerprint,
                fact.PolicyVersion, new(choices.Payment is { } pay ? new(pay.Currency, pay.MethodId) : null,
                    choices.ShippingSelectionRevision, choices.Gifts.Select(x => new CheckoutGiftSelection(x.CampaignId,
                        x.RevisionId, x.TermsFingerprint, x.BenefitId, x.RowId, x.EffectiveCommitmentId,
                        x.CompositionFingerprint)).ToArray(), choices.ProtectedCouponReference)), max);
            // Independent canonical owner reauthorization; the recovery lookup
            // isn't authority to grant a claim or trust caller-supplied scope.
            var proof = await reserveAuthority.RequireReserveAsync(reserve, token);
            if (!Current() || proof is null || proof.ReserveBinding is not { } b || b.CustomerId != fact.CustomerId
                || b.PlanId != material.PlanId || b.PolicyFingerprint != material.PolicyFingerprint || b.Generation != material.Generation
                || b.Currency != material.Currency || b.CurrencyScale != material.CurrencyScale
                || b.AcceptedFrom != material.ValidFrom || b.AcceptedUntil != material.ValidUntil
                || b.AcceptanceReference != material.AcceptanceReference) return Unavailable();
            // Always narrow to read-only recovery, never create a new reservation.
            proof = proof with { ReserveBinding = b with { ReplayOnly = true } };
            var subject = new CampaignPlanSubject(fact.ActorUserId, fact.CustomerId, null);
            await using var db = new PromotionDbContext(options);
            if (!Routed(db)) return Unavailable();
            var receipts = new PromotionReserveReceiptStore(db, commerce, stores, user, clock);
            var key = receipts.Bind(scope, proof, subject, reserve, budget, token);
            if (key is null || !key.ReplayOnly || !Routed(db)) return Unavailable();
            var result = await new PromotionClaimAllocationPrimaryReader(db, receipts).ReadAsync(key, budget, token);
            return result is not null && Routed(db) && receipts.Current(key)
                && (result.CurrentClaim.Status != PromotionClaimStatus.Reserved || clock.UtcNow < result.CurrentClaim.ExpiresAt)
                ? Result.Success(result) : Unavailable();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Read has no side effects. Missing/unavailable/corrupt original proof never
            // means NoEligible, zero discount, or success. No SQL, payload, IDs or PII in logs.
            token.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion allocation read unavailable: {FailureType}", ex.GetType().Name);
            return Unavailable();
        }
    }

    private static Result<PromotionClaimAllocationsSnapshot> Unavailable() => Failed(PromotionErrorCodes.CheckoutV2Unavailable);
    private static Result<PromotionClaimAllocationsSnapshot> Failed(string code) =>
        Result.Failure<PromotionClaimAllocationsSnapshot>(new SemanticError(code));
}
