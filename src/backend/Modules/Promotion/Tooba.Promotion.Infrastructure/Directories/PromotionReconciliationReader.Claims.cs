using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Events;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class PromotionReconciliationReader
{
    internal sealed class ClaimProjection
    {
        public Guid ClaimId { get; set; }
        public Guid CheckoutId { get; set; }
        public Guid? CampaignId { get; set; }
        public string Status { get; set; } = "";
        public long Version { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? TerminalAt { get; set; }
        public Guid? OrderId { get; set; }
        public Guid? ReserveOperation { get; set; }
        public Guid? TerminalOperation { get; set; }
        public int FaultMask { get; set; }
        internal PromotionClaimStatus State => (Status, Version) switch
        {
            ("reserved", 1) => PromotionClaimStatus.Reserved,
            ("consumed", 2) => PromotionClaimStatus.Consumed,
            ("released", 2) => PromotionClaimStatus.Released,
            ("expired", 2) => PromotionClaimStatus.Expired,
            _ => PromotionClaimStatus.Unknown
        };
    }

    internal sealed class ReceiptProjection
    {
        public Guid? ClaimId { get; set; }
        public Guid OperationId { get; set; }
        public string TrustedNamespace { get; set; } = "";
        public string PrincipalScope { get; set; } = "";
        public string Kind { get; set; } = "";
        public string ResultCode { get; set; } = "";
        public long? ResultVersion { get; set; }
        public int ReceiptSchema { get; set; }
        public string Payload { get; set; } = "";
        public DateTimeOffset CommittedAt { get; set; }
    }

    private static readonly JsonSerializerOptions ReceiptJson = new(JsonSerializerDefaults.Web)
        { MaxDepth = 12, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    private static async Task<LanePage> ReadClaimPageAsync(PromotionDbContext db, CampaignPolicyScope scope, string ns,
        PromotionReconciliationCursor cursor, int limit, PageFaults faults, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT claim_id AS "Value" FROM promotion.promotion_claims
            WHERE scope_fingerprint={ns} AND claim_id>{cursor.AfterId} ORDER BY claim_id LIMIT {limit}
            """).ToArrayAsync(ct);
        if (ids.Length == 0) return new(0, new(scope, PromotionReconciliationLane.Buckets));
        var claims = await ReadClaimProjectionsAsync(db, ns, ids, ct);
        if (claims.Length != ids.Length) throw new CampaignRewardResourceLimitException();
        // Only successful/late-commit receipts have a claim FK. Conflict/rejections without
        // effects intentionally have none; they do not count towards the expected 1 or 2.
        var rows = await db.Database.SqlQuery<ReceiptProjection>($"""
            SELECT claim_id AS "ClaimId", operation_id AS "OperationId", trusted_namespace AS "TrustedNamespace",
                principal_scope AS "PrincipalScope", kind AS "Kind", result_code AS "ResultCode", result_version AS "ResultVersion", receipt_schema AS "ReceiptSchema",
                CASE WHEN octet_length(result_payload)<=4096 THEN result_payload ELSE '' END AS "Payload",
                committed_at AS "CommittedAt"
            FROM promotion.promotion_operation_receipts WHERE claim_id=ANY({ids}) LIMIT {2 * ids.Length + 1}
            """).ToArrayAsync(ct);
        if (rows.Length > 2 * ids.Length) faults.Add(PromotionReconciliationFault.Receipt);
        var receipts = rows.ToLookup(x => x.ClaimId);
        var expectedEvents = new Dictionary<Guid, (ClaimProjection Claim, long Version)>();
        foreach (var c in claims)
        {
            ct.ThrowIfCancellationRequested();
            var mask = (PromotionReconciliationFault)c.FaultMask;
            var reserve = EventId(ns, c, 1, budget, ct);
            var terminal = c.Version == 2 ? EventId(ns, c, 2, budget, ct) : null;
            if (reserve is Guid reserveId && !expectedEvents.TryAdd(reserveId, (c, 1))) mask |= PromotionReconciliationFault.Outbox;
            if (terminal is Guid terminalId && !expectedEvents.TryAdd(terminalId, (c, 2))) mask |= PromotionReconciliationFault.Outbox;
            var rs = receipts[c.ClaimId].ToArray();
            if (rs.Length != c.Version || rs.Select(x => x.PrincipalScope).Distinct(StringComparer.Ordinal).Count() != 1 || reserve is null || !ValidReceipt(ns, c, rs, 1, reserve.Value)
                || c.Version == 2 && (terminal is null || !ValidReceipt(ns, c, rs, 2, terminal.Value)))
                mask |= PromotionReconciliationFault.Receipt;
            faults.Add(mask);
        }
        var eventIds = expectedEvents.Keys.ToArray();
        var events = await ReadEventsByIdsAsync(db, ns, eventIds, ct);
        var found = new HashSet<Guid>();
        foreach (var e in events)
        {
            if (!expectedEvents.TryGetValue(e.Id, out var expected) || !found.Add(e.Id)
                || !ValidEvent(scope, ns, expected.Claim, expected.Version, e, budget, ct))
                faults.Add(PromotionReconciliationFault.Outbox);
        }
        if (found.Count != expectedEvents.Count) faults.Add(PromotionReconciliationFault.Outbox);
        return new(ids.Length, ids.Length == limit ? new(scope, PromotionReconciliationLane.Claims, ids[^1])
            : new(scope, PromotionReconciliationLane.Buckets));
    }

    private static async Task<ClaimProjection[]> ReadClaimProjectionsAsync(PromotionDbContext db, string ns, Guid[] ids, CancellationToken ct) =>
        await db.Database.SqlQuery<ClaimProjection>($"""
            SELECT c.claim_id AS "ClaimId",c.checkout_id AS "CheckoutId",m.campaign_id AS "CampaignId",
                c.status AS "Status",c.version AS "Version",c.created_at AS "CreatedAt",c.expires_at AS "ExpiresAt",
                c.terminal_at AS "TerminalAt",c.consumed_order_id AS "OrderId",r.operation_id AS "ReserveOperation",
                t.operation_id AS "TerminalOperation",
                (CASE WHEN m.campaign_id IS NULL OR p.scope_fingerprint IS DISTINCT FROM c.scope_fingerprint
                      OR m.order_id IS DISTINCT FROM c.consumed_order_id
                      OR m.policy_version IS DISTINCT FROM c.policy_version OR m.policy_fingerprint IS DISTINCT FROM c.policy_fingerprint
                      OR m.window_from IS DISTINCT FROM c.accepted_from OR m.window_until IS DISTINCT FROM c.expires_at
                   THEN 2 ELSE 0 END
                + CASE WHEN NOT EXISTS (SELECT 1 FROM promotion.promotion_claim_demands d WHERE d.claim_id=c.claim_id)
                    OR EXISTS (SELECT 1 FROM promotion.promotion_claim_demands d
                        LEFT JOIN promotion.promotion_capacity b ON b.campaign_id=d.campaign_id AND b.bucket_key=d.bucket_key
                        WHERE d.claim_id=c.claim_id AND (d.campaign_id IS DISTINCT FROM m.campaign_id OR d.units<=0
                          OR b.bucket_key IS NULL OR d.scale IS DISTINCT FROM b.scale OR d.definition_version IS DISTINCT FROM b.definition_version))
                    THEN 4 ELSE 0 END
                + CASE WHEN r.operation_id IS NULL OR (c.version=2 AND t.operation_id IS NULL)
                    OR (c.version=1 AND t.operation_id IS NOT NULL)
                    OR EXISTS (
                      SELECT 1 FROM promotion.promotion_claim_demands d
                      LEFT JOIN promotion.promotion_capacity_movements j1 ON j1.claim_id=d.claim_id AND j1.campaign_id=d.campaign_id
                        AND j1.bucket_key=d.bucket_key AND j1.transition_version=1
                      LEFT JOIN promotion.promotion_capacity_movements j2 ON j2.claim_id=d.claim_id AND j2.campaign_id=d.campaign_id
                        AND j2.bucket_key=d.bucket_key AND j2.transition_version=2
                      WHERE d.claim_id=c.claim_id AND
                       (j1.operation_id IS DISTINCT FROM r.operation_id OR j1.kind IS DISTINCT FROM 'reserve'
                         OR j1.reserved_delta IS DISTINCT FROM d.units OR j1.consumed_delta IS DISTINCT FROM 0::bigint
                         OR j1.occurred_at IS DISTINCT FROM c.created_at OR j1.reason IS NOT NULL
                         OR c.version=1 AND j2.operation_id IS NOT NULL
                         OR c.version=2 AND (j2.operation_id IS DISTINCT FROM t.operation_id
                            OR j2.reserved_delta IS DISTINCT FROM -d.units
                            OR j2.consumed_delta IS DISTINCT FROM CASE WHEN c.status='consumed' THEN d.units ELSE 0::bigint END
                            OR j2.kind IS DISTINCT FROM CASE c.status WHEN 'consumed' THEN 'consume' WHEN 'released' THEN 'release' ELSE 'expire' END
                            OR j2.occurred_at IS DISTINCT FROM c.terminal_at OR j2.reason IS DISTINCT FROM c.terminal_reason)))
                    THEN 8 ELSE 0 END
                + CASE WHEN
                    ((l.claim_policy IS NOT DISTINCT FROM 'code') <> (cr.claim_id IS NOT NULL))
                    OR (cr.claim_id IS NOT NULL AND (
                        ct.token_id IS NULL OR cb.reference_id IS NULL
                        OR ct.scope_fingerprint IS DISTINCT FROM c.scope_fingerprint
                        OR ct.campaign_id IS DISTINCT FROM m.campaign_id OR cr.campaign_id IS DISTINCT FROM m.campaign_id
                        OR ct.revision_id IS DISTINCT FROM m.revision_id OR ct.commercial_revision IS DISTINCT FROM m.commercial_revision
                        OR ct.policy_version IS DISTINCT FROM c.policy_version OR ct.policy_fingerprint IS DISTINCT FROM c.policy_fingerprint
                        OR cb.token_id IS DISTINCT FROM ct.token_id OR cb.cart_id IS DISTINCT FROM c.cart_id
                        OR cb.cart_version IS DISTINCT FROM c.cart_version OR cb.actor_user_id IS DISTINCT FROM c.actor_user_id
                        OR cb.customer_id IS DISTINCT FROM c.customer_id OR cb.guest_binding IS DISTINCT FROM c.guest_binding
                        OR cb.valid_from > c.created_at OR cb.valid_until < c.expires_at
                        OR ct.valid_from > c.created_at OR ct.valid_until < c.expires_at
                        OR cr.frozen_reuse IS DISTINCT FROM ct.reuse_mode
                        OR cr.claim_version IS DISTINCT FROM c.version
                        OR cr.status IS DISTINCT FROM CASE c.status WHEN 'consumed' THEN 'committed' ELSE c.status END
                        OR cr.reserve_operation_id IS DISTINCT FROM r.operation_id OR cr.reserved_at IS DISTINCT FROM c.created_at
                        OR cr.terminal_operation_id IS DISTINCT FROM t.operation_id OR cr.terminal_at IS DISTINCT FROM c.terminal_at
                        OR cr.spent_use IS DISTINCT FROM (c.version=2 AND (c.status='consumed' OR cr.frozen_reuse=2))
                        OR cm1.token_id IS DISTINCT FROM ct.token_id OR cm1.operation_id IS DISTINCT FROM r.operation_id
                        OR cm1.kind IS DISTINCT FROM 'reserve' OR cm1.reserved_delta IS DISTINCT FROM 1::bigint
                        OR cm1.spent_delta IS DISTINCT FROM 0::bigint OR cm1.occurred_at IS DISTINCT FROM c.created_at
                        OR (c.version=1 AND cm2.claim_id IS NOT NULL)
                        OR (c.version=2 AND (cm2.token_id IS DISTINCT FROM ct.token_id
                            OR cm2.operation_id IS DISTINCT FROM t.operation_id OR cm2.reserved_delta IS DISTINCT FROM -1::bigint
                            OR cm2.spent_delta IS DISTINCT FROM CASE WHEN cr.spent_use THEN 1::bigint ELSE 0::bigint END
                            OR cm2.kind IS DISTINCT FROM CASE c.status WHEN 'consumed' THEN 'commit' WHEN 'released' THEN 'release' ELSE 'expire' END
                            OR cm2.occurred_at IS DISTINCT FROM c.terminal_at))))
                    OR (cr.claim_id IS NULL AND (cm1.claim_id IS NOT NULL OR cm2.claim_id IS NOT NULL))
                    THEN 1 ELSE 0 END) AS "FaultMask"
            FROM promotion.promotion_claims c
            LEFT JOIN promotion.promotion_claim_campaigns m ON m.claim_id=c.claim_id
            LEFT JOIN promotion.campaign_publications p ON p.campaign_id=m.campaign_id AND p.revision_id=m.revision_id
            LEFT JOIN promotion.campaign_limits l ON l.revision_id=m.revision_id
            LEFT JOIN promotion.promotion_coupon_redemptions cr ON cr.claim_id=c.claim_id
            LEFT JOIN promotion.promotion_coupon_tokens ct ON ct.token_id=cr.token_id
            LEFT JOIN promotion.promotion_coupon_bindings cb ON cb.reference_id=cr.reference_id
            LEFT JOIN promotion.promotion_coupon_movements cm1 ON cm1.claim_id=c.claim_id AND cm1.transition_version=1
            LEFT JOIN promotion.promotion_coupon_movements cm2 ON cm2.claim_id=c.claim_id AND cm2.transition_version=2
            LEFT JOIN LATERAL (SELECT operation_id FROM promotion.promotion_capacity_movements
                WHERE claim_id=c.claim_id AND transition_version=1 ORDER BY campaign_id,bucket_key LIMIT 1) r ON true
            LEFT JOIN LATERAL (SELECT operation_id FROM promotion.promotion_capacity_movements
                WHERE claim_id=c.claim_id AND transition_version=2 ORDER BY campaign_id,bucket_key LIMIT 1) t ON true
            WHERE c.scope_fingerprint={ns} AND c.claim_id=ANY({ids})
            """).ToArrayAsync(ct);

    private static Guid? EventId(string ns, ClaimProjection c, long version, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        if (version == 1 && c.ReserveOperation is Guid op && op != Guid.Empty)
            return PromotionClaimEventIdentity.Reserved(ns, c.ClaimId, op, budget, token);
        if (version == 2 && c.Version == 2 && c.State is (PromotionClaimStatus.Consumed or PromotionClaimStatus.Released or PromotionClaimStatus.Expired))
            return PromotionClaimEventIdentity.Terminal(ns, c.ClaimId, c.State, budget, token);
        return null;
    }

    private static bool ValidReceipt(string ns, ClaimProjection c, ReceiptProjection[] rows, long version, Guid expectedEvent)
    {
        var matches = rows.Where(x => x.ResultVersion == version).Take(2).ToArray();
        if (matches.Length != 1) return false;
        var r = matches[0];
        if (r.ClaimId != c.ClaimId || r.TrustedNamespace != ns || r.OperationId == Guid.Empty || r.ReceiptSchema != 1
            || r.Payload.Length is 0 or > 4096 || r.OperationId != (version == 1 ? c.ReserveOperation : c.TerminalOperation)) return false;
        var state = version == 1 ? PromotionClaimStatus.Reserved : c.State;
        var code = state switch
        {
            PromotionClaimStatus.Reserved => "reserved", PromotionClaimStatus.Consumed => "consumed",
            PromotionClaimStatus.Released => "released", PromotionClaimStatus.Expired => "expired", _ => ""
        };
        var late = state == PromotionClaimStatus.Expired && r.Kind == "commit";
        var expectedKind = state switch
        {
            PromotionClaimStatus.Reserved => "reserve", PromotionClaimStatus.Consumed => "commit",
            PromotionClaimStatus.Released => "release", PromotionClaimStatus.Expired => late ? "commit" : "expire", _ => ""
        };
        if (r.Kind != expectedKind || r.ResultCode != (late ? PromotionErrorCodes.CheckoutV2Stale : code)
            || r.CommittedAt < (version == 1 ? c.CreatedAt : c.TerminalAt)
            || (state is PromotionClaimStatus.Reserved or PromotionClaimStatus.Consumed) && r.CommittedAt >= c.ExpiresAt
            || state == PromotionClaimStatus.Expired && r.CommittedAt < c.ExpiresAt) return false;
        try
        {
            var receipt = JsonSerializer.Deserialize<PromotionClaimReceipt>(r.Payload, ReceiptJson);
            return receipt is not null && receipt.OperationId == r.OperationId && receipt.ClaimId == c.ClaimId
                && receipt.EventId == expectedEvent && receipt.Claim == new PromotionClaimSnapshot(c.ClaimId, c.CheckoutId, state, version, c.ExpiresAt)
                && receipt.RejectionCode == (late ? PromotionErrorCodes.CheckoutV2Stale : null);
        }
        catch (JsonException) { return false; }
    }
}
