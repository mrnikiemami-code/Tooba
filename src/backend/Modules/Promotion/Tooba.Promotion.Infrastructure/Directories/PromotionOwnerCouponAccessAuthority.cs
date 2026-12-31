using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// One exact CURRENT signed rate/binding choice per scope, bound to the current
// composition approval and a specific independently managed network key identity.
internal sealed record PromotionOwnerCouponAccessDocument(string Purpose, string ScopeFingerprint, CampaignPolicyScope Scope,
    CampaignPolicyIdentity Policy, string ApprovalReference, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    long MaximumBindingSeconds, PromotionCouponRateApproval RateApproval);

internal sealed class PromotionOwnerCouponAccessAuthority(PromotionOwnerApprovalProjection projection,
    PromotionOwnerPolicyCatalog policies, PromotionFinancialSubjectAuthority subjects, PromotionCouponNetworkPartition network,
    ICurrentAuthenticatedUser user, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, IClock clock,
    CampaignRewardEvaluationSettings settings) : IPromotionCouponAccessAuthority
{
    public async Task<PromotionCouponAccessProof?> VerifyAsync(CampaignPolicyScope scope, Guid actor, Guid cart,
        int version, CancellationToken ct)
    {
        var context = commerce.Current;
        var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated && actor != Guid.Empty
            && user.UserId == actor && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current() || cart == Guid.Empty || version <= 0) return null;
        var budget = new CampaignRewardWorkBudget(settings);
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, ct);
        var policy = await policies.ReadCurrentAsync(scope, budget, ct);
        if (!Current() || policy is null) return null;
        var signed = await projection.ReadAsync<PromotionOwnerCouponAccessDocument>(ns, "coupon-access-policy", budget, ct);
        if (!Current() || signed is null || !Matches(signed, scope, ns, policy, clock.UtcNow)) return null;
        var subject = await subjects.ReadAsync(scope, actor, budget, ct);
        if (!Current() || subject is null) return null;
        var partition = await network.ReadAsync(actor, ns, signed.RateApproval.NetworkKeyFingerprint, budget, ct);
        var at = clock.UtcNow;
        if (!Current() || partition is null || !Matches(signed, scope, ns, policy, at)
            || !PromotionFinancialSubjectAuthority.Matches(subject, scope, actor, subject.RequestFingerprint, at)) return null;
        var from = new[] { signed.ValidFrom, signed.RateApproval.ValidFrom, policy.EffectiveFrom, subject.ValidFrom }.Max();
        var until = new[] { signed.ValidUntil, signed.RateApproval.ValidUntil, policy.EffectiveTo, subject.ValidUntil }.Min();
        var proof = new PromotionCouponAccessProof(scope, new(actor, subject.CustomerId, null), cart, version, policy,
            partition, signed.RateApproval.Reference, signed.MaximumBindingSeconds, from, until, signed.RateApproval);
        // Both actual consumers independently verify the exact primary Cart access before
        // any attempt or opaque reference lookup; do not duplicate that point read here.
        return proof.Matches(scope, actor, cart, version) && proof.IsCurrentAt(at)
            && signed.RateApproval.Matches(proof) ? proof : null;
    }

    internal static bool Matches(PromotionOwnerCouponAccessDocument? signed, CampaignPolicyScope scope, string ns,
        CampaignCompositionPolicySnapshot policy, DateTimeOffset at) => signed is not null && signed.Purpose == "coupon-access-policy"
        && signed.ScopeFingerprint == ns && signed.Scope == scope && signed.Policy == policy.Identity
        && signed.MaximumBindingSeconds > 0 && signed.RateApproval is { } rate && rate.HasValidShape()
        && PromotionOwnerApprovalProjection.Window(signed.ApprovalReference, signed.ValidFrom, signed.ValidUntil, at)
        && PromotionOwnerApprovalProjection.Window(rate.Reference, rate.ValidFrom, rate.ValidUntil, at)
        && policy.IsCurrent(policy.Identity, scope, at);
}
