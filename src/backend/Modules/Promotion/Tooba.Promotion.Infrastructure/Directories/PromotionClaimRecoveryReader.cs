using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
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

internal sealed record PromotionClaimRecoveryResult(PromotionClaimReadResult? Value = null, string? ErrorCode = null);

/// <summary>Authenticated buyer or exact scoped terminal-worker read-only recovery. Claim lookup requires the exact durable original
/// Order intent; operation lookup additionally verifies the exact independent canonical command.
/// Never returns a receipt from a request-supplied principal, customer, namespace or arbitrary ID.</summary>
internal sealed class PromotionClaimRecoveryReader(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, IOrderPromotionClaimRecoveryReader owner,
    IPromotionClaimAuthorizer reserveAuthority, PromotionTerminalOwnerAuthority terminalAuthority)
{
    private static PromotionClaimRecoveryResult Unavailable() => new(ErrorCode: PromotionErrorCodes.CheckoutV2Unavailable);
    private static PromotionClaimRecoveryResult Unknown() => new(ErrorCode: PromotionErrorCodes.CheckoutV2UnknownOutcome);

    internal async Task<PromotionClaimRecoveryResult> ReadAsync(GetPromotionClaimRequest request,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try { PromotionCheckoutV2Validation.RequireRecovery(request); }
        catch (ContractOperationException) { return new(ErrorCode: PromotionErrorCodes.CheckoutV2Invalid); }
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        var authenticated = user.IsAuthenticated;
        bool Current() => System.Transactions.Transaction.Current is null && context is not null && store is not null
            && user.IsAuthenticated == authenticated && user.UserId == actor
            && (authenticated ? actor.HasValue && actor.Value != Guid.Empty
                : actor is null && request.OperationId.HasValue && request.ClaimId is null)
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current);
        if (!Current() || budget is null || request.GuestSecret is not null) return Unavailable();
        bool Routed(PromotionDbContext db) => Current() && db.Database.IsNpgsql()
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);

        try
        {
            // Never grant worker reserve/claim reads. Only independently authorized exact
            // terminal operation recovery below can cross the unauthenticated service boundary.
            var fact = authenticated ? await owner.ReadRecoveryAsync(
                new(request.CheckoutId, request.CartId, request.ClaimId, request.OperationId), token) : null;
            if (!Current()) return Unavailable();
            if (fact is not null)
            {
                if (fact.Material is not { Scope: not null, Selections: { Gifts: not null } choices } material
                    || !fact.ReplayOnly || fact.ActorUserId != actor || fact.CustomerId == Guid.Empty
                    || fact.ClaimId == Guid.Empty || fact.IntentId == Guid.Empty || fact.OperationId == Guid.Empty
                    || fact.CartId != request.CartId || fact.CheckoutId != request.CheckoutId
                    || request.ClaimId.HasValue && fact.ClaimId != request.ClaimId
                    || request.OperationId.HasValue && fact.OperationId != request.OperationId
                    || material.Scope.Edition != context!.Edition.Edition.ToString()) return Unavailable();
                var s = material.Scope;
                var scope = new CampaignPolicyScope(s.DeploymentId, context.Edition.Edition, s.TenantId, s.StoreId, s.Market);
                if (!CampaignEconomicScopeAuthority.Matches(scope, context, store)) return Unavailable();
                var subject = new CampaignPlanSubject(fact.ActorUserId, fact.CustomerId, null);
                var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token);

                // For a claim-only read, no price, gift, candidate, receipt or Order event evaluation is needed.
                PromotionClaimReceipt? receipt = null;
                PromotionClaimAuthorization? proof = null;
                ReservePromotionClaimRequest? reserve = null;
                if (request.OperationId.HasValue)
                {
                    var max = (int)Math.Min(int.MaxValue, Math.Min(budget.RemainingWork, budget.RemainingSnapshotBytes / 256));
                    if (max <= 0 || choices.Gifts.Count > max || choices.Gifts.Any(x => x is null)) return Unavailable();
                    budget.ChargeWork(choices.Gifts.Count); budget.ChargePayload(256L * choices.Gifts.Count);
                    reserve = PromotionCheckoutV2Validation.FreezeReserve(new(fact.OperationId, fact.ClaimId, fact.CheckoutId,
                        fact.IntentId, fact.CartId, fact.CartVersion, fact.IntentSchemaVersion, fact.AcceptedPlanFingerprint,
                        fact.PolicyVersion, new(choices.Payment is { } pay ? new(pay.Currency, pay.MethodId) : null,
                            choices.ShippingSelectionRevision, choices.Gifts.Select(x => new CheckoutGiftSelection(x.CampaignId,
                                x.RevisionId, x.TermsFingerprint, x.BenefitId, x.RowId, x.EffectiveCommitmentId,
                                x.CompositionFingerprint)).ToArray(), choices.ProtectedCouponReference)), max);
                    proof = await reserveAuthority.RequireReserveAsync(reserve, token);
                    if (!Current() || proof is null || proof.ReserveBinding is not { } b || b.CustomerId != fact.CustomerId
                        || b.PlanId != material.PlanId || b.PolicyFingerprint != material.PolicyFingerprint
                        || b.Generation != material.Generation || b.Currency != material.Currency || b.CurrencyScale != material.CurrencyScale
                        || b.AcceptedFrom != material.ValidFrom || b.AcceptedUntil != material.ValidUntil
                        || b.AcceptanceReference != material.AcceptanceReference) return Unavailable();
                    // Never acquire or finalize, even if this is an unexpired ReservePending record.
                    proof = proof with { ReserveBinding = b with { ReplayOnly = true } };
                }
                await using var db = new PromotionDbContext(options);
                if (!Routed(db)) return Unavailable();
                if (reserve is not null)
                {
                    var receipts = new PromotionReserveReceiptStore(db, commerce, stores, user, clock);
                    var key = receipts.Bind(scope, proof!, subject, reserve, budget, token);
                    if (key is null) return Unavailable();
                    var result = await receipts.LookupPrimaryAsync(key, token);
                    if (!Current() || result.Disposition != ReserveReceiptDisposition.Replay || result.Stored is null
                        || PromotionReserveReceiptStore.Decode(key, result.Stored) is not { } exact) return Unknown();
                    receipt = exact;
                }
                var row = await ReadClaimAsync(db, ns, subject, fact.ClaimId, fact.CheckoutId, fact.CartId, fact.IntentId, token);
                if (!Current() || proof is not null && (clock.UtcNow < proof.ValidFrom || clock.UtcNow >= proof.ValidUntil))
                    return Unavailable();
                if (row is not null && (row.CartVersion != fact.CartVersion || row.PlanId != material.PlanId
                    || row.AcceptedFingerprint != fact.AcceptedPlanFingerprint || row.PolicyVersion != fact.PolicyVersion
                    || row.PolicyFingerprint != material.PolicyFingerprint || row.Generation != material.Generation
                    || row.Currency != material.Currency || row.CurrencyScale != material.CurrencyScale
                    || row.AcceptedFrom != material.ValidFrom || row.ExpiresAt != material.ValidUntil)) return Unavailable();
                return Project(row, receipt, material.ValidUntil);
            }

            // A terminal operation is not discoverable by raw receipt ID. Require the independently
            // verified Order lifecycle fact for that exact operation, checkout, buyer and cart.
            if (request.OperationId is not Guid op) return Unavailable();
            var terminal = await terminalAuthority.ReadAsync(new(op, request.CheckoutId, null, null, request.CartId),
                null, budget, token);
            if (!Current() || terminal is null || authenticated && terminal.Subject.ActorUserId != actor
                || terminal.Proof.CartId != request.CartId
                || !authenticated && terminal.Command.Operation is not (PromotionClaimOperation.Commit or PromotionClaimOperation.Release))
                return Unavailable();
            await using var terminalDb = new PromotionDbContext(options);
            if (!Routed(terminalDb)) return Unavailable();
            var terminalReceipts = new PromotionTerminalReceiptStore(terminalDb, commerce, stores, user, clock);
            var terminalKey = terminalReceipts.Bind(terminal.Scope, terminal.Proof, terminal.Subject, terminal.Command, budget, token);
            if (terminalKey is null) return Unavailable();
            var stored = await terminalReceipts.LookupPrimaryAsync(terminalKey, token);
            if (stored.Disposition != TerminalReceiptDisposition.Replay || stored.Stored is null
                || PromotionTerminalReceiptStore.Decode(terminalKey, stored.Stored) is not { } terminalReceipt) return Unknown();
            var claim = await ReadClaimAsync(terminalDb, terminalKey.Namespace, terminal.Subject, terminal.Command.ClaimId,
                request.CheckoutId, request.CartId, terminal.Command.OrderIntentId, token);
            return Current() && terminalReceipts.Current(terminalKey) ? Project(claim, terminalReceipt, terminal.ExpiresAt) : Unavailable();
        }
        catch (Exception ex) when (ex is ContractOperationException or CampaignCompositionBudgetExceededException or NpgsqlException)
        {
            token.ThrowIfCancellationRequested();
            return Unavailable();
        }
    }

    private static Task<PromotionClaimRow?> ReadClaimAsync(PromotionDbContext db, string ns, CampaignPlanSubject subject,
        Guid claim, Guid checkout, Guid cart, Guid intent, CancellationToken token) =>
        db.Set<PromotionClaimRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_claims WHERE claim_id={claim} AND scope_fingerprint={ns}
                AND checkout_id={checkout} AND cart_id={cart} AND order_intent_id={intent}
                AND actor_user_id={subject.ActorUserId} AND customer_id={subject.CustomerId} AND guest_binding IS NULL
                AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);

    // Immutable operation receipt and current durable snapshot are intentionally separate.
    // For example a reserved v1 receipt remains identical after the claim becomes consumed v2.
    internal static PromotionClaimRecoveryResult Project(PromotionClaimRow? row, PromotionClaimReceipt? receipt, DateTimeOffset expires)
    {
        if (row is null)
            return receipt is { Claim: null, RejectionCode: not null } ? new(new(null, receipt)) : Unavailable();
        if (row.ExpiresAt != expires || row.ClaimId == Guid.Empty || row.CheckoutId == Guid.Empty) return Unavailable();
        var status = (row.Status, row.Version) switch
        {
            ("reserved", 1) => PromotionClaimStatus.Reserved,
            ("consumed", 2) => PromotionClaimStatus.Consumed,
            ("released", 2) => PromotionClaimStatus.Released,
            ("expired", 2) => PromotionClaimStatus.Expired,
            _ => PromotionClaimStatus.Unknown
        };
        if (status == PromotionClaimStatus.Unknown || receipt is not null && receipt.ClaimId != row.ClaimId) return Unavailable();
        var snapshot = new PromotionClaimSnapshot(row.ClaimId, row.CheckoutId, status, row.Version, row.ExpiresAt);
        if (receipt?.Claim is { } original && (original.ClaimId != snapshot.ClaimId || original.CheckoutId != snapshot.CheckoutId
            || original.ExpiresAt != snapshot.ExpiresAt || original.Version > snapshot.Version
            || original.Version == snapshot.Version && original != snapshot)) return Unavailable();
        return new(new(snapshot, receipt));
    }
}
