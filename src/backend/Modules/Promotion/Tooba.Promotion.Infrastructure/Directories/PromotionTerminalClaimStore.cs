using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed class PromotionTerminalClaimStore(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce)
{
    internal sealed record TerminalFence(CampaignClaimDomainResult Domain, PromotionClaimRow? Claim,
        PromotionClaimCampaignRow? Member, DateTimeOffset DatabaseNow, IReadOnlyList<PromotionCapacityRow> LockedRows,
        PromotionCouponClaimLedger.Held? Coupon = null);

    internal sealed class TerminalMemberIdentity
    {
        public Guid CampaignId { get; set; }
        public Guid RevisionId { get; set; }
    }

    private static TerminalFence TerminalConflict() =>
        new(CampaignClaimDomainResult.Rejected(CampaignClaimDomainOutcome.Conflict), null, null, default, []);

    // Only a transaction-local receipt lease from the terminal protocol may enter this
    // path. No current-price evaluation, owner calls or new hold/capacity initialization.
    internal async Task<TerminalFence?> LockTerminalAsync(PromotionTerminalReceiptStore.Lease lease,
        CampaignRewardWorkBudget budget, bool skipLocked, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tx = db.Database.CurrentTransaction;
        if (lease is null || budget is null || !db.Database.IsNpgsql() || tx is null
            || !ReferenceEquals(tx, lease.Transaction) || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted
            || db.ChangeTracker.HasChanges()) return null;
        var key = lease.Identity; var cmd = key.Command;
        bool Current() => ReferenceEquals(tx, db.Database.CurrentTransaction)
            && ReferenceEquals(key.Context, commerce.Current) && ReferenceEquals(key.Store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(key.Scope, key.Context, key.Store);
        if (!Current() || key.ReplayOnly || skipLocked && cmd.Operation != PromotionClaimOperation.Expire)
            return null;

        // A read-only immutable membership hint before acquiring generation/campaign locks;
        // all identifiers and subject scope are predicates, not post-read guesses.
        var hint = await db.Database.SqlQuery<TerminalMemberIdentity>($"""
            SELECT m.campaign_id AS "CampaignId", m.revision_id AS "RevisionId"
            FROM promotion.promotion_claim_campaigns m JOIN promotion.promotion_claims c ON c.claim_id=m.claim_id
            WHERE c.claim_id={cmd.ClaimId} AND c.scope_fingerprint={key.Namespace} AND c.checkout_id={cmd.CheckoutId}
              AND c.order_intent_id={cmd.OrderIntentId} AND c.cart_id={key.CartId}
              AND c.actor_user_id={key.Subject.ActorUserId} AND c.customer_id={key.Subject.CustomerId} AND c.guest_binding IS NULL
            """).ToArrayAsync(token);
        if (!Current()) return null;
        if (hint.Length == 0) return TerminalConflict();
        // The existing ux_pcc_single_campaign is mandatory. Do not support historical combination by inference.
        if (hint.Length != 1 || hint[0].CampaignId == Guid.Empty || hint[0].RevisionId == Guid.Empty) return null;
        var campaign = hint[0].CampaignId;
        var generation = await db.Database.SqlQuery<long>($"""
            SELECT version AS "Value" FROM promotion.promotion_generation WHERE id=1 FOR SHARE
            """).ToArrayAsync(token);
        if (generation.Length != 1 || generation[0] <= 0 || !Current()) return null;
        // Lock the current commercial/state rows to preserve global ordering. A later
        // closed/revoked/new revision does not erase an older valid reservation. The
        // independently verified terminal lifecycle proof, not the latest price, governs.
        var states = await db.Database.SqlQuery<Guid>($"""
            SELECT s.campaign_id AS "Value"
            FROM promotion.campaign_execution_state s JOIN promotion.commercial_campaigns c ON c.campaign_id=s.campaign_id
            WHERE s.campaign_id={campaign} ORDER BY s.campaign_id FOR SHARE OF c,s
            """).ToArrayAsync(token);
        if (states.Length != 1 || states[0] != campaign || !Current()) return null;
        // Reaper may skip only the claim row after receipt/generation/state locks. A skipped
        // claim is a technical no-effect exit, NOT a finalized conflict or an expiry result.
        FormattableString claimQuery = skipLocked ? (FormattableString)$"""
            SELECT * FROM promotion.promotion_claims WHERE claim_id={cmd.ClaimId}
              AND scope_fingerprint={key.Namespace} AND checkout_id={cmd.CheckoutId} AND order_intent_id={cmd.OrderIntentId}
              AND cart_id={key.CartId} AND actor_user_id={key.Subject.ActorUserId} AND customer_id={key.Subject.CustomerId}
              AND guest_binding IS NULL FOR UPDATE SKIP LOCKED
            """ : (FormattableString)$"""
            SELECT * FROM promotion.promotion_claims WHERE claim_id={cmd.ClaimId}
              AND scope_fingerprint={key.Namespace} AND checkout_id={cmd.CheckoutId} AND order_intent_id={cmd.OrderIntentId}
              AND cart_id={key.CartId} AND actor_user_id={key.Subject.ActorUserId} AND customer_id={key.Subject.CustomerId}
              AND guest_binding IS NULL FOR UPDATE
            """;
        var claims = await db.Set<PromotionClaimRow>().FromSqlInterpolated(claimQuery).AsNoTracking().ToArrayAsync(token);
        if (claims.Length != 1 || !Current()) return null;
        var claim = claims[0];
        if (key.ExpectedExpiresAt is { } expectedExpiry && expectedExpiry != claim.ExpiresAt) return null;
        if (claim.Status != "reserved" || claim.Version != cmd.ExpectedVersion) return TerminalConflict();

        // Recheck the exact original immutable member, publication and admission proof under
        // the claim lock. No current campaign proof can substitute for the original one.
        var members = await db.Set<PromotionClaimCampaignRow>().FromSqlInterpolated($"""
            SELECT m.* FROM promotion.promotion_claim_campaigns m
            JOIN promotion.campaign_publications p ON p.campaign_id=m.campaign_id AND p.revision_id=m.revision_id
            JOIN promotion.campaign_economic_admission_proofs a ON a.campaign_id=m.campaign_id AND a.epoch=m.epoch
            WHERE m.claim_id={cmd.ClaimId} AND m.campaign_id={campaign} AND m.revision_id={hint[0].RevisionId}
              AND m.order_id IS NULL AND p.scope_fingerprint={key.Namespace} AND p.deployment_id={key.Scope.DeploymentId}
              AND p.edition={key.Scope.Edition.ToString()} AND p.tenant_id IS NOT DISTINCT FROM {key.Scope.TenantId}
              AND p.store_id={key.Scope.StoreId} AND p.market={key.Scope.Market}
              AND p.terms_fingerprint=m.terms_fingerprint AND p.payload_hash=m.payload_hash
              AND p.publication_version=m.publication_version AND p.policy_version=m.policy_version
              AND p.policy_fingerprint=m.policy_fingerprint AND p.currency={claim.Currency} AND p.currency_scale={claim.CurrencyScale}
              AND a.revision_id=m.revision_id AND a.commercial_revision=m.commercial_revision AND a.evidence_hash=m.evidence_hash
              AND a.valid_until >= m.window_until
            """).AsNoTracking().ToArrayAsync(token);
        if (members.Length != 1 || !Current()) return null;
        var member = members[0];
        if (member.PolicyVersion != claim.PolicyVersion || member.PolicyFingerprint != claim.PolicyFingerprint
            || member.WindowFrom != claim.AcceptedFrom || member.WindowUntil != claim.ExpiresAt) return null;

        var coupon = await new PromotionCouponClaimLedger(db).LockTerminalAsync(key.Namespace, key.Scope, claim, member, token);
        if (!coupon.Complete || !Current()) return null;
        // Only the original positive demand set, never every campaign/bucket/allocation.
        // One sentinel row beyond budget prevents truncation from becoming a partial release.
        var take = budget.BoundedTake(8);
        var demands = await db.Set<PromotionClaimDemandRow>().AsNoTracking()
            .Where(x => x.ClaimId == cmd.ClaimId && x.CampaignId == campaign)
            .OrderBy(x => x.BucketKey).Take(take).ToArrayAsync(token);
        if (demands.Length == 0 || demands.Length >= take || !Current()) return null;
        budget.ChargeWork(8L * demands.Length);
        budget.ChargePayload(256L * demands.Length);
        var byKey = new Dictionary<string, PromotionClaimDemandRow>(StringComparer.Ordinal);
        foreach (var d in demands)
        {
            token.ThrowIfCancellationRequested();
            if (d.Units <= 0 || string.IsNullOrWhiteSpace(d.BucketKey) || !byKey.TryAdd(d.BucketKey, d)) return null;
            budget.ChargePayload(4L * d.BucketKey.Length);
        }
        var keys = byKey.Keys.ToArray();
        var rows = await db.Set<PromotionCapacityRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_capacity
            WHERE campaign_id={campaign} AND bucket_key=ANY({keys})
            ORDER BY bucket_key COLLATE "C" FOR UPDATE
            """).AsNoTracking().ToArrayAsync(token);
        if (rows.Length != demands.Length || !Current()) return null;
        var time = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value"
            """).ToArrayAsync(token);
        if (time.Length != 1 || !Current() || time[0] < key.ValidFrom || time[0] >= key.ValidUntil) return null;
        var now = time[0];
        // An early sweep or missing late-commit barrier is not a definitive receipt:
        // the same deterministic operation must remain retryable when proper proof exists.
        if (cmd.Operation == PromotionClaimOperation.Expire && now < claim.ExpiresAt
            || cmd.Operation == PromotionClaimOperation.Commit && now >= claim.ExpiresAt && key.ExpiryBarrierReference is null)
            return null;
        var balances = new List<CampaignClaimBucketBalance>(rows.Length);
        var frozen = new List<CampaignClaimFrozenDemand>(rows.Length);
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            if (!byKey.Remove(row.BucketKey, out var demand) || row.DefinitionVersion != demand.DefinitionVersion
                || row.Scale != demand.Scale || row.CampaignId != campaign) return null;
            var identity = new CampaignSelectedMovementIdentity((CampaignSelectedMovementKind)row.Kind,
                row.CampaignId, row.Currency, row.FunderRole, row.ProviderId, row.CustomerId, row.Period, row.WindowStart);
            if (!CampaignCapacityBucketKey.Matches(identity, row.BucketKey, row.Scale)) return null;
            balances.Add(new(row.BucketKey, identity, row.Scale, row.LimitMode, row.EffectiveLimitUnits, row.Reserved, row.Consumed, row.Version));
            frozen.Add(new(row.BucketKey, identity, row.Scale, demand.Units));
        }
        if (byKey.Count != 0) return null;
        var header = new CampaignPlanHeader(key.Scope, key.Subject, claim.CartId, claim.CartVersion, claim.CheckoutId,
            claim.OrderIntentId, claim.Currency, claim.CurrencyScale, new(claim.PolicyVersion, claim.PolicyFingerprint),
            claim.Generation, claim.AcceptedFrom, claim.ExpiresAt);
        var domainState = new CampaignClaimDomainState(claim.ClaimId, header, new(claim.PlanId, claim.AcceptedFingerprint),
            PromotionClaimStatus.Reserved, claim.Version, claim.CreatedAt, claim.ExpiresAt, claim.ConsumedOrderId, claim.TerminalAt, frozen);
        var result = CampaignClaimLifecycle.Transition(domainState, key.DomainAuthority, balances, now, budget, token);
        return Current() ? new(result, claim, member, now, rows, coupon.Coupon) : null;
    }
}
