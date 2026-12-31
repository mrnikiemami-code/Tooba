using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Signed projection from the actual financial identity owner. The owner must keep
// CustomerId stable across account/cart/policy changes. No UserId/PartyId inference.
internal sealed record PromotionFinancialSubjectDocument(string Purpose, string RequestFingerprint,
    CampaignPolicyScope Scope, Guid ActorUserId, Guid CustomerId, long Version, string ApprovalReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil)
{
    public override string ToString() => "[financial subject approval]";
}

internal sealed class PromotionFinancialSubjectAuthority(PromotionOwnerApprovalProjection projection,
    ICurrentAuthenticatedUser user, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, IClock clock)
{
    internal async Task<PromotionFinancialSubjectDocument?> ReadAsync(CampaignPolicyScope scope, Guid actor,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        var context = commerce.Current;
        var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated && actor != Guid.Empty
            && user.UserId == actor && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current()) return null;
        var fingerprint = Fingerprint(scope, actor, budget, ct);
        var signed = await projection.ReadAsync<PromotionFinancialSubjectDocument>(fingerprint, "financial-subject", budget, ct);
        return Current() && Matches(signed, scope, actor, fingerprint, clock.UtcNow) ? signed : null;
    }

    internal static bool Matches(PromotionFinancialSubjectDocument? document, CampaignPolicyScope scope,
        Guid actor, string fingerprint, DateTimeOffset at) => document is not null && document.Purpose == "financial-subject"
        && document.RequestFingerprint == fingerprint && CampaignCanonicalWriter.IsFingerprint(fingerprint)
        && document.Scope == scope && document.ActorUserId == actor && actor != Guid.Empty
        && document.CustomerId != Guid.Empty && document.Version > 0
        && PromotionOwnerApprovalProjection.Window(document.ApprovalReference, document.ValidFrom, document.ValidUntil, at);

    internal static string Fingerprint(CampaignPolicyScope scope, Guid actor, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        using var writer = new CampaignCanonicalWriter("tooba.promotion.owner.financial-subject.v1", budget, ct);
        writer.Scope(scope); writer.Id(actor); return writer.Complete();
    }
}
