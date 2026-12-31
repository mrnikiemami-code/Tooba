using System.Security.Cryptography;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Distinct signed action permits; none is implied by the administrator's role.
// Only canonical request fingerprint is projected, never the raw HMAC alias.
internal sealed record PromotionOwnerCouponPermit(string Purpose, string RequestFingerprint, string ProofReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, bool ZeroOpeningObligationVerified,
    bool CodeIdentityVerified, bool ContinuityVerified, long? MaximumGraceSeconds);

internal sealed class PromotionOwnerCouponAdministrationAuthority(PromotionOwnerApprovalProjection projection,
    PromotionOwnerPolicyCatalog policies, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, CampaignRewardEvaluationSettings settings)
    : IPromotionCouponAdministrationAuthority
{
    private sealed record Invocation(CommerceContext Commerce, StoreCommerceContext Store, CampaignPolicyScope Scope, Guid Actor);

    private Invocation? Bind(CampaignPolicyScope scope, Guid actor)
    {
        if (commerce.Current is not { } context || stores.Current is not { } store) return null;
        var invocation = new Invocation(context, store, scope, actor);
        return Current(invocation) ? invocation : null;
    }

    private bool Current(Invocation i) => System.Transactions.Transaction.Current is null && user.IsAuthenticated
        && i.Actor != Guid.Empty && user.UserId == i.Actor && ReferenceEquals(commerce.Current, i.Commerce)
        && ReferenceEquals(stores.Current, i.Store) && CampaignEconomicScopeAuthority.Matches(i.Scope, i.Commerce, i.Store);

    private async Task<PromotionOwnerCouponPermit?> PermitAsync(Invocation i, string purpose,
        string fingerprint, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        if (!Current(i)) return null;
        var permit = await projection.ReadAsync<PromotionOwnerCouponPermit>(fingerprint, purpose, budget, ct);
        return Current(i) && Matches(permit, purpose, fingerprint, clock.UtcNow) ? permit : null;
    }

    internal static bool Matches(PromotionOwnerCouponPermit? permit, string purpose, string fingerprint, DateTimeOffset at) =>
        permit is not null && permit.Purpose == purpose && permit.RequestFingerprint == fingerprint
        && CampaignCanonicalWriter.IsFingerprint(fingerprint)
        && PromotionOwnerApprovalProjection.Window(permit.ProofReference, permit.ValidFrom, permit.ValidUntil, at);

    public async Task<PromotionCouponIssueApproval?> AuthorizeIssueAsync(Guid actor, CampaignCouponTokenFacts token,
        long generation, PromotionCouponLookupAlias currentAlias, CancellationToken ct)
    {
        if (!CampaignCouponTokenPolicy.HasValidShape(token) || token.Revoked || token.Version != 1
            || token.Reserved != 0 || token.Spent != 0 || generation <= 0 || currentAlias is null
            || currentAlias.KeyVersion <= 0 || currentAlias.Digest.Length != 32
            || Bind(token.Scope, actor) is not { } invocation) return null;
        var budget = new CampaignRewardWorkBudget(settings);
        var fingerprint = IssueFingerprint(actor, token, generation, currentAlias, budget, ct);
        var permit = await PermitAsync(invocation, "coupon-issue", fingerprint, budget, ct);
        if (permit is null || !permit.CodeIdentityVerified) return null;
        var policy = await policies.ReadCurrentAsync(token.Scope, budget, ct);
        var now = clock.UtcNow;
        if (!Current(invocation) || policy is null || !policy.IsCurrent(token.Policy, token.Scope, now)
            || !Matches(permit, "coupon-issue", fingerprint, now)) return null;
        return new(token, policy, generation, currentAlias.KeyVersion, permit.ZeroOpeningObligationVerified,
            permit.CodeIdentityVerified, permit.ProofReference, permit.ValidFrom, permit.ValidUntil);
    }

    public async Task<PromotionCouponRotationApproval?> AuthorizeRotationAsync(Guid actor,
        PromotionCouponRotationChange change, CancellationToken ct)
    {
        if (change is null || Bind(change.Scope, actor) is not { } i || change.ExpectedGeneration < 0
            || change.ExpectedGeneration == long.MaxValue || change.Generation != change.ExpectedGeneration + 1
            || change.CurrentVersion <= 0 || change.PreviousVersion.HasValue != change.PreviousUntil.HasValue
            || change.PreviousVersion is <= 0 || change.PreviousVersion >= change.CurrentVersion) return null;
        var budget = new CampaignRewardWorkBudget(settings);
        var permit = await PermitAsync(i, "coupon-rotate", RotationFingerprint(actor, change, budget, ct), budget, ct);
        if (permit is null || !permit.ContinuityVerified || permit.MaximumGraceSeconds is not long grace || grace < 0)
            return null;
        return new(change, true, grace, permit.ProofReference, permit.ValidFrom, permit.ValidUntil);
    }

    public async Task<PromotionCouponRevocationApproval?> AuthorizeRevocationAsync(Guid actor, CampaignPolicyScope scope,
        Guid tokenId, CancellationToken ct)
    {
        if (tokenId == Guid.Empty || Bind(scope, actor) is not { } i) return null;
        var budget = new CampaignRewardWorkBudget(settings);
        var permit = await PermitAsync(i, "coupon-revoke", RevocationFingerprint(actor, scope, tokenId, budget, ct), budget, ct);
        return permit is null ? null : new(scope, actor, tokenId, permit.ProofReference, permit.ValidFrom, permit.ValidUntil);
    }

    internal static string IssueFingerprint(Guid actor, CampaignCouponTokenFacts token, long generation,
        PromotionCouponLookupAlias alias, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        using var writer = new CampaignCanonicalWriter("tooba.promotion.owner.coupon-issue.v1", budget, ct);
        writer.Scope(token.Scope); writer.Id(actor); writer.Id(token.TokenId); writer.Id(token.CampaignId);
        writer.Id(token.RevisionId); writer.Number(token.CommercialRevision); writer.Number(token.Policy.Version);
        writer.Text(token.Policy.Fingerprint); writer.Number((int)token.Access);
        writer.Flag(token.AssignedSubject is not null);
        writer.Id(token.AssignedSubject?.ActorUserId); writer.Id(token.AssignedSubject?.CustomerId);
        writer.Id(token.AssignedSubject?.GuestBinding); writer.Number((int)token.Quota); writer.Number(token.Limit);
        writer.Number((int)token.Reuse); writer.Time(token.ValidFrom); writer.Time(token.ValidUntil);
        writer.Flag(token.Revoked); writer.Number(token.Reserved); writer.Number(token.Spent); writer.Number(token.Version);
        writer.Number(generation); writer.Number(alias.KeyVersion);
        // Domain-separated derived material, not the transient lookup alias itself.
        Span<byte> binding = stackalloc byte[32];
        SHA256.HashData(alias.Digest, binding);
        try { writer.Text(Convert.ToHexString(binding).ToLowerInvariant()); return writer.Complete(); }
        finally { CryptographicOperations.ZeroMemory(binding); }
    }

    internal static string RotationFingerprint(Guid actor, PromotionCouponRotationChange change,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        using var writer = new CampaignCanonicalWriter("tooba.promotion.owner.coupon-rotate.v1", budget, ct);
        writer.Scope(change.Scope); writer.Id(actor); writer.Number(change.ExpectedGeneration); writer.Number(change.Generation);
        writer.Number(change.CurrentVersion); writer.Number(change.PreviousVersion); writer.Time(change.PreviousUntil);
        return writer.Complete();
    }

    internal static string RevocationFingerprint(Guid actor, CampaignPolicyScope scope, Guid tokenId,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        using var writer = new CampaignCanonicalWriter("tooba.promotion.owner.coupon-revoke.v1", budget, ct);
        writer.Scope(scope); writer.Id(actor); writer.Id(tokenId); return writer.Complete();
    }
}
