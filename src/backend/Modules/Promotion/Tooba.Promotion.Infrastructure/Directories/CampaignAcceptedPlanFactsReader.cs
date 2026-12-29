using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Complete server facts from genuine owner sources. Diagnostic S13 estimates, client
/// DTOs, inferred approval/TTL/calendar, or developer fixtures are not authoritative producers.</summary>
internal sealed record CampaignAcceptedPlanFacts(CampaignCompositionCandidateSet Candidates,
    CampaignCompositionAuthorityFacts Authority, CampaignCompositionCapacitySnapshot Capacity,
    CampaignCompositionPolicySnapshot Policy, CampaignSelectedCompositionEvidence Evidence,
    CampaignAcceptedOwnerEvidence Owner, CampaignLegacyShadowCapture? LegacyShadow = null);

/// <summary>Required authoritative producer for S14-11 integration. Verify the acceptance reference
/// with Checkout, the current subject, exact persisted selections, all candidate versions and all
/// funding/stock/capacity/calendar/TTL/gate proofs. Return null if any owner is unavailable.
/// Reads only; release any snapshot/transaction before returning. Never reserve or publish here.</summary>
internal interface ICampaignAcceptedPlanFactsReader
{
    Task<CampaignAcceptedPlanFacts?> ReadAsync(PromotionDbContext db, ReservePromotionClaimRequest request,
        PromotionAcceptedReserveIdentity expected, CampaignRewardWorkBudget budget, CancellationToken token);
}
