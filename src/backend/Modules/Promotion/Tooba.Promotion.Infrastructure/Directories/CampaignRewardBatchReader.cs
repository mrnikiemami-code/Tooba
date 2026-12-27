using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// S13 composes the SAME S12 request-local pipeline; neither a nested handler nor an independent cart read.
// All diagnostic math is performed before FinalizeCartAsync; stale candidates are discarded.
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
        var goods = new Dictionary<Guid, IReadOnlyList<CampaignRewardGoodsProposal>>();
        var limited = false;
        try
        {
            foreach (var batch in prepared.Batches)
                foreach (var decision in batch.Decisions)
                    if (decision.Eligible == true) budget.ChargeWork(1L + decision.Purchases.Count);
            snapshots = await rewards.ReadAsync(prepared, budget, token);
            facts = await factsReader.ReadAsync(prepared, snapshots, budget, token);
            // ChargeWorkBudget in the fact reader already accounts for each benefit × matched line
            // relationship. No additional owner queries, and each candidate uses its own baseline.
            foreach (var batch in prepared.Batches)
                foreach (var decision in batch.Decisions)
                {
                    token.ThrowIfCancellationRequested();
                    if (!CampaignRewardSnapshotReader.IsRewardCandidate(decision)
                        || !snapshots.TryGetValue(decision.RevisionId, out var snapshot)
                        || !facts.Candidates.TryGetValue(decision.RevisionId, out var ownerFacts)) continue;
                    var terms = snapshot.Terms;
                    if (terms.Document.Currency != batch.Currency || terms.SellerPartyId != decision.CampaignSellerId
                        || terms.CampaignId != decision.CampaignId || terms.PromotionId != decision.PromotionId
                        || terms.PromotionVersionId != decision.VersionId || terms.RuleVersion != decision.RuleVersion
                        || terms.TermsFingerprint != decision.TermsFingerprint) continue;
                    goods.Add(decision.RevisionId, CampaignRewardGoodsPolicy.CalculateIndependent(
                        terms.Document.Benefits, ownerFacts.PaidMoneyBasis, decision.Lines, terms.SellerPartyId));
                }
            staleOwners = await factsReader.VerifyAsync(prepared, facts, token);
        }
        catch (CampaignRewardResourceLimitException)
        {
            limited = true;
            // No subset of reward terms/facts is returned. S12 still receives its normal final fence.
            snapshots = new Dictionary<Guid, RewardSnapshotRead>();
            goods.Clear();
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
                || read.Terms.RuleVersion != d.RuleVersion || read.Terms.TermsFingerprint != d.TermsFingerprint
                || read.Terms.CampaignId != d.CampaignId || read.Terms.Document.Currency != d.Currency)
                return new CampaignRewardCandidatePreparation(d, "RECONFIRM_REQUIRED", null, null);
            if (staleOwners.Contains(d.RevisionId))
                return new CampaignRewardCandidatePreparation(d, "STALE_REWARD_OWNER_FACTS", null, null);
            if (!facts.Candidates.TryGetValue(d.RevisionId, out var ownerFacts))
                return new CampaignRewardCandidatePreparation(d, "OWNER_FACTS_UNPROVED", null, null);
            if (!goods.TryGetValue(d.RevisionId, out var proposals))
                return new CampaignRewardCandidatePreparation(d, "CASH_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            // Bind any calculated proposal to the exact verified S12 paid IDs as a final invariant.
            var verifiedIds = d.LineIds.ToHashSet();
            if (verifiedIds.Count != d.LineIds.Count || proposals.Any(p => p.Calculation is { } calc
                && (calc.Currency != d.Currency || calc.Lines.Count != verifiedIds.Count
                    || !calc.Lines.Select(l => l.LineId).ToHashSet().SetEquals(verifiedIds))))
                return new CampaignRewardCandidatePreparation(d, "STALE_REWARD_OWNER_FACTS", null, null);

            var status = ownerFacts.UnresolvedGates.Count > 0 ? "OWNER_FACTS_BLOCKED"
                : proposals.Count == 0 ? "PREPARED_NOT_CALCULATED"
                : proposals.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
                    ? "CASH_PROPOSALS_BLOCKED" : "CASH_PROPOSALS_NOT_ADMITTED";
            // Other family/owner gates remain visible. Cash diagnostics are not a whole-campaign
            // decision; even a Calculated proposal requires S14 admission.
            return new CampaignRewardCandidatePreparation(d, status,
                read.Terms, read.PayloadHash, ownerFacts, proposals);
        }).ToArray();
        return new(verified, candidates);
    }
}
