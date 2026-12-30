using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Real administrative authority (not buyer identity or an API DTO). The owner
// must prove the zero opening obligation for a NEW token and exact current
// scope/publication/policy. A retry/rekey may use only the original stable id.
// No bulk import, plaintext legacy scan/export, or guessed opening balance.
internal sealed record PromotionCouponIssueApproval(CampaignCouponTokenFacts Token,
    CampaignCompositionPolicySnapshot Policy, long RotationGeneration, int CurrentKeyVersion,
    bool ZeroOpeningObligationVerified, bool CodeIdentityVerified, string ProofReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil)
{
    public override string ToString() => "[coupon issuance approval]";
}

internal sealed record PromotionCouponRotationChange(CampaignPolicyScope Scope, long ExpectedGeneration,
    long Generation, int CurrentVersion, int? PreviousVersion, DateTimeOffset? PreviousUntil);
internal sealed record PromotionCouponRotationApproval(PromotionCouponRotationChange Change,
    bool ContinuityVerified, long MaximumGraceSeconds, string ProofReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil)
{
    public override string ToString() => "[coupon rotation approval]";
}

internal sealed record PromotionCouponRevocationApproval(CampaignPolicyScope Scope, Guid Actor, Guid TokenId,
    string ProofReference, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil)
{
    public override string ToString() => "[coupon revocation approval]";
}

internal interface IPromotionCouponAdministrationAuthority
{
    // Transient alias only. The provider must not log/return/persist it or
    // treat the requesting principal as permission by itself. The proof is
    // about this exact alias+stable token, including earlier obligations.
    Task<PromotionCouponIssueApproval?> AuthorizeIssueAsync(Guid actor, CampaignCouponTokenFacts token,
        long generation, PromotionCouponLookupAlias currentAlias, CancellationToken ct);
    // ContinuityVerified means the owner has approved handling of every still
    // usable prior-key token (rekey during grace or controlled retirement).
    Task<PromotionCouponRotationApproval?> AuthorizeRotationAsync(Guid actor, PromotionCouponRotationChange change,
        CancellationToken ct);
    Task<PromotionCouponRevocationApproval?> AuthorizeRevocationAsync(Guid actor, CampaignPolicyScope scope, Guid tokenId, CancellationToken ct);
}
