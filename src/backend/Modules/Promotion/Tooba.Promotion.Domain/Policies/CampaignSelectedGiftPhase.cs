using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Run merchandise and gifts in one invocation. No caller-provided preview,
/// independent S13 award, or synthetic quantity/entitlement claim is accepted.</summary>
internal static class CampaignSelectedGiftPhase
{
    private sealed record Work(CampaignSelectedMerchandiseCampaign Source, BenefitInput Benefit,
        CampaignSelectedGiftOwnerEvidence Evidence, CampaignSelectedMerchandiseStep? Tier)
    {
        internal CampaignSelectedBenefitId Id => new(Source.Candidate.Id, Benefit.BenefitId);
        internal bool ReusesTier => Tier is { DiscountMinor: > 0 };
    }

    internal static CampaignSelectedGiftPhaseResult Calculate(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? evidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
        => CalculateForShippingPhase(basis, authority, selected, policy, evidence, budget, token, out _);

    // The next phase must use the actual invocation-local ledger and frozen authority; never restore them from a preview.
    internal static CampaignSelectedGiftPhaseResult CalculateForShippingPhase(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? evidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignSelectedMerchandiseExecution? completed, CampaignSelectedOrderCapReplay? replay = null, CampaignSelectedSearchPreparation? prepared = null)
    {
        completed = null;
        token.ThrowIfCancellationRequested();
        try
        {
            var merchandise = CampaignSelectedPlanCalculator.CalculateForGiftPhase(basis, authority, selected,
                policy, budget, token, out var execution, replay, prepared);
            if (merchandise.Preview is not { } preview || execution is null)
                return new(merchandise.Status switch
                {
                    CampaignSelectedMerchandiseStageStatus.ResourceLimit => CampaignSelectedGiftPhaseStatus.ResourceLimit,
                    CampaignSelectedMerchandiseStageStatus.PolicyBlocked => CampaignSelectedGiftPhaseStatus.PolicyBlocked,
                    _ => CampaignSelectedGiftPhaseStatus.IncompleteFacts
                }, CampaignSelectedGiftPhaseReason.MerchandiseBlocked, MerchandiseReason: merchandise.Reason);
            var result = CalculateCore(basis!, selected!, policy!, evidence, preview, execution, budget, token);
            if (result.Status == CampaignSelectedGiftPhaseStatus.Prepared && result.Preview is not null) completed = execution;
            return result;
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return Fail(CampaignSelectedGiftPhaseReason.ResourceExhausted, CampaignSelectedGiftPhaseStatus.ResourceLimit);
        }
    }

    private static CampaignSelectedGiftPhaseResult CalculateCore(CampaignSelectedMerchandiseBasis basis,
        IReadOnlyList<CampaignSelectedMerchandiseCampaign> selected, CampaignCompositionPolicySnapshot policy,
        IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? evidence, CampaignSelectedMerchandisePreview merchandise,
        CampaignSelectedMerchandiseExecution execution, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var authority = execution.Authority;
        var quantities = execution.Quantities;
        if (evidence is null) return Fail(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence);
        budget.ChargeWork((long)selected.Count + evidence.Count + merchandise.Steps.Count + merchandise.DeferredBenefits.Count);
        var sources = selected.ToDictionary(s => s.Candidate.Id);
        var proofs = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedGiftOwnerEvidence>();
        foreach (var e in evidence)
        {
            token.ThrowIfCancellationRequested();
            if (e?.Id is null || !proofs.TryAdd(e.Id, e)) return Fail(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence);
        }
        var pending = merchandise.DeferredBenefits.ToHashSet();
        var tiers = merchandise.Steps.Where(s => s.Family == CampaignSelectedMerchandiseFamily.Tier).ToDictionary(s => s.Id);
        var resources = execution.Quantities.ResourceIndex;
        var work = new List<Work>();
        var bindings = new Dictionary<CampaignSelectedBenefitId, IEnumerable<CampaignSelectedGiftGrantBinding>>();
        var phaseLines = new HashSet<Guid>();
        foreach (var candidate in execution.Candidates)
        {
            token.ThrowIfCancellationRequested();
            var source = sources[candidate.Id] with { Candidate = candidate };
            budget.ChargeWork(source.Terms.Document.Benefits.Count);
            var benefits = source.Terms.Document.Benefits.Where(IsGift).ToArray();
            if (benefits.Length == 0) continue;
            if (!proofs.Remove(candidate.Id, out var proof) || !Matches(source, authority, policy, proof))
                return Fail(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence);
            budget.ChargeWork((long)proof.Choices.Count + proof.GrantBindings.Count + benefits.Length);
            var choiceIds = benefits.Where(CampaignRewardGiftPolicy.SupportsChoice).Select(b => b.BenefitId).ToHashSet();
            if (proof.Choices.Any(pair => !choiceIds.Contains(pair.Key) || pair.Value is null))
                return Fail(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence);
            if (!CampaignSelectedGiftGrantFence.TryPrepare(source, proof, resources, budget, token, out var byBenefit))
                return Fail(CampaignSelectedGiftPhaseReason.GrantResourceUnproved);
            foreach (var b in benefits)
            {
                token.ThrowIfCancellationRequested();
                var id = new CampaignSelectedBenefitId(candidate.Id, b.BenefitId);
                if (!pending.Remove(id)) return Fail(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence);
                var tier = tiers.GetValueOrDefault(id);
                if ((b.Form == CampaignContractRules.Tiered) != (tier is not null))
                    return Fail(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence);
                var job = new Work(source, b, proof, tier);
                // Monetary tier gifts reuse an already fixed read scope and application.
                // New applications have no approved intra-gift priority: disjointness
                // must be proved even if an individual gift might turn out to be no-award.
                if (!job.ReusesTier)
                {
                    budget.ChargeWork(candidate.MatchedLineIds.Count);
                    budget.ChargePayload(16L * candidate.MatchedLineIds.Count);
                    foreach (var line in candidate.MatchedLineIds)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!phaseLines.Add(line)) return Fail(CampaignSelectedGiftPhaseReason.SameGiftOrderUnproved,
                            CampaignSelectedGiftPhaseStatus.PolicyBlocked);
                    }
                }
                budget.ChargePayload(96);
                work.Add(job);
                bindings.Add(id, byBenefit[b.BenefitId]);
            }
        }
        if (proofs.Count != 0) return Fail(CampaignSelectedGiftPhaseReason.UnprovedGiftEvidence);

