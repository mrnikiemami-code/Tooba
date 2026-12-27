using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// S13 composes the SAME S12 request-local pipeline; neither a nested handler nor an independent cart read.
// Later math must be performed before FinalizeCartAsync, then stale candidates discarded.
internal sealed class CampaignRewardBatchReader(CampaignCartEligibilityReader eligibility,
    CampaignRewardSnapshotReader rewards, CampaignRewardFactsReader factsReader,
    CampaignRewardEvaluationSettings settings) : ICampaignRewardBatchReader
{
    public async Task<CampaignRewardBatchPreparation> ReadAsync(Guid cartId, Guid? authenticatedUserId,
        string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment, CancellationToken token)
    {
        var prepared = await eligibility.PrepareCartAsync(cartId, authenticatedUserId, guestSecret, token, selectedPayment);
        var budget = new CampaignRewardWorkBudget(settings);
        IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots = new Dictionary<Guid, RewardSnapshotRead>();
        RewardFactRead facts = new(new Dictionary<Guid, CampaignRewardCandidateFacts>());
        IReadOnlySet<Guid> staleOwners = new HashSet<Guid>();
        var limited = false;
        try
        {
            foreach (var batch in prepared.Batches)
                foreach (var decision in batch.Decisions)
                    if (decision.Eligible == true) budget.ChargeWork(1L + decision.Purchases.Count);
            snapshots = await rewards.ReadAsync(prepared, budget, token);
            facts = await factsReader.ReadAsync(prepared, snapshots, budget, token);
            staleOwners = await factsReader.VerifyAsync(prepared, facts, token);
        }
        catch (CampaignRewardResourceLimitException)
        {
            limited = true;
            // No subset of reward terms/facts is returned. S12 still receives its normal final fence.
            snapshots = new Dictionary<Guid, RewardSnapshotRead>();
        }
        var verified = await eligibility.FinalizeCartAsync(prepared, token,
            snapshots.ToDictionary(x => x.Key, x => x.Value.PayloadHash));
        var candidates = verified.Decisions.Select(d =>
        {
            if (d.Eligible != true) return new CampaignRewardCandidatePreparation(d,
                d.Eligible == false ? "NOT_ELIGIBLE" : d.Reason, null, null);
            if (limited) return new CampaignRewardCandidatePreparation(d, CampaignRewardResourceLimitException.Code, null, null);
            if (!snapshots.TryGetValue(d.RevisionId, out var read)
                || read.Terms.PromotionId != d.PromotionId || read.Terms.PromotionVersionId != d.VersionId
                || read.Terms.RuleVersion != d.RuleVersion || read.Terms.TermsFingerprint != d.TermsFingerprint)
                return new CampaignRewardCandidatePreparation(d, "RECONFIRM_REQUIRED", null, null);
            if (staleOwners.Contains(d.RevisionId))
                return new CampaignRewardCandidatePreparation(d, "STALE_REWARD_OWNER_FACTS", null, null);
            if (!facts.Candidates.TryGetValue(d.RevisionId, out var ownerFacts))
                return new CampaignRewardCandidatePreparation(d, "OWNER_FACTS_UNPROVED", null, null);
            return new CampaignRewardCandidatePreparation(d,
                ownerFacts.UnresolvedGates.Count == 0 ? "PREPARED_NOT_CALCULATED" : "OWNER_FACTS_BLOCKED",
                read.Terms, read.PayloadHash, ownerFacts);
        }).ToArray();
        return new(verified, candidates);
    }
}
