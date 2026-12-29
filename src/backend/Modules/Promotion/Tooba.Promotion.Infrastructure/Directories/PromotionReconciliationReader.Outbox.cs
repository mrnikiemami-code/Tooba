using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Events;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class PromotionReconciliationReader
{
    internal sealed class EventProjection
    {
        public Guid Id { get; set; }
        public string EventType { get; set; } = "";
        public string Payload { get; set; } = "";
        public string DeploymentId { get; set; } = "";
        public string Edition { get; set; } = "";
        public string? TenantId { get; set; }
        public int Version { get; set; }
        public DateTimeOffset OccurredAt { get; set; }
    }

    private static async Task<EventProjection[]> ReadEventsByIdsAsync(PromotionDbContext db, string ns, Guid[] ids, CancellationToken ct) =>
        ids.Length == 0 ? [] : await db.Database.SqlQuery<EventProjection>($"""
            SELECT id AS "Id", event_type AS "EventType", deployment_id AS "DeploymentId", edition AS "Edition",
                tenant_id AS "TenantId", version AS "Version", occurred_at AS "OccurredAt",
                CASE WHEN octet_length(payload)<=4096 THEN payload ELSE '' END AS "Payload"
            FROM promotion.outbox_messages WHERE id=ANY({ids})
                AND event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1')
                AND payload::jsonb->>'scopeFingerprint'={ns}
            """).ToArrayAsync(ct);

    private static async Task<LanePage> ReadOutboxPageAsync(PromotionDbContext db, CampaignPolicyScope scope, string ns,
        PromotionReconciliationCursor cursor, int limit, PageFaults faults, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        // Reverse traversal catches extra/orphan notification identities even when the
        // expected notification for a claim is already present. No global outbox scan.
        var rows = await db.Database.SqlQuery<EventProjection>($"""
            SELECT id AS "Id", event_type AS "EventType", deployment_id AS "DeploymentId", edition AS "Edition",
                tenant_id AS "TenantId", version AS "Version", occurred_at AS "OccurredAt",
                CASE WHEN octet_length(payload)<=4096 THEN payload ELSE '' END AS "Payload"
            FROM promotion.outbox_messages
            WHERE event_type IN ('promotion.claim.reserved.v1','promotion.claim.terminal.v1')
                AND payload::jsonb->>'scopeFingerprint'={ns} AND id>{cursor.AfterId}
            ORDER BY id LIMIT {limit}
            """).ToArrayAsync(ct);
        var notices = new List<(EventProjection Event, Notice Notice)>();
        foreach (var row in rows)
        {
            var notice = ParseNotice(row.Payload);
            if (notice is null) faults.Add(PromotionReconciliationFault.Outbox);
            else notices.Add((row, notice));
        }
        var ids = notices.Select(x => x.Notice.ClaimId).Distinct().ToArray();
        var claims = ids.Length == 0 ? Array.Empty<ClaimProjection>() : await ReadClaimProjectionsAsync(db, ns, ids, ct);
        var lookup = claims.ToLookup(c => c.ClaimId);
        foreach (var p in notices)
        {
            ct.ThrowIfCancellationRequested();
            var matching = lookup[p.Notice.ClaimId].Take(2).ToArray();
            if (matching.Length != 1 || !ValidEvent(scope, ns, matching[0], p.Notice.Version, p.Event, budget, ct))
                faults.Add(PromotionReconciliationFault.Outbox);
        }
        return new(rows.Length, rows.Length == limit ? new(scope, PromotionReconciliationLane.Outbox, rows[^1].Id) : null);
    }

    private sealed record Notice(Guid ClaimId, Guid CheckoutId, Guid CampaignId, string Scope, long Version,
        DateTimeOffset ExpiresAt, string? TerminalState, Guid? OrderId);

    private static Notice? ParseNotice(string payload)
    {
        if (payload.Length is 0 or > 4096) return null;
        try
        {
            using var json = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 12 });
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? Text(string key) => root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
            if (!Guid.TryParse(Text("claimId"), out var claim) || claim == Guid.Empty
                || !Guid.TryParse(Text("checkoutId"), out var checkout) || checkout == Guid.Empty
                || !Guid.TryParse(Text("campaignId"), out var campaign) || campaign == Guid.Empty
                || Text("scopeFingerprint") is not { Length: 64 } scope
                || !root.TryGetProperty("claimVersion", out var version) || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt64(out long v) || v is not (1 or 2)
                || !root.TryGetProperty("expiresAt", out var time) || time.ValueKind != JsonValueKind.String
                || !time.TryGetDateTimeOffset(out var expiry)) return null;
            Guid? order = null;
            if (root.TryGetProperty("orderId", out var orderValue) && orderValue.ValueKind != JsonValueKind.Null)
            {
                if (orderValue.ValueKind != JsonValueKind.String || !orderValue.TryGetGuid(out var id) || id == Guid.Empty) return null;
                order = id;
            }
            return new(claim, checkout, campaign, scope, v, expiry, Text("terminalState"), order);
        }
        catch (JsonException) { return null; }
    }

    private static bool ValidEvent(CampaignPolicyScope scope, string ns, ClaimProjection claim, long version,
        EventProjection message, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        var e = ParseNotice(message.Payload);
        var expectedId = EventId(ns, claim, version, budget, ct);
        if (e is null || expectedId is null || message.Id != expectedId || message.Version != 1
            || message.DeploymentId != scope.DeploymentId || message.Edition != scope.Edition.ToString()
            || message.TenantId != scope.TenantId
            || e.Scope != ns || e.ClaimId != claim.ClaimId || e.CheckoutId != claim.CheckoutId
            || e.CampaignId != claim.CampaignId || e.Version != version || e.ExpiresAt != claim.ExpiresAt) return false;
        return version == 1
            ? message.EventType == PromotionClaimReservedIntegrationEvent.EventTypeName
                && message.OccurredAt == claim.CreatedAt && e.TerminalState is null && e.OrderId is null
            : version == 2 && claim.Version == 2 && message.EventType == PromotionClaimTerminalIntegrationEvent.EventTypeName
                && message.OccurredAt == claim.TerminalAt && e.TerminalState == claim.Status && e.OrderId == claim.OrderId;
    }
}
