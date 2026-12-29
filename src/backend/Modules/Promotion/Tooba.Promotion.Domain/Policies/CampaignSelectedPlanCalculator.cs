using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Invocation-local ledger, never a caller-provided preview.
internal sealed record CampaignSelectedMerchandiseExecution(CampaignCompositionAuthorityFacts Authority,
    IReadOnlyList<CampaignCompositionCandidate> Candidates, CampaignSelectedQuantityFence Quantities);

/// <summary>Ordered S14 merchandise stage, on the complete frozen basis. Deliberately
/// NOT ICampaignCompositionRepricer: no complete economic result until all downstream
/// dimensions, caps, resource proof, cost/funding and final selected-plan fence exist.</summary>
public static class CampaignSelectedPlanCalculator
{
    private sealed record Work(CampaignCompositionCandidate Candidate, BenefitInput Benefit,
        CampaignSelectedMerchandiseFamily Family, CampaignRewardSetPriceMatrixProof? SetPriceProof,
        CampaignRewardEconomicBundleProof? EconomicBundleProof,
        IReadOnlySet<string> VerifiedGates)
    {
        internal CampaignSelectedBenefitId Id => new(Candidate.Id, Benefit.BenefitId);
    }

    /// <summary>Pure diagnostic stage. No guessed policy, priority or fallback on blocked work.
    /// Every authored benefit is classified; unresolved economic families prevent a partial winner.</summary>
    public static CampaignSelectedMerchandiseStageResult CalculateMerchandise(
        CampaignSelectedMerchandiseBasis? basis, CampaignCompositionAuthorityFacts? authority,
        IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected, CampaignCompositionPolicySnapshot? policy,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try { return CalculateForGiftPhase(basis, authority, selected, policy, budget, token, out _); }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignSelectedMerchandiseStageStatus.ResourceLimit, CampaignSelectedMerchandiseStageReason.ResourceExhausted);
        }
    }

    internal static CampaignSelectedMerchandiseStageResult CalculateForGiftPhase(
        CampaignSelectedMerchandiseBasis? basis, CampaignCompositionAuthorityFacts? authority,
        IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected, CampaignCompositionPolicySnapshot? policy,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignSelectedMerchandiseExecution? execution, CampaignSelectedOrderCapReplay? replay = null, CampaignSelectedSearchPreparation? prepared = null)
    {
        execution = null;
        if (basis is null || authority is not { Complete: true, Resources: not null }
            || authority.Scope != basis.Scope || authority.CartId != basis.CartId || authority.CartVersion != basis.CartVersion
            || authority.EvaluatedAt != basis.EvaluatedAt || authority.Currency != basis.Money.Currency
            || !CampaignCanonicalWriter.IsFingerprint(authority.BaselineFingerprint)
            || !CampaignRewardMath.IsMinor(authority.OriginalDirectPayableMinor)
            || authority.OriginalDirectPayableMinor < basis.Money.TotalMinor || selected is not { Count: > 0 })
            return Unknown(CampaignSelectedMerchandiseStageReason.UnprovedInput);
        if (policy is null || !policy.IsCurrent(authority.CurrentApprovedPolicy, basis.Scope, basis.EvaluatedAt))
            return Block(CampaignSelectedMerchandiseStageReason.MissingOrStalePolicy);
        var rules = policy.Rules;
        if (rules.PricePrecedence != CampaignPricePrecedence.SetPriceFirst || rules.Overlap != CampaignOverlapRule.DisallowSharedQuantity
            || rules.MerchandiseOrder is not { Count: 3 } || selected.Count > rules.MaximumStack)
            return Block(CampaignSelectedMerchandiseStageReason.MissingOrStalePolicy);

        budget.ChargeWork(selected.Count);
        var sources = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign>();
        foreach (var source in selected)
        {
            token.ThrowIfCancellationRequested();
            if (source?.Candidate?.Id is not { } id || !sources.TryAdd(id, source))
                return Unknown(CampaignSelectedMerchandiseStageReason.UnprovedInput);
        }
        CampaignCompositionAuthorityFacts frozenAuthority;
        CampaignCompositionCandidate[] candidates;
        CampaignSelectedQuantityFence? quantities;
        if (prepared is null)
        {
            if (!CampaignCompositionInputFreeze.TryFreeze(new(true, selected.Select(s => s.Candidate).ToArray()),
                authority, budget, token, out frozenAuthority, out candidates))
                return Unknown(CampaignSelectedMerchandiseStageReason.UnprovedInput);
            var graph = CampaignCompositionConflictGraph.Build(candidates, budget, token);
            var path = new List<int>();
            for (var i = 0; i < candidates.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (!graph.CanAppend(i, path, budget, token))
                    return Block(CampaignSelectedMerchandiseStageReason.IncompatibleCampaigns);
                path.Add(i);
                if (!CampaignCompositionPolicy.GatesMatch(candidates[i], frozenAuthority, policy, budget, token))
                    return Block(CampaignSelectedMerchandiseStageReason.MissingGateEvidence);
            }
            quantities = CampaignSelectedQuantityFence.Create(basis, frozenAuthority, budget, token);
        }
        else
        {
            // Authority, graph, gate and quantity basis were checked once by the
            // search. Each calculation (including the bounded cap replay) gets a new ledger.
            if (!prepared.TrySelect(basis, authority, policy, selected, budget, token, out candidates))
                return Unknown(CampaignSelectedMerchandiseStageReason.UnprovedInput);
            frozenAuthority = authority;
            quantities = prepared.NewLedger();
        }
        if (quantities is null) return Unknown(CampaignSelectedMerchandiseStageReason.QuantityUnproved);

        var order = new List<CampaignSelectedMerchandiseFamily> { CampaignSelectedMerchandiseFamily.SetPrice };
        foreach (var family in rules.MerchandiseOrder)
        {
            if (family == CampaignDiscountFamily.Percentage) order.Add(CampaignSelectedMerchandiseFamily.Percentage);
            else if (family == CampaignDiscountFamily.Fixed) order.Add(CampaignSelectedMerchandiseFamily.Fixed);
            else if (family == CampaignDiscountFamily.Tier) order.Add(CampaignSelectedMerchandiseFamily.Tier);
            else return Block(CampaignSelectedMerchandiseStageReason.MissingOrStalePolicy);
        }
        if (order.Distinct().Count() != 4) return Block(CampaignSelectedMerchandiseStageReason.MissingOrStalePolicy);
        var work = order.ToDictionary(f => f, _ => new List<Work>());
        var deferred = new List<CampaignSelectedBenefitId>();
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            var source = sources[candidate.Id];
            var terms = source.Terms;
            if (terms is null || terms.Document is not { Benefits: not null } document
                || terms.CampaignId != candidate.Id.CampaignId || terms.RevisionId != candidate.Id.RevisionId
                || terms.SellerPartyId != candidate.SellerPartyId || terms.TermsFingerprint != candidate.TermsFingerprint
                || document.Currency != basis.Money.Currency.Code || terms.CurrencyScale != basis.Money.Currency.Scale
                || terms.PromotionId == Guid.Empty || terms.PromotionVersionId == Guid.Empty || terms.RuleVersion <= 0
                || source.SetPriceProofs is null || terms.HasCoupon || document.Limits?.ClaimPolicy == "code"
                || document.Benefits.Count != candidate.BenefitIds.Count)
                return Unknown(CampaignSelectedMerchandiseStageReason.UnprovedInput);
            budget.ChargeWork((long)document.Benefits.Count + candidate.BenefitIds.Count + source.SetPriceProofs.Count
                + (source.EconomicBundleProofs?.Count ?? 0));
            var expected = candidate.BenefitIds.ToHashSet();
            var verifiedGates = candidate.Gates!.Decisions.Select(d => d.GateId).ToHashSet(StringComparer.Ordinal);
            foreach (var b in document.Benefits)
            {
                token.ThrowIfCancellationRequested();
                if (b is null || !expected.Remove(b.BenefitId) || b.Tiers is null || b.Caps is null
                    || b.SetPriceTargets is null || b.GiftItems is null || b.CombinationItems is null
                    || b.Tiers.Any(t => t is null || t.Components is null || t.Gifts is null || t.Caps is null))
                    return Unknown(CampaignSelectedMerchandiseStageReason.UnprovedInput);
                CampaignSelectedMerchandiseFamily? family = null;
                if (CampaignRewardSetPriceScopedPolicy.Supports(b) || CampaignRewardEconomicBundlePolicy.Supports(b))
                    family = CampaignSelectedMerchandiseFamily.SetPrice;
                else if (CampaignRewardGoodsPolicy.Supports(b)) family = b.Family == "percentage_off"
                    ? CampaignSelectedMerchandiseFamily.Percentage : CampaignSelectedMerchandiseFamily.Fixed;
                else if (b.Form == CampaignContractRules.Tiered) family = CampaignSelectedMerchandiseFamily.Tier;
                if (CampaignRewardGiftPolicy.Supports(b) || CampaignRewardGiftPolicy.SupportsChoice(b)
                    || CampaignRewardShippingPolicy.Supports(b) || CampaignRewardCreditPolicy.Supports(b)
                    || CampaignRewardLoyaltyPolicy.Supports(b))
                {
                    budget.ChargePayload(48);
                    deferred.Add(new(candidate.Id, b.BenefitId));
                }
                else if (!family.HasValue)
                    return Unknown(CampaignSelectedMerchandiseStageReason.UnsupportedMerchandiseFamily);
                if (family is { } f)
                {
                    budget.ChargePayload(96);
                    work[f].Add(new(candidate, b, f, source.SetPriceProofs.GetValueOrDefault(b.BenefitId),
                        source.EconomicBundleProofs?.GetValueOrDefault(b.BenefitId), verifiedGates));
                }
            }
            var priceIds = document.Benefits.Where(CampaignRewardSetPriceScopedPolicy.Supports).Select(b => b.BenefitId).ToHashSet();
            var packIds = document.Benefits.Where(CampaignRewardEconomicBundlePolicy.Supports).Select(b => b.BenefitId).ToHashSet();
            if (expected.Count != 0 || source.SetPriceProofs.Keys.Any(id => !priceIds.Contains(id))
                || source.EconomicBundleProofs?.Keys.Any(id => !packIds.Contains(id)) == true)
                return Unknown(CampaignSelectedMerchandiseStageReason.UnprovedInput);
        }

        IReadOnlyDictionary<Guid, long> remaining = CampaignSelectedMerchandiseCalculator.InitialRemaining(basis, budget, token);
        var steps = new List<CampaignSelectedMerchandiseStep>();
        foreach (var family in order)
        {
            token.ThrowIfCancellationRequested();
            var phase = work[family];
            // There is no approved intra-family economic priority. Stable IDs are
            // safe only after proving disjoint read scopes; never award first by ID.
            var phaseLines = new HashSet<Guid>();
            foreach (var job in phase)
            {
                budget.ChargeWork(job.Candidate.MatchedLineIds.Count);
                budget.ChargePayload(16L * job.Candidate.MatchedLineIds.Count);
                foreach (var line in job.Candidate.MatchedLineIds)
                {
                    token.ThrowIfCancellationRequested();
                    if (!phaseLines.Add(line)) return Block(CampaignSelectedMerchandiseStageReason.SameFamilyOrderUnproved);
                }
            }
            CampaignCompositionInputFreeze.ChargeSort(phase.Count, budget);
            foreach (var job in phase.OrderBy(j => j.Id.CandidateId.CampaignId.ToString("N"), StringComparer.Ordinal)
                .ThenBy(j => j.Id.CandidateId.RevisionId.ToString("N"), StringComparer.Ordinal)
                .ThenBy(j => j.Id.BenefitId.ToString("N"), StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                bool residual = !quantities.IsUntouched(job.Candidate.MatchedLineIds, budget);
                if (residual && (rules.ResidualQuantity != CampaignResidualQuantityRule.ExactUnconsumedNativeScope
                    || job.Family == CampaignSelectedMerchandiseFamily.SetPrice
                    || job.Family == CampaignSelectedMerchandiseFamily.Tier
                        && rules.TierConsumption != CampaignTierConsumptionRule.WholeAvailableScopeWithResidualThreshold))
                    return Unknown(CampaignSelectedMerchandiseStageReason.ResidualQuantityUnproved);
                if (!TryCalculateStep(basis, job, remaining, quantities, rules, residual, budget, token,
                    replay?.Ceiling(job.Id, CampaignRewardCostDimension.Merchandise),
                    out var step, out var after, out var reason))
                    return reason == CampaignSelectedMerchandiseStageReason.MissingGateEvidence ? Block(reason) : Unknown(reason);
                steps.Add(step!);
                remaining = after!;
            }
        }
        if (!CampaignSelectedMerchandiseInvariantFence.Matches(candidates, steps, deferred, budget, token))
            return Unknown(CampaignSelectedMerchandiseStageReason.InvariantClaimsUnproved);
        if (!CampaignRewardMath.TrySumMinor(remaining.Values, out var net)
            || !CampaignRewardMath.TrySumMinor(steps.Select(s => s.DiscountMinor), out var totalDiscount)
            || !CampaignRewardMath.TrySubtractMinor(basis.Money.TotalMinor, totalDiscount, out var expectedNet)
            || net != expectedNet) return Unknown(CampaignSelectedMerchandiseStageReason.CalculationUnproved);
        CampaignCompositionInputFreeze.ChargeSort(deferred.Count, budget);
        execution = new(frozenAuthority, candidates, quantities);
        return new(CampaignSelectedMerchandiseStageStatus.Prepared, CampaignSelectedMerchandiseStageReason.MerchandisePrepared,
            new(basis.MerchandiseFingerprint, authority.BaselineFingerprint, policy.Identity,
                Array.AsReadOnly(candidates.Select(c => c.Id).ToArray()), basis.Money.TotalMinor, net, remaining, steps.AsReadOnly(),
                Array.AsReadOnly(deferred.OrderBy(d => d.CandidateId.CampaignId).ThenBy(d => d.CandidateId.RevisionId)
                    .ThenBy(d => d.BenefitId).ToArray())));
    }

    private static bool TryCalculateStep(CampaignSelectedMerchandiseBasis basis, Work job,
        IReadOnlyDictionary<Guid, long> remaining, CampaignSelectedQuantityFence quantities,
        CampaignCompositionRules rules, bool residual,
        ICampaignCompositionWorkBudget budget, CancellationToken token, long? orderCeiling, out CampaignSelectedMerchandiseStep? step,
        out IReadOnlyDictionary<Guid, long>? after, out CampaignSelectedMerchandiseStageReason reason)
    {
        step = null; after = null; reason = CampaignSelectedMerchandiseStageReason.CalculationUnproved;
        CampaignRewardGoodsProposal? cash = null;
        CampaignRewardSetPriceProposal? set = null;
        CampaignRewardEconomicBundleProposal? pack = null;
        CampaignRewardTierProposal? tier = null;
        IReadOnlyList<CampaignRewardGoodsLine> lines;
        IReadOnlyList<string> gates;
        long discount;
        if (!CampaignSelectedMerchandiseCalculator.TryProject(basis, job.Candidate, remaining, budget, token, out var full)
            || full is null) return false;
        var scope = full;
        if (residual)
        {
            if (!CampaignSelectedResidualMerchandise.TryPrepare(full, quantities, budget, token, out var prepared)
                || prepared is null)
            {
                reason = CampaignSelectedMerchandiseStageReason.ResidualQuantityUnproved;
                return false;
            }
            scope = prepared;
        }
        var n = scope.RemainingByLine.Count;
        budget.ChargeProduct(n, 12L * (1 + (int)Math.Ceiling(Math.Log2(n))));
        long post;
        if (job.Family is CampaignSelectedMerchandiseFamily.Percentage or CampaignSelectedMerchandiseFamily.Fixed)
        {
            budget.ChargeProduct(n, job.Benefit.CombinationItems.Count);
            cash = CampaignRewardGoodsPolicy.CalculateSelectedDemand(job.Benefit, scope.Original,
                scope.RemainingByLine.Keys.ToArray(), job.Candidate.SellerPartyId, scope.RemainingByLine, orderCeiling);
            token.ThrowIfCancellationRequested();
            if (cash.Calculation is not { } calc || cash.Status is not (CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward)
                || cash.BenefitId != job.Benefit.BenefitId || calc.Currency != basis.Money.Currency.Code
                || calc.CurrencyScale != basis.Money.Currency.Scale || calc.OriginalEligibleBaseMinor != scope.Original.TotalMinor
                || calc.PreBenefitMinor != scope.TotalRemainingMinor
                || (cash.Status == CampaignRewardGoodsStatus.NoAward) != (calc.DiscountMinor == 0)) return false;
            lines = calc.Lines; gates = cash.ExecutionGates; discount = calc.DiscountMinor; post = calc.PostBenefitMinor;
        }
        else
        {
            if (job.Family == CampaignSelectedMerchandiseFamily.SetPrice
                && CampaignRewardEconomicBundlePolicy.Supports(job.Benefit))
            {
                var proof = job.EconomicBundleProof;
                if (proof is null || proof.Components is null || proof.FullPaidOfferDemand is null) return false;
                // Include owner proof cardinality and component/group work in the same request budget.
                CampaignCompositionInputFreeze.ChargeSort(proof.Components.Count, budget);
                budget.ChargeWork(proof.FullPaidOfferDemand.Count);
                budget.ChargePayload(96L * proof.Components.Count + 48L * proof.FullPaidOfferDemand.Count);
                budget.ChargeProduct(n, 1L + proof.Components.Count);
                token.ThrowIfCancellationRequested();
                if (!HasObservedPaidDemand(basis, proof, budget, token)) return false;
                pack = CampaignRewardEconomicBundlePolicy.CalculateSelected(job.Benefit, scope.Original,
                    scope.RemainingByLine.Keys.ToArray(), job.Candidate.SellerPartyId, basis.Scope.Market,
                    basis.Money.Currency.Code!, proof, scope.RemainingByLine);
                token.ThrowIfCancellationRequested();
                if (pack.Calculation is not { } calc || pack.Status is not (CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward)
                    || pack.BenefitId != job.Benefit.BenefitId || calc.Currency != basis.Money.Currency.Code
                    || calc.CurrencyScale != basis.Money.Currency.Scale || calc.EligibleBaseMinor != scope.TotalRemainingMinor
                    || (pack.Status == CampaignRewardGoodsStatus.NoAward) != (calc.DiscountMinor == 0)) return false;
                lines = calc.Lines; gates = pack.ExecutionGates; discount = calc.DiscountMinor; post = calc.PostBenefitMinor;
            }
            else if (job.Family == CampaignSelectedMerchandiseFamily.SetPrice)
            {
                CampaignCompositionInputFreeze.ChargeSort(job.Benefit.SetPriceTargets.Count, budget);
                CampaignCompositionInputFreeze.ChargeSort(job.SetPriceProof?.Offers.Count ?? 0, budget);
                CampaignCompositionInputFreeze.ChargeSort(job.SetPriceProof?.Bundles.Count ?? 0, budget);
                set = CampaignRewardSetPriceScopedPolicy.CalculateSelected(job.Benefit, scope.Original,
                    scope.RemainingByLine.Keys.ToArray(), job.Candidate.SellerPartyId, basis.Scope.Market,
                    basis.Money.Currency.Code!, job.SetPriceProof, scope.RemainingByLine);
                if (set.Calculation is not { } calc || set.Status is not (CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward)
                    || set.BenefitId != job.Benefit.BenefitId || calc.Currency != basis.Money.Currency.Code
                    || calc.CurrencyScale != basis.Money.Currency.Scale || calc.EligibleBaseMinor != scope.TotalRemainingMinor
                    || (set.Status == CampaignRewardGoodsStatus.NoAward) != (calc.DiscountMinor == 0)) return false;
                lines = calc.Lines; gates = set.ExecutionGates; discount = calc.DiscountMinor; post = calc.PostBenefitMinor;
            }
            else
            {
                long components = 0;
                foreach (var t in job.Benefit.Tiers)
                {
                    token.ThrowIfCancellationRequested();
                    budget.ChargeWork(1L + t.Components.Count + t.Gifts.Count + t.Caps.Count);
                    components += t.Components.Count;
                }
                var allocationFactor = 1 + (long)Math.Ceiling(Math.Log2(n));
                if (components > long.MaxValue / allocationFactor) throw new CampaignCompositionBudgetExceededException();
                budget.ChargeProduct(n, components * allocationFactor);
                tier = CampaignRewardTierScopedPolicy.CalculateSelected(job.Benefit, scope.Original,
                    scope.RemainingByLine.Keys.ToArray(), job.Candidate.SellerPartyId, scope.RemainingByLine, orderCeiling);
                if (tier.Calculation is not { } calc || tier.Status is not (CampaignRewardGoodsStatus.Calculated or CampaignRewardGoodsStatus.NoAward)
                    || tier.BenefitId != job.Benefit.BenefitId || calc.Currency != basis.Money.Currency.Code
                    || calc.CurrencyScale != basis.Money.Currency.Scale || calc.Tier.EligibleBaseMinor != scope.TotalRemainingMinor) return false;
                discount = calc.Tier.ProposedMoneyMinor;
                // S13 line shares alone do not prove physical consumption. Only an explicit
                // approved whole-available-scope rule can bind a monetary tier to its actual
                // quantity. Weighted-average cumulative quantity still needs its own allocation approval.
                bool giftIntent = calc.Tier.ReachedTiers.Any(t => t.GiftIntents.Any(g => g.ProposedQuantity > 0));
                if (discount > 0 && rules.TierConsumption != CampaignTierConsumptionRule.WholeAvailableScopeWithResidualThreshold
                    || calc.Tier.RequiresQuantityAllocationPolicy && (discount > 0 || giftIntent))
                {
                    reason = CampaignSelectedMerchandiseStageReason.QuantityUnproved;
                    return false;
                }
                lines = Array.AsReadOnly(calc.Lines.Select(l => new CampaignRewardGoodsLine(l.LineId, l.SellerId,
                    l.PriceId, l.OfferId, l.ProductId, l.Bundle, l.QuantityPrecision, l.MatchedQuantityScaled,
                    discount > 0 ? l.MatchedQuantityScaled : 0,
                    l.BasisMinor, l.BasisMinor, l.DiscountMinor, l.PostBenefitMinor)).ToArray());
                gates = tier.ExecutionGates; post = calc.PostBenefitMinor;
            }
        }
        if (residual)
        {
            if (!CampaignSelectedResidualMerchandise.TryRestore(full, scope, lines, discount, post,
                budget, token, out var restored, out var fullPost)) return false;
            lines = restored; post = fullPost;
        }
        if (!CampaignSelectedMerchandiseMoneyFence.TryApply(full, remaining, lines, discount, post,
            budget, token, out after, out _)) return false;
        budget.ChargeWork(gates.Count);
        if (!gates.All(job.VerifiedGates.Contains))
        {
            reason = CampaignSelectedMerchandiseStageReason.MissingGateEvidence;
            return false;
        }
        if (!quantities.TryRecord(lines, discount, residual, budget, token, out var slices))
        {
            reason = CampaignSelectedMerchandiseStageReason.QuantityUnproved;
            return false;
        }
        // Retain the exact arithmetic scope at the tier's position in the ordered chain.
        // Later gifts must use reached intents from this scope, never the independent S13 tier
        // or the scope after later merchandise phases.
        step = new(job.Id, job.Family, discount, lines, slices, cash, set, tier, pack,
            tier is not null && CampaignRewardGiftPolicy.Supports(job.Benefit) ? scope : null, scope);
        return true;
    }

    // The proof reader owns complete cart demand (including paid bundle components).
    // Independently reject a proof that cannot even cover all directly paid component
    // Offers on this frozen partition, not merely the candidate's matched subset.
    private static bool HasObservedPaidDemand(CampaignSelectedMerchandiseBasis basis,
        CampaignRewardEconomicBundleProof proof, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var observed = new Dictionary<Guid, decimal>();
        foreach (var component in proof.Components)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (component is null || !observed.TryAdd(component.OfferId, 0)) return false;
        }
        if (proof.FullPaidOfferDemand is not { } demand || observed.Count != demand.Count) return false;
        foreach (var group in basis.Money.Groups)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (group.Key.Bundle is not null || group.Key.OfferId is not Guid offer
                || !observed.TryGetValue(offer, out var quantity)) continue;
            if (!CampaignRewardMath.TryQuantityFactor(group.Key.QuantityPrecision, out var factor)) return false;
            try { observed[offer] = quantity + (decimal)group.ScaledQuantity / factor; }
            catch (OverflowException) { return false; }
        }
        budget.ChargeWork(observed.Count);
        return observed.All(x => demand.TryGetValue(x.Key, out var total) && total >= x.Value);
    }

    private static CampaignSelectedMerchandiseStageResult Unknown(CampaignSelectedMerchandiseStageReason reason) =>
        new(CampaignSelectedMerchandiseStageStatus.IncompleteFacts, reason);

    private static CampaignSelectedMerchandiseStageResult Block(CampaignSelectedMerchandiseStageReason reason) =>
        new(CampaignSelectedMerchandiseStageStatus.PolicyBlocked, reason);
}
