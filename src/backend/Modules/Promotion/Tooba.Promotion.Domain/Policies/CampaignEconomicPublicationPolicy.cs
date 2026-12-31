using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure economic admission seal. Real owner verifiers must produce evidence separately;
/// this validates exact scope, frozen material, definition and every applicable gate, never authorizes from a hash.</summary>
public static class CampaignEconomicPublicationPolicy
{
    /// <summary>Validate approval facts and issue the exact economic publication seal.</summary>
    public static CampaignEconomicPublicationSeal? Seal(CampaignEconomicPublicationApproval? approval,
        CampaignRewardSnapshotTerms terms, string payloadHash, IReadOnlyList<string> requiredGates,
        DateTimeOffset now, DateTimeOffset? campaignUntil, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (approval is not { Scope: { IsValid: true }, Policy: not null, Gates: { AllSatisfied: true }, Definition: not null }
            || terms is null || terms.Document is null
            || terms.HasCoupon != (terms.Document.Limits?.ClaimPolicy == "code")
            || approval.CampaignId != terms.CampaignId || approval.RevisionId != terms.RevisionId
            || approval.TermsFingerprint != terms.TermsFingerprint || approval.PayloadHash != payloadHash
            || !CampaignCanonicalWriter.IsFingerprint(payloadHash) || approval.ActorId == Guid.Empty
            || approval.ExpectedCommercialRevision <= 0 || approval.ResultingCommercialRevision < approval.ExpectedCommercialRevision
            || approval.ResultingCommercialRevision - approval.ExpectedCommercialRevision > 1 || approval.ExpectedGeneration <= 0
            || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(approval.Policy.Rules)
            || !approval.Policy.IsCurrent(approval.CurrentApprovedPolicy, approval.Scope, now)
            || string.IsNullOrWhiteSpace(approval.AdmissionReference) || approval.ValidFrom > now || approval.ValidUntil <= now
            || approval.ValidFrom.UtcTicks % 10 != 0 || approval.ValidUntil.UtcTicks % 10 != 0 || now.UtcTicks % 10 != 0
            || approval.DefinitionVersion <= 0 || string.IsNullOrWhiteSpace(approval.DefinitionProofReference)
            || !CampaignCapacityWindowPolicy.ValidDefinition(approval.Definition)
            || approval.Definition.CampaignId != terms.CampaignId || approval.Definition.Currency != terms.Document.Currency
            || approval.Definition.CurrencyScale != terms.CurrencyScale
            || !CampaignRewardLimitPolicy.TryRead(terms.Document.Limits, out var limits) || limits is null
            || approval.Definition.CustomerPeriod != (limits.MaxUsesPerCustomer.HasValue ? limits.PerCustomerPeriod : null)
            || requiredGates is null) return null;

        string scopeHash = ScopeHash(approval.Scope, budget, token);
        var definitionHash = DefinitionHash(approval.Definition, budget, token);
        using var w = new CampaignCanonicalWriter("tooba.promotion.economic-publication", budget, token);
        w.Text(scopeHash); w.Id(approval.CampaignId); w.Id(approval.RevisionId); w.Number(approval.ResultingCommercialRevision);
        w.Id(approval.ActorId); w.Text(approval.TermsFingerprint); w.Text(payloadHash);
        CampaignPlanFingerprint.WritePolicy(w, approval.Policy.Identity);
        w.Text(definitionHash); w.Number(approval.DefinitionVersion); w.Text(approval.DefinitionProofReference);
        w.Text(approval.NoPreviousObligationsProofReference); w.Text(approval.AdmissionReference);
        w.Time(approval.ValidFrom); w.Time(approval.ValidUntil);
        var until = approval.ValidUntil < approval.Policy.EffectiveTo ? approval.ValidUntil : approval.Policy.EffectiveTo;
        if (campaignUntil is { } end && end < until) until = end;
        var gates = new HashSet<string>(CampaignExecutionGateCatalog.AlwaysRequired, StringComparer.Ordinal);
        budget.ChargeWork(requiredGates.Count);
        foreach (var id in requiredGates)
        {
            token.ThrowIfCancellationRequested();
            if (id is null || !CampaignExecutionGateCatalog.IsKnown(id)) return null;
            budget.ChargePayload(4L * id.Length); gates.Add(id);
        }
        if (terms.HasCoupon)
        {
            gates.Add("GATE-COUPON-CODE-POLICY");
            gates.Add("GATE-COUPON-ORDERING-EXCLUSIVITY");
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var gate in w.SortedUnique(approval.Gates.Decisions, x => x.GateId, StringComparer.Ordinal))
        {
            if (gate is null || !CampaignExecutionGateCatalog.IsKnown(gate.GateId) || !seen.Add(gate.GateId)
                || gate.CampaignId != approval.CampaignId || gate.RevisionId != approval.RevisionId
                || gate.CommercialRevision != approval.ResultingCommercialRevision || gate.Scope != approval.Scope
                || gate.Policy != approval.CurrentApprovedPolicy || gate.Status != CampaignGateStatus.SatisfiedByApprovedEvidence
                || gate.Reason != CampaignGateReason.Verified || string.IsNullOrWhiteSpace(gate.ProofReference)
                || gate.EffectiveFrom is not DateTimeOffset from || gate.EffectiveTo is not DateTimeOffset to
                || from < approval.Policy.EffectiveFrom || from > now || to <= now || to > approval.Policy.EffectiveTo
                || from.UtcTicks % 10 != 0 || to.UtcTicks % 10 != 0) return null;
            if (to < until) until = to;
            w.Text(gate.GateId); w.Text(gate.ProofReference); w.Time(from); w.Time(to);
        }
        if (!gates.IsSubsetOf(seen) || until <= now) return null;
        w.Time(until);
        return new(scopeHash, definitionHash, w.Complete(), until);
    }

    /// <summary>Hash the canonical economic scope.</summary>
    public static string ScopeHash(CampaignPolicyScope scope, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        using var writer = new CampaignCanonicalWriter("tooba.promotion.economic-scope", budget, token);
        writer.Scope(scope);
        return writer.Complete();
    }

    /// <summary>Hash the canonical capacity definition.</summary>
    public static string DefinitionHash(CampaignCapacityDefinition definition, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (!CampaignCapacityWindowPolicy.ValidDefinition(definition)) CampaignCanonicalWriter.Invalid();
        using var w = new CampaignCanonicalWriter("tooba.promotion.capacity-definition.v1", budget, token);
        w.Id(definition.CampaignId); w.Text(definition.Currency); w.Number(definition.CurrencyScale);
        w.Text(definition.CustomerPeriod); w.Number((int)definition.Calendar); w.Text(definition.ZoneId);
        w.Text(definition.ZoneRulesVersion); w.Number((int?)definition.WeekStartsOn); w.Time(definition.CampaignStart);
        return w.Complete();
    }
}
