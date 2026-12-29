using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Request-local cap ceilings from exactly one freshly calculated first pass.
/// Never accepts a caller preview, terms override or a second round of redistribution.</summary>
internal sealed class CampaignSelectedOrderCapReplay
{
    internal sealed record Plan(CampaignSelectedOrderCapEvaluation Evaluation, bool UniquePhaseOrder,
        IReadOnlyDictionary<Guid, CampaignRewardOrderCapAllowance> Allowances, IReadOnlySet<Guid> Divisible,
        IReadOnlyDictionary<Guid, CampaignSelectedMerchandiseStep> ProtectedGoods,
        IReadOnlyDictionary<Guid, CampaignSelectedShippingStep> ProtectedShipping);

    private readonly Dictionary<CampaignCompositionCandidateId, Plan> plans = new();
    private string? protectedFingerprint;
    internal bool IsReplaying { get; private set; }
    internal bool NeedsReplay { get; private set; }

    internal bool Record(CampaignCompositionCandidateId id, CampaignSelectedOrderCapEvaluation evaluation,
        bool unique, IReadOnlySet<Guid> divisible, IEnumerable<CampaignSelectedMerchandiseStep> merchandise,
        IEnumerable<CampaignSelectedShippingStep> shipping, ICampaignCompositionWorkBudget budget)
    {
        if (IsReplaying) return false;
        budget.ChargeWork(evaluation.Allowances.Count);
        budget.ChargePayload(80L * evaluation.Allowances.Count);
        var allowances = evaluation.Allowances.ToDictionary(a => a.BenefitId);
        var goods = merchandise.Where(s => allowances.ContainsKey(s.Id.BenefitId) && !divisible.Contains(s.Id.BenefitId))
            .ToDictionary(s => s.Id.BenefitId);
        var ships = shipping.Where(s => allowances.ContainsKey(s.Id.BenefitId) && !divisible.Contains(s.Id.BenefitId))
            .ToDictionary(s => s.Id.BenefitId);
        NeedsReplay |= evaluation.Allowances.Any(a => a.Dimension != CampaignRewardCostDimension.DeferredCredit
            && a.CeilingMinor < a.RequestedMinor);
        return plans.TryAdd(id, new(evaluation, unique, allowances, divisible, goods, ships));
    }

    internal bool Begin(int expectedCandidates)
    {
        if (IsReplaying || !NeedsReplay || protectedFingerprint is null || plans.Count != expectedCandidates
            || plans.Values.Any(p => p.Evaluation.OrderCapMinor.HasValue && !p.UniquePhaseOrder)) return false;
        IsReplaying = true;
        return true;
    }

    internal bool FenceProtected(CampaignSelectedShippingPhasePreview preview, CampaignSelectedMerchandiseExecution execution,
        IReadOnlyList<CampaignSelectedGiftOwnerEvidence> evidence, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!NeedsReplay) return false;
        try
        {
            var fingerprint = CampaignSelectedCommitmentWriter.ProtectedReplay(preview, execution, evidence,
                id => !plans.TryGetValue(id.CandidateId, out var p) || !p.Divisible.Contains(id.BenefitId), budget, token);
            if (IsReplaying) return protectedFingerprint == fingerprint;
            if (protectedFingerprint is not null) return false;
            protectedFingerprint = fingerprint;
            return true;
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        {
            token.ThrowIfCancellationRequested();
            return false;
        }
    }

    internal Plan? For(CampaignCompositionCandidateId id) => IsReplaying ? plans.GetValueOrDefault(id) : null;

    internal long? Ceiling(CampaignSelectedBenefitId id, CampaignRewardCostDimension dimension)
    {
        var plan = For(id.CandidateId);
        return plan is not null && plan.Evaluation.OrderCapMinor.HasValue && plan.Divisible.Contains(id.BenefitId)
            && plan.Allowances.TryGetValue(id.BenefitId, out var a) && a.Dimension == dimension ? a.CeilingMinor : null;
    }

    internal static bool ProtectedMatches(Plan plan, IEnumerable<CampaignSelectedMerchandiseStep> goods,
        IEnumerable<CampaignSelectedShippingStep> shipping, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        foreach (var g in goods)
        {
            token.ThrowIfCancellationRequested();
            if (!plan.ProtectedGoods.TryGetValue(g.Id.BenefitId, out var before)) continue;
            budget.ChargeWork((long)g.QuantitySlices.Count + g.Lines.Count);
            // Preserve actual native applications and line attribution, not merely total money.
            if (g.DiscountMinor != before.DiscountMinor || !g.QuantitySlices.SequenceEqual(before.QuantitySlices)
                || !g.Lines.Select(l => (l.LineId, l.PriceId, l.ConsumedQuantityScaled, l.DiscountMinor))
                    .SequenceEqual(before.Lines.Select(l => (l.LineId, l.PriceId, l.ConsumedQuantityScaled, l.DiscountMinor)))) return false;
        }
        foreach (var s in shipping)
        {
            token.ThrowIfCancellationRequested();
            if (!plan.ProtectedShipping.TryGetValue(s.Id.BenefitId, out var before)) continue;
            var current = s.Proposal.Calculation!.Groups;
            var prior = before.Proposal.Calculation!.Groups;
            budget.ChargeWork((long)current.Count + prior.Count);
            if (!s.ShipmentSlices.SequenceEqual(before.ShipmentSlices) || current.Count != prior.Count) return false;
            for (int i = 0; i < current.Count; i++)
            {
                budget.ChargeWork(current[i].PaidLineIds.Count);
                if (current[i].Charge != prior[i].Charge || current[i].DiscountMinor != prior[i].DiscountMinor
                    || !current[i].PaidLineIds.SequenceEqual(prior[i].PaidLineIds)) return false;
            }
        }
        return true;
    }
}