        CampaignCompositionInputFreeze.ChargeSort(work.Count, budget);
        var results = new List<CampaignSelectedGiftStep>();
        var spentGrants = new HashSet<CampaignCompositionResourceKey>();
        foreach (var job in work.OrderBy(j => j.Id.CandidateId.CampaignId).ThenBy(j => j.Id.CandidateId.RevisionId)
            .ThenBy(j => j.Id.BenefitId))
        {
            token.ThrowIfCancellationRequested();
            var candidate = job.Source.Candidate;
            if (job.Evidence.Facts.UnresolvedGates is not { Count: 0 })
                return Fail(CampaignSelectedGiftPhaseReason.MissingGateEvidence, CampaignSelectedGiftPhaseStatus.PolicyBlocked);
            CampaignSelectedMerchandiseScope? scope = job.Tier?.TierGiftArithmeticScope;
            bool residual = false;
            if (job.Tier is null && !TryAvailable(basis, candidate, merchandise, quantities, policy.Rules,
                budget, token, out scope, out residual))
                return Fail(CampaignSelectedGiftPhaseReason.ResidualQuantityUnproved);
            if (scope is null) return Fail(CampaignSelectedGiftPhaseReason.GiftCalculationUnproved);
            var result = CampaignSelectedGiftCalculator.Calculate(basis, job.Source, job.Benefit.BenefitId, scope,
                job.Evidence.Facts, job.Evidence.Choices.GetValueOrDefault(job.Benefit.BenefitId), job.Tier,
                job.Evidence.SalesChannel, budget, token);
            if (result.Status == CampaignSelectedGiftStatus.ChoiceRequired)
                return Fail(CampaignSelectedGiftPhaseReason.ChoiceRequired, CampaignSelectedGiftPhaseStatus.ChoiceRequired);
            if (result.Recalculation is not { } award || award.ReusesMonetaryTierApplication != job.ReusesTier)
                return Fail(CampaignSelectedGiftPhaseReason.GiftCalculationUnproved);
            budget.ChargeWork((long)candidate.Gates!.Decisions.Count + award.RequiredGates.Count);
            var gates = candidate.Gates.Decisions.Select(d => d.GateId).ToHashSet(StringComparer.Ordinal);
            if (award.RequiredGates.Any(g => !gates.Contains(g)))
                return Fail(CampaignSelectedGiftPhaseReason.MissingGateEvidence, CampaignSelectedGiftPhaseStatus.PolicyBlocked);

            IReadOnlyList<CampaignSelectedQuantitySlice> paid = [];
            if (award.Calculation.Rows.Count > 0 && !job.ReusesTier)
            {
                if (policy.Rules.GiftConsumption != CampaignGiftConsumptionRule.WholeAvailableScope)
                    return Fail(CampaignSelectedGiftPhaseReason.GiftConsumptionUnproved, CampaignSelectedGiftPhaseStatus.PolicyBlocked);
                // A gift-only tier may have been evaluated before another tier consumed
                // the line. Never reselect it or silently consume a different scope.
                if (job.Tier is not null && (!TryAvailable(basis, candidate, merchandise, quantities, policy.Rules,
                    budget, token, out var available, out residual) || !SameScope(scope, available!, budget, token)))
                    return Fail(CampaignSelectedGiftPhaseReason.ResidualQuantityUnproved);
                if (!quantities.TryRecordGift(scope, award.Calculation, residual, budget, token, out paid))
                    return Fail(CampaignSelectedGiftPhaseReason.GiftConsumptionUnproved);
            }
            if (!CampaignSelectedGiftGrantFence.TryAllocate(award, bindings[job.Id], spentGrants, budget, token, out var grants))
                return Fail(CampaignSelectedGiftPhaseReason.GrantResourceUnproved);
            results.Add(new(award, paid, grants));
        }
        if (!CampaignSelectedGiftDemandPolicy.TryAggregate(basis, results.Select(s => s.Recalculation).ToArray(),
            budget, token, out var aggregate))
            return Fail(CampaignSelectedGiftPhaseReason.GiftDemandUnproved);
        var deferred = merchandise.DeferredBenefits.Where(pending.Contains).ToArray();
        if (!CampaignSelectedMerchandiseInvariantFence.Matches(execution.Candidates, merchandise.Steps, deferred,
            budget, token, results))
            return Fail(CampaignSelectedGiftPhaseReason.InvariantClaimsUnproved);
        return new(CampaignSelectedGiftPhaseStatus.Prepared, CampaignSelectedGiftPhaseReason.Prepared,
            new(merchandise, results.AsReadOnly(), aggregate!, Array.AsReadOnly(deferred)));
    }

    private static bool IsGift(BenefitInput b) => CampaignRewardGiftPolicy.Supports(b) || CampaignRewardGiftPolicy.SupportsChoice(b);

    private static bool Matches(CampaignSelectedMerchandiseCampaign source, CampaignCompositionAuthorityFacts authority,
        CampaignCompositionPolicySnapshot policy, CampaignSelectedGiftOwnerEvidence proof) =>
        proof.Id == source.Candidate.Id && proof.CommercialRevision == source.Candidate.CommercialRevision
        && proof.TermsFingerprint == source.Candidate.TermsFingerprint
        && CampaignCanonicalWriter.IsFingerprint(source.PayloadHash) && proof.PayloadHash == source.PayloadHash
        && proof.Scope == authority.Scope && proof.CartId == authority.CartId && proof.CartVersion == authority.CartVersion
        && proof.EvaluatedAt == authority.EvaluatedAt && proof.Currency == authority.Currency
        && proof.BaselineFingerprint == authority.BaselineFingerprint && proof.Policy == policy.Identity
        && authority.SalesChannel is > 0 && proof.SalesChannel == authority.SalesChannel
        && proof.Facts is not null && proof.Choices is not null && proof.GrantBindingsComplete && proof.GrantBindings is not null;

    private static bool TryAvailable(CampaignSelectedMerchandiseBasis basis, CampaignCompositionCandidate candidate,
        CampaignSelectedMerchandisePreview merchandise, CampaignSelectedQuantityFence quantities, CampaignCompositionRules rules,
        ICampaignCompositionWorkBudget budget, CancellationToken token, out CampaignSelectedMerchandiseScope? scope,
        out bool residual)
    {
        residual = !quantities.IsUntouched(candidate.MatchedLineIds, budget);
        scope = null;
        if (!CampaignSelectedMerchandiseCalculator.TryProject(basis, candidate, merchandise.RemainingByLine, budget,
            token, out var full) || full is null) return false;
        if (!residual) { scope = full; return true; }
        return rules.ResidualQuantity == CampaignResidualQuantityRule.ExactUnconsumedNativeScope
            && CampaignSelectedResidualMerchandise.TryPrepare(full, quantities, budget, token, out scope);
    }

    private static bool SameScope(CampaignSelectedMerchandiseScope expected, CampaignSelectedMerchandiseScope actual,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (expected.CandidateId != actual.CandidateId || expected.MerchandiseFingerprint != actual.MerchandiseFingerprint
            || expected.Original.Currency != actual.Original.Currency || expected.TotalRemainingMinor != actual.TotalRemainingMinor
            || expected.RemainingByLine.Count != actual.RemainingByLine.Count) return false;
        budget.ChargeWork((long)expected.Original.Groups.Count + actual.Original.Groups.Count + expected.RemainingByLine.Count);
        var lines = new Dictionary<Guid, (CampaignRewardPaidGroupKey, CampaignRewardPaidMoneyLine)>();
        foreach (var g in expected.Original.Groups)
            foreach (var l in g.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1); budget.ChargePayload(48);
                if (!lines.TryAdd(l.LineId, (g.Key, l))) return false;
            }
        foreach (var g in actual.Original.Groups)
            foreach (var l in g.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1);
                if (!lines.Remove(l.LineId, out var prior) || prior != (g.Key, l)
                    || !expected.RemainingByLine.TryGetValue(l.LineId, out var amount)
                    || !actual.RemainingByLine.TryGetValue(l.LineId, out var other) || amount != other) return false;
            }
        return lines.Count == 0;
    }

    private static CampaignSelectedGiftPhaseResult Fail(CampaignSelectedGiftPhaseReason reason,
        CampaignSelectedGiftPhaseStatus status = CampaignSelectedGiftPhaseStatus.IncompleteFacts) => new(status, reason);
}
