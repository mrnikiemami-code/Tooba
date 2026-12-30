using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>A dedicated server-side verifier is bound to exactly one known gate.
/// Production has no such approved implementations yet; fixtures live in tests only.</summary>
public interface ICampaignExecutionGateVerifier
{
    /// <summary>شناسه گیت تحت مالکیت تأییدکننده.</summary>
    string GateId { get; }
    /// <summary>مدرک دقیق همان گیت را بررسی می‌کند.</summary>
    CampaignGateEvidence? Verify(CampaignGateContext context, CampaignCompositionPolicySnapshot policy, CancellationToken token);
}

/// <summary>Fail-closed gate evaluation for one exact verified revision. Input gate IDs come from the
/// complete S13 preparation and the future S14 composition input reader, never checkout transport.
/// Absence of a verifier, stale policy, ambiguous registration or unknown ID cannot grant a gate.</summary>
public static class CampaignExecutionGatePolicy
{
    /// <summary>گیت‌های لازم را با مدرک و سیاست معتبر ارزیابی می‌کند.</summary>
    public static CampaignGateReport Evaluate(CampaignGateContext context,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<string> requiredGates,
        IReadOnlyList<ICampaignExecutionGateVerifier> verifiers, ICampaignCompositionWorkBudget budget,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requiredGates);
        ArgumentNullException.ThrowIfNull(verifiers);
        var gateCount = (long)requiredGates.Count + CampaignExecutionGateCatalog.AlwaysRequired.Count;
        budget.ChargeProduct(gateCount, 2L * (1 + (long)Math.Ceiling(Math.Log2(gateCount))));
        budget.ChargeWork(verifiers.Count);
        var ids = new SortedSet<string>(CampaignExecutionGateCatalog.AlwaysRequired, StringComparer.Ordinal);
        foreach (var id in requiredGates)
        {
            token.ThrowIfCancellationRequested();
            // Preserve an unknown identifier in the report. Empty is malformed, not absent.
            if (id is not null) budget.ChargePayload(checked(4L * id.Length));
            ids.Add(id ?? "");
        }
        var byGate = new Dictionary<string, List<ICampaignExecutionGateVerifier>>(StringComparer.Ordinal);
        foreach (var verifier in verifiers)
        {
            token.ThrowIfCancellationRequested();
            if (verifier is null || string.IsNullOrWhiteSpace(verifier.GateId)) continue;
            if (!byGate.TryGetValue(verifier.GateId, out var matches))
                byGate.Add(verifier.GateId, matches = []);
            matches.Add(verifier);
        }
        var decisions = new List<CampaignGateDecision>(ids.Count);
        var valid = context.Scope is { IsValid: true } && context.CampaignId != Guid.Empty
            && context.RevisionId != Guid.Empty && context.CommercialRevision > 0;
        var current = valid && policy?.IsCurrent(context.CurrentApprovedPolicy, context.Scope, context.At) == true;

        foreach (var id in ids)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            CampaignGateDecision Block(CampaignGateReason reason) =>
                new(id, CampaignGateStatus.Blocked, reason, context.CampaignId, context.RevisionId,
                    context.CommercialRevision, context.Scope, policy?.Identity, null, null, null);
            if (!CampaignExecutionGateCatalog.IsKnown(id))
                decisions.Add(Block(CampaignGateReason.UnknownGate));
            else if (!valid)
                decisions.Add(Block(CampaignGateReason.InvalidContext));
            else if (!current)
                decisions.Add(Block(CampaignGateReason.MissingOrStalePolicy));
            else if (!byGate.TryGetValue(id, out var matches))
                decisions.Add(Block(CampaignGateReason.MissingVerifier));
            else if (matches.Count != 1)
                decisions.Add(Block(CampaignGateReason.AmbiguousVerifier));
            else
            {
                var evidence = matches[0].Verify(context, policy!, token);
                token.ThrowIfCancellationRequested();
                if (evidence is null || evidence.GateId != id || evidence.CampaignId != context.CampaignId
                    || evidence.RevisionId != context.RevisionId || evidence.CommercialRevision != context.CommercialRevision
                    || evidence.Scope != context.Scope || evidence.Policy != policy!.Identity
                    || string.IsNullOrWhiteSpace(evidence.ProofReference)
                    || evidence.EffectiveFrom < policy.EffectiveFrom || evidence.EffectiveTo > policy.EffectiveTo
                    || evidence.EffectiveFrom > context.At || evidence.EffectiveTo <= context.At
                    || evidence.EffectiveFrom.UtcTicks % 10 != 0 || evidence.EffectiveTo.UtcTicks % 10 != 0)
                    decisions.Add(Block(CampaignGateReason.MissingOrInvalidEvidence));
                else
                {
                    budget.ChargePayload(checked(4L * evidence.ProofReference.Length));
                    decisions.Add(new(id, CampaignGateStatus.SatisfiedByApprovedEvidence, CampaignGateReason.Verified,
                        context.CampaignId, context.RevisionId, context.CommercialRevision, context.Scope,
                        policy.Identity, evidence.ProofReference, evidence.EffectiveFrom, evidence.EffectiveTo));
                }
            }
        }
        return new(Array.AsReadOnly(decisions.ToArray()));
    }
}
