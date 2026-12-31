using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// Single canonical identity for writers, exact replay, reconciliation and redelivery.
// Scope is the canonical namespace hash, never the caller's scope text.
internal static class PromotionClaimEventIdentity
{
    internal static Guid Reserved(string ns, Guid claimId, Guid operationId, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        using var w = new CampaignCanonicalWriter("tooba.promotion.claim.reserved-event.v1", budget, token);
        w.Text(ns); w.Id(claimId); w.Id(operationId); w.Number(1);
        return Guid.ParseExact(w.Complete()[..32], "N");
    }

    internal static Guid Terminal(string ns, Guid claimId, PromotionClaimStatus destination,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        using var w = new CampaignCanonicalWriter("tooba.promotion.claim.terminal-event.v1", budget, token);
        w.Text(ns); w.Id(claimId); w.Number(2); w.Number((int)destination);
        return Guid.ParseExact(w.Complete()[..32], "N");
    }
}
