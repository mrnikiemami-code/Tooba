using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// S13 composes the SAME S12 request-local pipeline; neither a nested handler nor an independent cart read.
// All diagnostic math is performed before FinalizeCartAsync; stale candidates are discarded.
internal sealed class CampaignRewardBatchReader(CampaignCartEligibilityReader eligibility,
    CampaignRewardSnapshotReader rewards, CampaignRewardFactsReader factsReader,
    CampaignRewardEvaluationSettings settings, CampaignRewardSetPriceProofReader? setPriceProofReader = null,
    CampaignRewardEconomicBundleProofReader? economicBundleProofReader = null) : ICampaignRewardBatchReader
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
        var tiers = new Dictionary<Guid, IReadOnlyList<CampaignRewardTierProposal>>();
        var setPrices = new Dictionary<Guid, IReadOnlyList<CampaignRewardSetPriceProposal>>();
        var economicBundles = new Dictionary<Guid, IReadOnlyList<CampaignRewardEconomicBundleProposal>>();
        var gifts = new Dictionary<Guid, IReadOnlyList<CampaignRewardGiftProposal>>();
        var limited = false;
        try
        {
            foreach (var batch in prepared.Batches)
                foreach (var decision in batch.Decisions)
                    if (decision.Eligible == true) budget.ChargeWork(1L + decision.Purchases.Count);
            snapshots = await rewards.ReadAsync(prepared, budget, token);
            facts = await factsReader.ReadAsync(prepared, snapshots, budget, token);
            var setPriceProofs = setPriceProofReader is null
                ? new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>>()
                : await setPriceProofReader.ReadAsync(prepared, snapshots, facts.Candidates, budget, token);
            var bundleProofs = economicBundleProofReader is null
                ? new Dictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>>()
                : await economicBundleProofReader.ReadAsync(prepared, snapshots, facts, budget, token);
            // All owner reads are batched above. ChargeWorkBudget already covers benefit ×
            // matched-line relations; every candidate uses its independent approved baseline.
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
                    tiers.Add(decision.RevisionId, CampaignRewardTierScopedPolicy.CalculateIndependent(
                        terms.Document.Benefits, ownerFacts.PaidMoneyBasis, decision.Lines, terms.SellerPartyId));
                    setPrices.Add(decision.RevisionId, CampaignRewardSetPriceScopedPolicy.CalculateIndependent(
                        terms.Document.Benefits, ownerFacts.PaidMoneyBasis, decision.Lines, terms.SellerPartyId,
                        prepared.Cart.Market, batch.Currency, setPriceProofs.GetValueOrDefault(decision.RevisionId)
                            ?? new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>()));
                    economicBundles.Add(decision.RevisionId, CampaignRewardEconomicBundlePolicy.CalculateIndependent(
                        terms.Document.Benefits, ownerFacts.PaidMoneyBasis, decision.Lines, terms.SellerPartyId,
                        prepared.Cart.Market, batch.Currency, bundleProofs.GetValueOrDefault(decision.RevisionId)
                            ?? new Dictionary<Guid, CampaignRewardEconomicBundleProof>()));
                    gifts.Add(decision.RevisionId, CampaignRewardGiftPolicy.CalculateIndependent(terms, ownerFacts,
                        decision.Lines, tiers[decision.RevisionId], prepared.Context.Edition.Edition == ToobaEdition.Marketplace,
                        prepared.Cart.Market, (int)prepared.Cart.Channel));
                }
            staleOwners = await factsReader.VerifyAsync(prepared, facts, token);
        }
        catch (CampaignRewardResourceLimitException)
        {
            limited = true;
            // No subset of reward terms/facts is returned. S12 still receives its normal final fence.
            snapshots = new Dictionary<Guid, RewardSnapshotRead>();
            goods.Clear();
            tiers.Clear();
            setPrices.Clear();
            economicBundles.Clear();
            gifts.Clear();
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
            if (!tiers.TryGetValue(d.RevisionId, out var tierProposals))
                return new CampaignRewardCandidatePreparation(d, "TIER_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!setPrices.TryGetValue(d.RevisionId, out var setPriceProposals))
                return new CampaignRewardCandidatePreparation(d, "SETPRICE_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!economicBundles.TryGetValue(d.RevisionId, out var bundleProposals))
                return new CampaignRewardCandidatePreparation(d, "ECONOMIC_BUNDLE_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            if (!gifts.TryGetValue(d.RevisionId, out var giftProposals))
                return new CampaignRewardCandidatePreparation(d, "GIFT_PROPOSALS_UNPROVED",
                    read.Terms, read.PayloadHash, ownerFacts);
            // Bind every calculated proposal to the exact verified S12 paid IDs and currency/scale.
            if (!ProposalsMatch(d, read.Terms.CurrencyScale, proposals, tierProposals, setPriceProposals, bundleProposals, giftProposals))
                return new CampaignRewardCandidatePreparation(d, "STALE_REWARD_OWNER_FACTS", null, null);

            var status = ownerFacts.UnresolvedGates.Count > 0 ? "OWNER_FACTS_BLOCKED"
                : ProposalStatus(proposals, tierProposals, setPriceProposals, bundleProposals, giftProposals);
            // Every family/owner gate remains visible. No calculation authorizes a whole
            // campaign; even Calculated is a diagnostic that requires S14 admission.
            return new CampaignRewardCandidatePreparation(d, status,
                read.Terms, read.PayloadHash, ownerFacts, proposals, tierProposals, setPriceProposals, bundleProposals, giftProposals);
        }).ToArray();
        return new(verified, candidates);
    }

    internal static bool ProposalsMatch(CampaignCartEligibilityDecision decision, int currencyScale,
        IReadOnlyList<CampaignRewardGoodsProposal> goods, IReadOnlyList<CampaignRewardTierProposal> tiers,
        IReadOnlyList<CampaignRewardSetPriceProposal>? setPrices = null,
        IReadOnlyList<CampaignRewardEconomicBundleProposal>? economicBundles = null,
        IReadOnlyList<CampaignRewardGiftProposal>? gifts = null)
    {
        var verifiedIds = decision.LineIds.ToHashSet();
        bool Matches(string currency, int scale, IEnumerable<Guid> lineIds)
        {
            var ids = lineIds.ToArray();
            return currency == decision.Currency && scale == currencyScale && ids.Length == verifiedIds.Count
                && ids.ToHashSet().SetEquals(verifiedIds);
        }
        return verifiedIds.Count == decision.LineIds.Count
            && goods.All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && tiers.All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && (setPrices ?? []).All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && (economicBundles ?? []).All(p => p.Calculation is not { } c
                || Matches(c.Currency, c.CurrencyScale, c.Lines.Select(l => l.LineId)))
            && (gifts ?? []).All(p => p.Calculation is not { } c
                || c.RevisionId == decision.RevisionId && c.TermsFingerprint == decision.TermsFingerprint
                && Matches(c.Currency, c.CurrencyScale, c.MatchedLineIds));
    }

    private static string ProposalStatus(IReadOnlyList<CampaignRewardGoodsProposal> goods,
        IReadOnlyList<CampaignRewardTierProposal> tiers, IReadOnlyList<CampaignRewardSetPriceProposal> setPrices,
        IReadOnlyList<CampaignRewardEconomicBundleProposal> bundles, IReadOnlyList<CampaignRewardGiftProposal> gifts)
    {
        if (goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0 && bundles.Count == 0 && gifts.Count == 0) return "PREPARED_NOT_CALCULATED";
        bool blocked = goods.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || tiers.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || setPrices.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || bundles.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid)
            || gifts.Any(p => p.Status is CampaignRewardGoodsStatus.Blocked or CampaignRewardGoodsStatus.Invalid);
        if (gifts.Count > 0)
        {
            if (goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0 && bundles.Count == 0)
                return blocked ? "GIFT_PROPOSALS_BLOCKED" : "GIFT_PROPOSALS_NOT_ADMITTED";
            return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (bundles.Count > 0)
        {
            if (goods.Count == 0 && tiers.Count == 0 && setPrices.Count == 0)
                return blocked ? "ECONOMIC_BUNDLE_PROPOSALS_BLOCKED" : "ECONOMIC_BUNDLE_PROPOSALS_NOT_ADMITTED";
            return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (setPrices.Count > 0)
        {
            if (goods.Count == 0 && tiers.Count == 0)
                return blocked ? "SETPRICE_PROPOSALS_BLOCKED" : "SETPRICE_PROPOSALS_NOT_ADMITTED";
            return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
        }
        if (tiers.Count == 0) return blocked ? "CASH_PROPOSALS_BLOCKED" : "CASH_PROPOSALS_NOT_ADMITTED";
        if (goods.Count == 0) return blocked ? "TIER_PROPOSALS_BLOCKED" : "TIER_PROPOSALS_NOT_ADMITTED";
        return blocked ? "REWARD_PROPOSALS_BLOCKED" : "REWARD_PROPOSALS_NOT_ADMITTED";
    }
}
