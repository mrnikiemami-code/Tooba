using System.Security.Cryptography;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// Real server capabilities only. The host/owner must supply exactly one authorized
// implementation of each. No process-local throttler, unverified forwarded IP,
// config default, raw code, or guest secret is accepted as owner authority.
internal sealed record PromotionCouponAccessProof(CampaignPolicyScope Scope, CampaignPlanSubject Subject,
    Guid CartId, int CartVersion, CampaignCompositionPolicySnapshot Policy, string VerifiedNetworkBinding,
    string RatePolicyReference, long MaximumBindingSeconds, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    PromotionCouponRateApproval? RateApproval = null)
{
    internal bool Matches(CampaignPolicyScope scope, Guid actor, Guid cart, int version) =>
        Scope == scope && CartId == cart && CartVersion == version
        && Subject is { ActorUserId: Guid buyer, CustomerId: Guid customer, GuestBinding: null }
        && buyer == actor && customer != Guid.Empty && Policy is not null && Policy.Scope == scope
        && CampaignCompositionSelectionPolicy.AllowsEconomicExecution(Policy.Rules)
        && VerifiedNetworkBinding is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(VerifiedNetworkBinding)
        && RatePolicyReference is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(RatePolicyReference)
        && MaximumBindingSeconds > 0 && ValidUntil > ValidFrom
        && ValidFrom.UtcTicks % 10 == 0 && ValidUntil.UtcTicks % 10 == 0;

    internal bool IsCurrentAt(DateTimeOffset at) =>
        ValidFrom <= at && at < ValidUntil && Policy.IsCurrent(Policy.Identity, Scope, at);

    public override string ToString() => "[protected coupon access proof]";
}
internal interface IPromotionCouponAccessAuthority
{
    Task<PromotionCouponAccessProof?> VerifyAsync(CampaignPolicyScope scope, Guid actor, Guid cart, int version, CancellationToken ct);
}
// Supplied only by the genuine verified access authority. Fixed UTC windows and all
// ceilings must be explicitly approved; no configuration or fallback creates approval.
// VerifiedNetworkBinding must be a stable keyed opaque 64-hex partition for the
// whole active window (not raw IP, forwarded header, or a rotating request identifier).
internal sealed record PromotionCouponRateApproval(long Version, string Reference, int WindowSeconds,
    int ScopeLimit, int SubjectLimit, int NetworkLimit, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    string NetworkKeyFingerprint)
{
    internal const int MaxTechnicalScopeAttempts = 10_000;
    internal const int MaxTechnicalWindowSeconds = 604_800;

    internal bool HasValidShape() => Version > 0
        && Reference is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(Reference)
        && CampaignCanonicalWriter.IsFingerprint(NetworkKeyFingerprint)
        && WindowSeconds is > 0 and <= MaxTechnicalWindowSeconds
        && ScopeLimit is > 0 and <= MaxTechnicalScopeAttempts
        && SubjectLimit > 0 && SubjectLimit <= ScopeLimit && NetworkLimit > 0 && NetworkLimit <= ScopeLimit
        && ValidFrom < ValidUntil && ValidFrom.Offset == TimeSpan.Zero && ValidUntil.Offset == TimeSpan.Zero
        && ValidFrom.UtcTicks % 10 == 0 && ValidUntil.UtcTicks % 10 == 0;

    internal bool Matches(PromotionCouponAccessProof proof) => HasValidShape()
        && Reference == proof.RatePolicyReference && CampaignCanonicalWriter.IsFingerprint(proof.VerifiedNetworkBinding);
    public override string ToString() => nameof(PromotionCouponRateApproval);
}

internal interface IPromotionCouponAttemptRateBoundary
{
    // Must atomically record the attempt in a shared bounded owner-approved limiter,
    // partitioned by scope, verified subject AND verified network (including aggregate limits).
    // A missing/unavailable/unapproved limiter MUST deny; no per-instance fallback.
    Task<bool> TryRecordAsync(PromotionCouponAccessProof proof, CancellationToken ct);
}

internal interface IPromotionCouponKeyAuthority
{
    // Lease of managed secrets from outside DB. Metadata must exactly match the
    // durable scope rotation generation; caller owns and clears returned arrays.
    Task<PromotionCouponKeyLease?> ReadAsync(CampaignPolicyScope scope, CancellationToken ct);
}

internal sealed class PromotionCouponKeyLease(long generation, int currentVersion, byte[] current,
    int? previousVersion, byte[] previous, DateTimeOffset? previousUntil) : IDisposable
{
    internal long Generation { get; } = generation;
    internal int CurrentVersion { get; } = currentVersion;
    internal int? PreviousVersion { get; } = previousVersion;
    internal DateTimeOffset? PreviousUntil { get; } = previousUntil;
    private readonly object keySync = new();
    private bool disposed;

    private bool Valid(DateTimeOffset now) => !disposed && Generation > 0 && CurrentVersion > 0
        && PromotionCouponLookupKeys.HasKeyMaterial(current)
        && PreviousVersion.HasValue == PreviousUntil.HasValue
        && (PreviousVersion is null ? previous.Length == 0
            : PreviousVersion > 0 && PreviousVersion < CurrentVersion
                && (now >= PreviousUntil || PromotionCouponLookupKeys.HasKeyMaterial(previous)));
    internal bool HasUsableKeys(DateTimeOffset now)
    {
        lock (keySync) return Valid(now);
    }
    internal IReadOnlyList<PromotionCouponLookupAlias>? Aliases(string ns, string? raw, DateTimeOffset now)
    {
        // No caller can derive an alias with already-cleared or concurrently cleared key bytes.
        lock (keySync)
            return Valid(now) ? PromotionCouponLookupKeys.Lookup(ns, raw, CurrentVersion, current,
                PreviousVersion, previous, PreviousUntil, now) : null;
    }

    public void Dispose()
    {
        lock (keySync)
        {
            if (disposed) return;
            disposed = true;
            CryptographicOperations.ZeroMemory(current);
            CryptographicOperations.ZeroMemory(previous);
        }
    }
    public override string ToString() => "[protected coupon key lease]";
}

// Dedicated protected operation output. Failure is the same generic denial
// for unknown, quota, stale, foreign, ambiguous and throttled input.
internal sealed record PromotionCouponReference(Guid Reference, DateTimeOffset ValidUntil)
{
    public override string ToString() => nameof(PromotionCouponReference);
}
