using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Access and quota are independent: a one-use token can be public or individual.
// Unspecified is never approved. Unlimited is explicit, not inferred from a null limit.
/// <summary>نوع دسترسی مصوب کوپن.</summary>
public enum CampaignCouponAccess
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>کوپن با دسترسی عمومی طبق سیاست.</summary>
    Public = 1,
    /// <summary>کوپن مختص هویت تعیین‌شده.</summary>
    Individual = 2
}
/// <summary>نوع سقف مصرف کوپن.</summary>
public enum CampaignCouponQuota
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>سقف مصرف یک‌بار.</summary>
    OneTime = 1,
    /// <summary>سقف مصرف محدود و صریح.</summary>
    Limited = 2,
    /// <summary>بدون سقف عددی طبق سیاست مصوب.</summary>
    Unlimited = 3
}
/// <summary>سیاست بازگرداندن مصرف کوپن.</summary>
public enum CampaignCouponReuse
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>بازگرداندن سهم مصرف در آزادسازی یا انقضا.</summary>
    RestoreOnReleaseOrExpiry = 1,
    /// <summary>عدم بازگرداندن سهم مصرف.</summary>
    NeverRestore = 2
}
/// <summary>عملیات نهایی مصرف کوپن.</summary>
public enum CampaignCouponTerminal
{
    /// <summary>تعیین نشده؛ مجوز یا پیش‌فرض معتبر نیست.</summary>
    Unspecified = 0,
    /// <summary>مصرف قطعی تعهد با رخداد معتبر.</summary>
    Commit = 1,
    /// <summary>آزادسازی تعهد با مجوز معتبر.</summary>
    Release = 2,
    /// <summary>آزادسازی در انقضا با مانع معتبر نهایی‌سازی.</summary>
    Expire = 3
}

/// <summary>Local validated token facts, not a proof of policy approval or a public DTO.
/// Counters are token-wide; campaign/customer limits remain independently enforced by M1.</summary>
public sealed record CampaignCouponTokenFacts(Guid TokenId, CampaignPolicyScope Scope, Guid CampaignId,
    Guid RevisionId, long CommercialRevision, CampaignPolicyIdentity Policy, CampaignCouponAccess Access,
    CampaignPlanSubject? AssignedSubject, CampaignCouponQuota Quota, long? Limit, CampaignCouponReuse Reuse,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, bool Revoked, long Reserved, long Spent, long Version)
{
    /// <inheritdoc />
    public override string ToString() => "[protected coupon token facts]";
}

/// <summary>Facts established by the authenticated use case and publication fence.
/// A reference is not itself authorization. The backing binding is read and rechecked under the token lock.</summary>
public sealed record CampaignCouponBinding(Guid Reference, Guid TokenId, CampaignPolicyScope Scope,
    CampaignPlanSubject Subject, Guid CartId, int CartVersion, Guid CampaignId, Guid RevisionId,
    long CommercialRevision, CampaignPolicyIdentity Policy, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil)
{
    /// <inheritdoc />
    public override string ToString() => "[protected coupon binding]";
}

/// <summary>Pure counter delta. Only the local transaction writer may persist it.</summary>
public sealed record CampaignCouponCounterDelta(long ExpectedVersion, long ReservedDelta, long SpentDelta);

/// <summary>Pure M2 arithmetic and exact binding checks. No lookup, attempts, receipts,
/// policy approval, state mutation or external call. Called inside the future claim transaction
/// with DB time and a locked token; not a substitute for a durable redemption row.</summary>
public static class CampaignCouponTokenPolicy
{
    /// <summary>اعتبار ساختاری توکن، بازه، محدودیت و شمارنده را بررسی می‌کند.</summary>
    public static bool HasValidShape(CampaignCouponTokenFacts? token)
    {
        if (token is null || token.TokenId == Guid.Empty || token.Scope is not { IsValid: true }
            || token.CampaignId == Guid.Empty || token.RevisionId == Guid.Empty || token.CommercialRevision <= 0
            || !ValidPolicy(token.Policy) || !ValidWindow(token.ValidFrom, token.ValidUntil)
            || token.Version <= 0 || token.Reserved < 0 || token.Spent < 0
            || token.Reserved > long.MaxValue - token.Spent
            || token.Reuse is not (CampaignCouponReuse.RestoreOnReleaseOrExpiry or CampaignCouponReuse.NeverRestore))
            return false;
        bool access = token.Access switch
        {
            CampaignCouponAccess.Public => token.AssignedSubject is null,
            CampaignCouponAccess.Individual => ValidSubject(token.AssignedSubject),
            _ => false
        };
        return access && (token.Quota switch
        {
            CampaignCouponQuota.OneTime => token.Limit == 1 && token.Reserved + token.Spent <= 1,
            CampaignCouponQuota.Limited => token.Limit is > 0 && token.Reserved + token.Spent <= token.Limit.Value,
            CampaignCouponQuota.Unlimited => token.Limit is null,
            _ => false
        });
    }

    // Reserve consumes one version now, leaves one for every held redemption (including
    // the new hold), and leaves one for the only permitted revocation of an active token.
    /// <summary>Check version headroom for a new hold and all terminal movements.</summary>
    public static bool HasReserveHeadroom(long version, long reserved) =>
        version > 0 && reserved >= 0 && (Int128)version + reserved + 3 <= long.MaxValue;

    /// <summary>Check version headroom for revocation and outstanding terminal movements.</summary>
    public static bool HasRevocationHeadroom(long version, long reserved) =>
        version > 0 && reserved >= 0 && (Int128)version + reserved + 1 <= long.MaxValue;

