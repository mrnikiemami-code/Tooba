using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Fresh goods/gift/shipping then credit and loyalty on their exact final net.
/// Every benefit and actual resource is reconciled before returning an arithmetic preview.</summary>
internal static class CampaignSelectedDeferredPhase
{
    internal static CampaignSelectedDeferredPhaseResult Calculate(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
        => CalculateForCostPhase(basis, authority, selected, policy, giftEvidence, shippingEvidence, deferredEvidence, budget, token, out _);

    internal static CampaignSelectedDeferredPhaseResult CalculateForCostPhase(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignSelectedMerchandiseExecution? completed, CampaignSelectedSearchPreparation? prepared = null)
    {
        completed = null;
        token.ThrowIfCancellationRequested();
        try
        {
            var replay = policy?.Rules.DirectOrderCap == CampaignDirectOrderCapRule.UniqueMonetaryBenefitPerPhase
                ? new CampaignSelectedOrderCapReplay() : null;
            var result = RunPass(basis, authority, selected, policy, giftEvidence, shippingEvidence, deferredEvidence,
                budget, token, replay, out completed, prepared);
            if (result.Reason != CampaignSelectedDeferredPhaseReason.InternalReplayRequired) return result;
            // One bounded replay from the original frozen inputs. In particular, never
            // carry first-pass paid quantities, shipping balances, gift stock or grant slices.
            if (replay is null || selected is null || !replay.Begin(selected.Count))
                return Fail(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved, CampaignSelectedDeferredPhaseStatus.PolicyBlocked);
            result = RunPass(basis, authority, selected, policy, giftEvidence, shippingEvidence, deferredEvidence,
                budget, token, replay, out completed, prepared);
            return result.Reason == CampaignSelectedDeferredPhaseReason.InternalReplayRequired
                ? Fail(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved, CampaignSelectedDeferredPhaseStatus.PolicyBlocked)
                : result;
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return Fail(CampaignSelectedDeferredPhaseReason.ResourceExhausted, CampaignSelectedDeferredPhaseStatus.ResourceLimit);
        }
    }

    private static CampaignSelectedDeferredPhaseResult RunPass(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token, CampaignSelectedOrderCapReplay? replay,
        out CampaignSelectedMerchandiseExecution? completed, CampaignSelectedSearchPreparation? prepared)
    {
        completed = null;
        var ship = CampaignSelectedShippingPhase.CalculateForDeferredPhase(basis, authority, selected, policy,
            giftEvidence, shippingEvidence, budget, token, out var execution, replay, prepared);
        if (ship.Preview is not { } preview || execution is null)
            return new(ship.Status switch
            {
                CampaignSelectedShippingPhaseStatus.ResourceLimit => CampaignSelectedDeferredPhaseStatus.ResourceLimit,
                CampaignSelectedShippingPhaseStatus.PolicyBlocked => CampaignSelectedDeferredPhaseStatus.PolicyBlocked,
                CampaignSelectedShippingPhaseStatus.ChoiceRequired => CampaignSelectedDeferredPhaseStatus.ChoiceRequired,
                _ => CampaignSelectedDeferredPhaseStatus.IncompleteFacts
            }, CampaignSelectedDeferredPhaseReason.ShippingStageBlocked, ShippingReason: ship.Reason, GiftReason: ship.GiftReason,
                MerchandiseReason: ship.MerchandiseReason);
        var result = CalculateCore(basis!, selected!, policy!, preview, execution, deferredEvidence, budget, token, replay);
        // The first-pass witnesses exist only inside this invocation. Guard all protected
        // applications (including gifts) before beginning or accepting the single replay.
        if (replay is not null && (result.Reason == CampaignSelectedDeferredPhaseReason.InternalReplayRequired
            || replay.IsReplaying && result.Status == CampaignSelectedDeferredPhaseStatus.Prepared)
            && !replay.FenceProtected(preview, execution, giftEvidence!, budget, token))
            return Fail(CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved, CampaignSelectedDeferredPhaseStatus.PolicyBlocked);
        if (result.Status == CampaignSelectedDeferredPhaseStatus.Prepared && result.Preview is not null) completed = execution;
        return result;
    }

    private static CampaignSelectedDeferredPhaseResult CalculateCore(CampaignSelectedMerchandiseBasis basis,
        IReadOnlyList<CampaignSelectedMerchandiseCampaign> selected, CampaignCompositionPolicySnapshot policy,
        CampaignSelectedShippingPhasePreview shipping, CampaignSelectedMerchandiseExecution execution,
        IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? evidence, ICampaignCompositionWorkBudget budget, CancellationToken token,
        CampaignSelectedOrderCapReplay? replay)
    {
        var authority = execution.Authority;
        if (evidence is null) return Fail(CampaignSelectedDeferredPhaseReason.UnprovedDeferredEvidence);
        var merch = shipping.GiftPhase.Merchandise;
        budget.ChargeWork((long)evidence.Count + selected.Count + shipping.DeferredBenefits.Count
            + merch.Steps.Count + shipping.Shipping.Count);
        var sources = selected.ToDictionary(s => s.Candidate.Id);
        var resources = execution.Quantities.ResourceIndex;
        var pending = shipping.DeferredBenefits.ToHashSet();
        var proofs = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedDeferredOwnerEvidence>();
        foreach (var proof in evidence)
        {
            token.ThrowIfCancellationRequested();
            if (proof?.Id is null || !proofs.TryAdd(proof.Id, proof)) return Fail(CampaignSelectedDeferredPhaseReason.UnprovedDeferredEvidence);
        }
        var goodsByCandidate = merch.Steps.ToLookup(s => s.Id.CandidateId);
        var shipByCandidate = shipping.Shipping.ToLookup(s => s.Id.CandidateId);
        var steps = new List<CampaignSelectedDeferredStep>();
        var receipts = new List<CampaignSelectedOrderCapReceipt>();
        var spent = new HashSet<CampaignCompositionResourceKey>();
        var grants = new List<(CampaignSelectedDeferredDraft Draft, CampaignSelectedCreditAward? Credit,
            IEnumerable<CampaignSelectedDeferredGrantBinding> Bindings)>();
        foreach (var candidate in execution.Candidates)
        {
            token.ThrowIfCancellationRequested();
            var source = sources[candidate.Id] with { Candidate = candidate };
            var terms = source.Terms;
            budget.ChargeWork((long)terms.Document.Benefits.Count + candidate.Gates!.Decisions.Count);
            var gates = candidate.Gates.Decisions.Select(d => d.GateId).ToHashSet(StringComparer.Ordinal);
            if (CampaignRewardOrderCapPolicy.RequiredGates.Any(g => !gates.Contains(g)))
                return Fail(CampaignSelectedDeferredPhaseReason.MissingGateEvidence, CampaignSelectedDeferredPhaseStatus.PolicyBlocked);
            var stamp = new CampaignRewardScopeStamp(authority.CartId, authority.CartVersion, candidate.Id.CampaignId,
                candidate.Id.RevisionId, candidate.TermsFingerprint, authority.Currency.Code!, authority.Currency.Scale,
                candidate.MatchedLineIds);
            var benefits = terms.Document.Benefits.Where(b => CampaignRewardCreditPolicy.Supports(b)
                || CampaignRewardLoyaltyPolicy.Supports(b)).ToArray();
            var drafts = new List<CampaignSelectedDeferredDraft>();
            ILookup<Guid, CampaignSelectedDeferredGrantBinding>? byBenefit = null;
            if (benefits.Length > 0)
            {
                if (!proofs.Remove(candidate.Id, out var proof))
                    return Fail(CampaignSelectedDeferredPhaseReason.UnprovedDeferredEvidence);
                var dimensions = benefits.ToDictionary(b => b.BenefitId, b => CampaignRewardCreditPolicy.Supports(b)
                    ? CampaignPlanDimension.DeferredCredit : CampaignPlanDimension.LoyaltyPoints);
                if (!CampaignSelectedDeferredGrantFence.TryPrepare(source, authority, policy, proof, dimensions, resources,
                    budget, token, out byBenefit))
                    return Fail(CampaignSelectedDeferredPhaseReason.UnprovedDeferredEvidence);
                if (!TryNet(execution.Money, candidate, terms, stamp, budget, token, out var net) || net is null)
                    return Fail(CampaignSelectedDeferredPhaseReason.UnprovedDeferredNet);
                CampaignCompositionInputFreeze.ChargeSort(benefits.Length, budget);
                foreach (var benefit in benefits.OrderBy(b => CampaignRewardCreditPolicy.Supports(b) ? 0 : 1).ThenBy(b => b.BenefitId))
                {
                    token.ThrowIfCancellationRequested();
                    budget.ChargeWork(1L + terms.Document.Benefits.Count);
                    var id = new CampaignSelectedBenefitId(candidate.Id, benefit.BenefitId);
                    if (!pending.Remove(id)) return Fail(CampaignSelectedDeferredPhaseReason.BenefitCoverageUnproved);
                    CampaignSelectedCreditDemand? credit = null;
                    CampaignSelectedLoyaltyAward? loyalty = null;
                    if (CampaignRewardCreditPolicy.Supports(benefit))
                    {
                        if (CampaignRewardCreditPolicy.RequiredGates.Any(g => !gates.Contains(g)))
                            return Fail(CampaignSelectedDeferredPhaseReason.MissingGateEvidence, CampaignSelectedDeferredPhaseStatus.PolicyBlocked);
                        if (!CampaignRewardCreditPolicy.TryTerms(terms, benefit, out var cap, out var orderCap)
                            || !CampaignRewardCreditPolicy.TryRequested(benefit, net.NetMinor, cap, out var requested))
                            return Fail(CampaignSelectedDeferredPhaseReason.DeferredTermsUnproved);
                        credit = new(requested, cap, orderCap, benefit.CreditExpiryKind!, benefit.CreditExpiryDays);
                    }
                    else
                    {
                        if (CampaignRewardLoyaltyPolicy.RequiredGates.Any(g => !gates.Contains(g)))
                            return Fail(CampaignSelectedDeferredPhaseReason.MissingGateEvidence, CampaignSelectedDeferredPhaseStatus.PolicyBlocked);
                        if (!CampaignRewardLoyaltyPolicy.TryTerms(terms, benefit, out var cap)
                            || !CampaignRewardLoyaltyPolicy.TryAward(benefit, net.NetMinor, cap, out var increments, out var points))
                            return Fail(CampaignSelectedDeferredPhaseReason.DeferredTermsUnproved);
                        loyalty = new(points, increments, cap, points == 0 ? CampaignRewardLoyaltyFundingStatus.NotRequiredForZeroAward
                            : CampaignRewardLoyaltyFundingStatus.OwnerValuationUnproved);
                    }
                    budget.ChargePayload(96);
                    drafts.Add(new(id, benefit, stamp, net, credit, loyalty));
                }
            }
            // The cap is evaluated once, including campaigns with only direct awards.
            // Gift cost and points do not enter its monetary allowance.
            if (!CampaignSelectedOrderCapFence.TryReconcile(candidate, terms, stamp, policy.Rules,
                goodsByCandidate[candidate.Id], shipByCandidate[candidate.Id], drafts, budget, token,
                out var receipt, out var creditAwards, out var reason, replay))
                return Fail(reason, reason == CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved
                    ? CampaignSelectedDeferredPhaseStatus.PolicyBlocked : CampaignSelectedDeferredPhaseStatus.IncompleteFacts);
            receipts.Add(receipt!);
            foreach (var draft in drafts)
            {
                token.ThrowIfCancellationRequested();
                CampaignSelectedCreditAward? credit = creditAwards.GetValueOrDefault(draft.Id.BenefitId);
                if ((credit is null) != (draft.Credit is null)) return Fail(CampaignSelectedDeferredPhaseReason.OrderCapUnproved);
                budget.ChargePayload(48);
                grants.Add((draft, credit, byBenefit![draft.Id.BenefitId]));
            }
        }
        if (pending.Count != 0 || proofs.Count != 0) return Fail(CampaignSelectedDeferredPhaseReason.BenefitCoverageUnproved);
        if (replay is { NeedsReplay: true, IsReplaying: false })
            return Fail(CampaignSelectedDeferredPhaseReason.InternalReplayRequired);
        foreach (var (draft, credit, bindings) in grants)
        {
            token.ThrowIfCancellationRequested();
            bool positive = credit?.AwardMinor > 0 || draft.Loyalty?.AwardPoints > 0;
            if (!CampaignSelectedDeferredGrantFence.TryAllocate(positive, bindings, spent, budget, token, out var slices))
                return Fail(CampaignSelectedDeferredPhaseReason.GrantResourceUnproved);
            steps.Add(new(draft.Id, draft.Scope, draft.Net, credit, draft.Loyalty, slices));
        }
        if (!CampaignSelectedMerchandiseInvariantFence.Matches(execution.Candidates, merch.Steps, [],
            budget, token, shipping.GiftPhase.Gifts, shipping.Shipping, steps))
            return Fail(CampaignSelectedDeferredPhaseReason.InvariantClaimsUnproved);
        return new(CampaignSelectedDeferredPhaseStatus.Prepared, CampaignSelectedDeferredPhaseReason.Prepared,
            new(shipping, steps.AsReadOnly(), receipts.AsReadOnly()));
    }

    private static bool TryNet(CampaignSelectedMoneyLedger money, CampaignCompositionCandidate candidate,
        CampaignRewardSnapshotTerms terms, CampaignRewardScopeStamp stamp,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignRewardNetAmounts? net)
    {
        net = null;
        if (!money.TryProject(candidate, budget, token, out var scope)
            || scope is null) return false;
        var rows = new List<CampaignRewardSelectedNetLine>();
        foreach (var group in scope.Original.Groups)
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1); budget.ChargePayload(64);
                if (!scope.RemainingByLine.TryGetValue(line.LineId, out var payable)
                    || !CampaignRewardMath.TrySubtractMinor(line.BaseMinor, payable, out var direct)) return false;
                rows.Add(new(line.LineId, group.Key.Price.PriceId, line.BaseMinor, direct));
            }
        CampaignCompositionInputFreeze.ChargeSort(rows.Count, budget);
        return CampaignRewardDeferredBasisPolicy.TryResolveNetAmounts(terms, stamp, scope.Original, rows, out net)
            && net is not null && net.NetMinor == scope.TotalRemainingMinor
            && net.Lines.All(l => scope.RemainingByLine.TryGetValue(l.LineId, out var amount) && amount == l.NetMinor);
    }

    private static CampaignSelectedDeferredPhaseResult Fail(CampaignSelectedDeferredPhaseReason reason,
        CampaignSelectedDeferredPhaseStatus status = CampaignSelectedDeferredPhaseStatus.IncompleteFacts) => new(status, reason);
}
