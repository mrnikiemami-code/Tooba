using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Local M2 row locks only. Never accepts a raw code, calls an owner or creates a
// receipt. Invoked inside the owning M1 effects savepoint, after the claim lock
// and BEFORE capacity locks. Binding is immutable; token counters are versioned.
internal sealed class PromotionCouponClaimLedger(PromotionDbContext db)
{
    internal sealed record Hold(PromotionCouponTokenRow Token, PromotionCouponBindingRow Binding)
    {
        public override string ToString() => "[protected coupon hold]";
    }
    internal sealed record Held(PromotionCouponTokenRow Token, PromotionCouponRedemptionRow Redemption)
    {
        public override string ToString() => "[protected coupon redemption]";
    }
    internal sealed record TerminalRead(bool Complete, Held? Coupon);
    internal sealed class CouponPresence
    {
        public bool CodeRequired { get; set; }
        public bool HasRedemption { get; set; }
    }

    internal static CampaignCouponTokenFacts Facts(PromotionCouponTokenRow t, CampaignPolicyScope scope) =>
        new(t.TokenId, scope, t.CampaignId, t.RevisionId, t.CommercialRevision,
            new(t.PolicyVersion, t.PolicyFingerprint), (CampaignCouponAccess)t.Access,
            t.Access == (int)CampaignCouponAccess.Public ? null : new(t.ActorUserId, t.CustomerId, t.GuestBinding),
            (CampaignCouponQuota)t.Quota, t.UseLimit, (CampaignCouponReuse)t.Reuse, t.ValidFrom, t.ValidUntil,
            t.RevokedAt.HasValue, t.Reserved, t.Spent, t.Version);

    internal static CampaignCouponBinding Binding(PromotionCouponTokenRow t, PromotionCouponBindingRow b,
        CampaignPolicyScope scope) => new(b.ReferenceId, t.TokenId, scope,
            new(b.ActorUserId, b.CustomerId, b.GuestBinding), b.CartId, b.CartVersion, t.CampaignId,
            t.RevisionId, t.CommercialRevision, new(t.PolicyVersion, t.PolicyFingerprint), b.ValidFrom, b.ValidUntil);