    /// <summary>All mismatch/exhaustion/expiry cases are one public denial upstream.
    /// Recheck against the exact selected revision and current trusted plan, never just the submitted reference.</summary>
    public static CampaignCouponCounterDelta? Reserve(CampaignCouponTokenFacts? token,
        CampaignCouponBinding? binding, CampaignPlanHeader? plan, CampaignPlanRevision? selected,
        Guid reference, DateTimeOffset databaseNow) =>
        selected is { Selected: true } ? Reserve(token, binding, plan, selected.CampaignId,
            selected.RevisionId, selected.CommercialRevision, reference, databaseNow) : null;

    /// <summary>Evaluate a coupon hold against the exact Domain-issued revalidated winner and locked publication.
    /// The primitive counter operation remains private to the owning Domain.</summary>
    public static CampaignCouponCounterDelta? ReserveAccepted(CampaignCouponTokenFacts? token,
        CampaignCouponBinding? binding, CampaignAcceptedPlanReceipt? receipt,
        CampaignAcceptedLocalPublication? lockedPublication, DateTimeOffset databaseNow)
    {
        if (receipt is not { Revalidated: true, Coupon: not null } || lockedPublication is null
            || receipt.Coupon != binding || receipt.Winner.CandidateIds is not { Count: 1 }
            || receipt.Winner.CandidateIds[0].CampaignId != lockedPublication.CampaignId
            || receipt.Winner.CandidateIds[0].RevisionId != lockedPublication.RevisionId
            || !receipt.LocalFence.Publications.Contains(lockedPublication))
            return null;
        return Reserve(token, binding, receipt.Header, lockedPublication.CampaignId,
            lockedPublication.RevisionId, lockedPublication.CommercialRevision, receipt.Coupon.Reference, databaseNow);
    }

    internal static CampaignCouponCounterDelta? Reserve(CampaignCouponTokenFacts? token,
        CampaignCouponBinding? binding, CampaignPlanHeader? plan, Guid campaignId, Guid revisionId,
        long commercialRevision, Guid reference, DateTimeOffset databaseNow)
    {
        if (!HasValidShape(token) || token is null || binding is null || plan is null
            || plan.Scope != token.Scope || binding.Scope != token.Scope
            || reference == Guid.Empty || binding.Reference != reference || binding.TokenId != token.TokenId
            || !ValidSubject(plan.Subject) || plan.Subject != binding.Subject
            || token.Access == CampaignCouponAccess.Individual && token.AssignedSubject != plan.Subject
            || plan.CartId == Guid.Empty || plan.CartId != binding.CartId
            || plan.CartVersion <= 0 || plan.CartVersion != binding.CartVersion
            || campaignId != token.CampaignId || binding.CampaignId != token.CampaignId
            || revisionId != token.RevisionId || binding.RevisionId != token.RevisionId
            || commercialRevision != token.CommercialRevision || binding.CommercialRevision != token.CommercialRevision
            || plan.Policy != token.Policy || binding.Policy != token.Policy
            || !ValidWindow(binding.ValidFrom, binding.ValidUntil)
            || binding.ValidFrom < token.ValidFrom || binding.ValidUntil > token.ValidUntil
            || !ValidWindow(plan.AcceptedFrom, plan.AcceptedUntil)
            || databaseNow < plan.AcceptedFrom || databaseNow >= plan.AcceptedUntil
            || plan.AcceptedUntil > binding.ValidUntil
            || token.Revoked || databaseNow < binding.ValidFrom || databaseNow >= binding.ValidUntil
            || !HasReserveHeadroom(token.Version, token.Reserved) || token.Reserved + token.Spent == long.MaxValue
            || token.Limit is long cap && token.Reserved + token.Spent >= cap)
            return null;
        return new(token.Version, 1, 0);
    }

    /// <summary>Terminal movement uses the frozen reuse choice from the RESERVED redemption.
    /// Expiry/revocation do not strand prior obligations. Caller must prove an exact held redemption
    /// and claim transition, and atomically move it once; this method alone does not deduplicate.</summary>
    public static CampaignCouponCounterDelta? Terminal(CampaignCouponTokenFacts? token,
        CampaignCouponReuse frozenReuse, CampaignCouponTerminal action)
    {
        if (!HasValidShape(token) || token is null || token.Version == long.MaxValue || token.Reserved < 1
            || frozenReuse is not (CampaignCouponReuse.RestoreOnReleaseOrExpiry or CampaignCouponReuse.NeverRestore)
            || action is not (CampaignCouponTerminal.Commit or CampaignCouponTerminal.Release or CampaignCouponTerminal.Expire))
            return null;
        return new(token.Version, -1, action == CampaignCouponTerminal.Commit
            || frozenReuse == CampaignCouponReuse.NeverRestore ? 1 : 0);
    }

    private static bool ValidSubject(CampaignPlanSubject? subject) => subject is not null
        && subject.ActorUserId.HasValue != subject.GuestBinding.HasValue
        && subject.ActorUserId != Guid.Empty && subject.CustomerId != Guid.Empty && subject.GuestBinding != Guid.Empty;
    private static bool ValidPolicy(CampaignPolicyIdentity? policy) => policy is { Version: > 0 }
        && CampaignCanonicalWriter.IsFingerprint(policy.Fingerprint);
    private static bool ValidWindow(DateTimeOffset from, DateTimeOffset until) =>
        from < until && from.UtcTicks % 10 == 0 && until.UtcTicks % 10 == 0;
}
