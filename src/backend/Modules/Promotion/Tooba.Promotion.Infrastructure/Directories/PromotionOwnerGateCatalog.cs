using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// One current exact revision bundle. The signer's explicit approval must be
// based on each gate's actual owner evidence; no rule/config grants any gate.
internal sealed record PromotionOwnerGateDocument(string Purpose, string RequestFingerprint, string ApprovalReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, IReadOnlyList<CampaignGateEvidence> Evidence);

internal sealed class PromotionOwnerGateCatalog(PromotionOwnerApprovalProjection projection,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, IClock clock)
{
    private sealed class Verified(CampaignGateEvidence evidence) : ICampaignExecutionGateVerifier
    {
        public string GateId => evidence.GateId;
        public CampaignGateEvidence? Verify(CampaignGateContext context, CampaignCompositionPolicySnapshot policy,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Matches(evidence, context, policy) ? evidence : null;
        }
    }

    internal static string Fingerprint(CampaignGateContext context, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        using var writer = new CampaignCanonicalWriter("tooba.promotion.owner.campaign-gates.v1", budget, ct);
        writer.Scope(context.Scope); writer.Id(context.CampaignId); writer.Id(context.RevisionId);
        writer.Number(context.CommercialRevision); writer.Number(context.CurrentApprovedPolicy?.Version);
        writer.Text(context.CurrentApprovedPolicy?.Fingerprint); return writer.Complete();
    }

    internal async Task<IReadOnlyList<ICampaignExecutionGateVerifier>?> ReadAsync(CampaignGateContext context,
        CampaignCompositionPolicySnapshot policy, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        var commerceContext = commerce.Current;
        var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null
            && ReferenceEquals(commerceContext, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(context.Scope, commerceContext, store);
        if (!Current() || !policy.IsCurrent(context.CurrentApprovedPolicy, context.Scope, context.At)) return null;
        var key = Fingerprint(context, budget, ct);
        var doc = await projection.ReadAsync<PromotionOwnerGateDocument>(key, "campaign-gates", budget, ct);
        if (!Current() || doc is null || doc.Purpose != "campaign-gates" || doc.RequestFingerprint != key
            || !PromotionOwnerApprovalProjection.Window(doc.ApprovalReference, doc.ValidFrom, doc.ValidUntil, context.At)
            || !PromotionOwnerApprovalProjection.Window(doc.ApprovalReference, doc.ValidFrom, doc.ValidUntil, clock.UtcNow))
            return null;
        return Bind(doc.Evidence, context, policy, doc.ValidFrom, doc.ValidUntil, budget, ct);
    }

    internal static IReadOnlyList<ICampaignExecutionGateVerifier>? Bind(IReadOnlyList<CampaignGateEvidence>? evidence,
        CampaignGateContext context, CampaignCompositionPolicySnapshot policy, DateTimeOffset from, DateTimeOffset until,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        if (evidence is null || evidence.Count > CampaignExecutionGateCatalog.OwnerGates.Count
            + CampaignExecutionGateCatalog.LocalProofGates.Count) return null;
        budget.ChargeWork(evidence.Count);
        var result = new List<ICampaignExecutionGateVerifier>(evidence.Count);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in evidence)
        {
            token.ThrowIfCancellationRequested();
            if (!Matches(e, context, policy) || !ids.Add(e.GateId)
                || e.EffectiveFrom < from || e.EffectiveTo > until) return null;
            budget.ChargePayload(4L * e.ProofReference.Length);
            result.Add(new Verified(e));
        }
        return result.AsReadOnly();
    }

    private static bool Matches(CampaignGateEvidence? e, CampaignGateContext context, CampaignCompositionPolicySnapshot policy) =>
        e is not null && e.GateId is not null && CampaignExecutionGateCatalog.IsKnown(e.GateId)
        && e.CampaignId == context.CampaignId && e.RevisionId == context.RevisionId
        && e.CommercialRevision == context.CommercialRevision && e.Scope == context.Scope
        && e.Policy == policy.Identity && policy.IsCurrent(context.CurrentApprovedPolicy, context.Scope, context.At)
        && e.EffectiveFrom >= policy.EffectiveFrom && e.EffectiveTo <= policy.EffectiveTo
        && PromotionOwnerApprovalProjection.Window(e.ProofReference, e.EffectiveFrom, e.EffectiveTo, context.At);

    // Production uses the signed bundle, with at most one read outside local locks.
    // An explicitly supplied specialized verifier cannot shadow a signed gate (the
    // existing pure policy blocks duplicate verifier identities).
    internal static async Task<CampaignGateReport?> EvaluateAsync(PromotionOwnerGateCatalog? catalog,
        CampaignGateContext context, CampaignCompositionPolicySnapshot policy, IReadOnlyList<string> required,
        IEnumerable<ICampaignExecutionGateVerifier> registered, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        var verifiers = registered.Take(65).ToArray();
        if (verifiers.Length > 64) return null;
        if (catalog is not null)
        {
            var verified = await catalog.ReadAsync(context, policy, budget, ct);
            if (verified is null || verified.Count + verifiers.Length > 64) return null;
            verifiers = verifiers.Concat(verified).ToArray();
        }
        return CampaignExecutionGatePolicy.Evaluate(context, policy, required, verifiers, budget, ct);
    }
}