    internal async Task<Hold?> LockReserveAsync(string ns, CampaignCouponBinding expected, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null || expected.Reference == Guid.Empty || expected.TokenId == Guid.Empty)
            return null;
        var t = await db.Set<PromotionCouponTokenRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_coupon_tokens
            WHERE token_id={expected.TokenId} AND scope_fingerprint={ns} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        // A contending checkout that sees an exhausted/revoked token denies
        // before reading its binding or taking any capacity locks. The full
        // DB-clock/window fence still runs after all remaining locks.
        if (t is null || !CampaignCouponTokenPolicy.HasValidShape(Facts(t, expected.Scope))
            || t.RevokedAt is not null || !CampaignCouponTokenPolicy.HasReserveHeadroom(t.Version, t.Reserved)
            || t.Reserved + t.Spent == long.MaxValue
            || t.UseLimit is long cap && t.Reserved + t.Spent >= cap) return null;
        var b = await db.Set<PromotionCouponBindingRow>().AsNoTracking().SingleOrDefaultAsync(x =>
            x.ReferenceId == expected.Reference && x.TokenId == t.TokenId, ct);
        return b is not null && Binding(t, b, expected.Scope) == expected ? new(t, b) : null;
    }

    internal static CampaignCouponCounterDelta? ReserveDelta(Hold hold, CampaignCouponBinding expected,
        CampaignAcceptedPlanReceipt receipt, CampaignAcceptedLocalPublication pub, DateTimeOffset now)
    {
        if (receipt.Coupon != expected) return null;
        var scope = receipt.Header.Scope;
        return CampaignCouponTokenPolicy.ReserveAccepted(Facts(hold.Token, scope),
            Binding(hold.Token, hold.Binding, scope), receipt, pub, now);
    }

    internal async Task<TerminalRead> LockTerminalAsync(string ns, CampaignPolicyScope scope,
        PromotionClaimRow claim, PromotionClaimCampaignRow member, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) return new(false, null);
        // Claims without a coupon cost one indexed claim-id lookup. A coupon campaign
        // MUST have a held redemption, never silently behave like an automatic claim.
        var presence = await db.Database.SqlQuery<CouponPresence>($"""
            SELECT EXISTS (SELECT 1 FROM promotion.campaign_limits WHERE revision_id={member.RevisionId}
                AND claim_policy='code') AS "CodeRequired",
                EXISTS (SELECT 1 FROM promotion.promotion_coupon_redemptions WHERE claim_id={claim.ClaimId}) AS "HasRedemption"
            """).SingleAsync(ct);
        if (presence.CodeRequired != presence.HasRedemption) return new(false, null);
        if (!presence.CodeRequired) return new(true, null);
        var coupon = await db.Set<PromotionCouponRedemptionRow>().AsNoTracking()
            .SingleOrDefaultAsync(r => r.ClaimId == claim.ClaimId, ct);
        if (coupon is null || coupon.Status != "reserved" || coupon.ClaimVersion != 1
            || coupon.CampaignId != member.CampaignId || coupon.ReservedAt != claim.CreatedAt
            || coupon.TerminalAt.HasValue || coupon.TerminalOperationId.HasValue || coupon.SpentUse) return new(false, null);
        var t = await db.Set<PromotionCouponTokenRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_coupon_tokens
            WHERE token_id={coupon.TokenId} AND scope_fingerprint={ns} FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        if (t is null || t.CampaignId != member.CampaignId || t.RevisionId != member.RevisionId
            || t.CommercialRevision != member.CommercialRevision || t.PolicyVersion != member.PolicyVersion
            || t.PolicyFingerprint != member.PolicyFingerprint || t.Reuse != coupon.FrozenReuse
            || !CampaignCouponTokenPolicy.HasValidShape(Facts(t, scope))) return new(false, null);
        return new(true, new(t, coupon));
    }

    private async Task<bool> MoveCounterAsync(Guid tokenId, CampaignCouponCounterDelta delta, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.promotion_coupon_tokens
            SET reserved_uses=reserved_uses+{delta.ReservedDelta}, spent_uses=spent_uses+{delta.SpentDelta},
                version=version+1
            WHERE token_id={tokenId} AND version={delta.ExpectedVersion}
                AND reserved_uses::numeric+{delta.ReservedDelta}>=0
                AND ({delta.ReservedDelta}<0 OR (revoked_at IS NULL AND valid_until>clock_timestamp()
                    AND (use_limit IS NULL OR reserved_uses::numeric+spent_uses::numeric+{delta.ReservedDelta}<=use_limit)))
            """, ct) == 1;

    // Called only for a Prepared winner after all fences. EF FK ordering inserts
    // claim/member, redemption, movement in one SaveChanges. On any rejected
    // capacity or unique conflict the owning savepoint rolls back the counter too.
    internal async Task<bool> StageReserveAsync(Hold hold, CampaignCouponCounterDelta delta,
        Guid claimId, Guid operation, DateTimeOffset now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null || delta.ExpectedVersion != hold.Token.Version
            || delta.ReservedDelta != 1 || delta.SpentDelta != 0
            || !await MoveCounterAsync(hold.Token.TokenId, delta, ct)) return false;
        db.Add(new PromotionCouponRedemptionRow
        {
            ClaimId = claimId, CampaignId = hold.Token.CampaignId, TokenId = hold.Token.TokenId,
            ReferenceId = hold.Binding.ReferenceId, FrozenReuse = hold.Token.Reuse, Status = "reserved",
            ClaimVersion = 1, ReserveOperationId = operation, ReservedAt = now
        });
        db.Add(new PromotionCouponMovementRow
        {
            ClaimId = claimId, TransitionVersion = 1, TokenId = hold.Token.TokenId, TokenVersion = delta.ExpectedVersion + 1,
            OperationId = operation, Kind = "reserve", ReservedDelta = 1, SpentDelta = 0, OccurredAt = now
        });
        return true;
    }

    internal async Task<bool> StageTerminalAsync(Held held, CampaignPolicyScope scope, PromotionClaimStatus state,
        Guid operation, DateTimeOffset now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) return false;
        var action = state switch
        {
            PromotionClaimStatus.Consumed => CampaignCouponTerminal.Commit,
            PromotionClaimStatus.Released => CampaignCouponTerminal.Release,
            PromotionClaimStatus.Expired => CampaignCouponTerminal.Expire,
            _ => CampaignCouponTerminal.Unspecified
        };
        var delta = CampaignCouponTokenPolicy.Terminal(Facts(held.Token, scope),
            (CampaignCouponReuse)held.Redemption.FrozenReuse, action);
        if (delta is null || !await MoveCounterAsync(held.Token.TokenId, delta, ct)) return false;
        var status = action switch { CampaignCouponTerminal.Commit => "committed", CampaignCouponTerminal.Release => "released", _ => "expired" };
        var kind = action switch { CampaignCouponTerminal.Commit => "commit", CampaignCouponTerminal.Release => "release", _ => "expire" };
        var r = held.Redemption;
        var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE promotion.promotion_coupon_redemptions SET status={status}, claim_version=2,
                terminal_operation_id={operation}, terminal_at={now}, spent_use={delta.SpentDelta == 1}
            WHERE claim_id={r.ClaimId} AND token_id={r.TokenId} AND status='reserved' AND claim_version=1
            """, ct);
        if (updated != 1) return false;
        db.Add(new PromotionCouponMovementRow
        {
            ClaimId = r.ClaimId, TransitionVersion = 2, TokenId = r.TokenId, TokenVersion = delta.ExpectedVersion + 1,
            OperationId = operation, Kind = kind, ReservedDelta = -1, SpentDelta = delta.SpentDelta, OccurredAt = now
        });
        return true;
    }
}
