using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Validate all potential owner keys once for the complete candidate partition.
/// An unused binding is not a grant; its semantic identity, cap and owner version must nonetheless be real.</summary>
internal static class CampaignSelectedCapacityBindingIndex
{
    private sealed record CandidateLimits(CampaignSelectedMerchandiseCampaign Source, CampaignRewardLimitMetadata Limits,
        string GateProof, HashSet<string> Roles, HashSet<Guid> Sellers, HashSet<Guid> Partners);

    internal static IReadOnlyDictionary<CampaignCompositionCandidateId, IReadOnlyList<CampaignSelectedCapacityBinding>>? Prepare(
        IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign> sources,
        IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedGiftOwnerEvidence> gifts,
        IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedFundingOwnerEvidence> funding,
        CampaignSelectedCapacityOwnerEvidence owner, CampaignCompositionAuthorityFacts authority,
        CampaignCompositionPolicySnapshot policy, CampaignCompositionCapacityPolicy capacity,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (!CampaignSelectedCapacityPhase.MatchesOwner(owner, authority, policy)) return null;
        budget.ChargeWork((long)sources.Count + owner.Bindings.Count);
        budget.ChargePayload(160L * owner.Bindings.Count + 64L * sources.Count);
        var limits = new Dictionary<CampaignCompositionCandidateId, CandidateLimits>();
        foreach (var (id, source) in sources)
        {
            token.ThrowIfCancellationRequested();
            var c = source.Candidate; var t = source.Terms;
            budget.ChargeWork(t?.Document?.Limits?.FunderLimits?.Count ?? 0);
            if (t is null || t.Document is null || t.CampaignId != id.CampaignId || t.RevisionId != id.RevisionId
                || t.TermsFingerprint != c.TermsFingerprint || t.SellerPartyId != c.SellerPartyId
                || t.Document.Currency != authority.Currency.Code || t.CurrencyScale != authority.Currency.Scale
                || !CampaignCanonicalWriter.IsFingerprint(source.PayloadHash)
                || !CampaignRewardLimitPolicy.TryRead(t.Document.Limits, out var authored) || authored is null
                || t.Document.FundingPlans is null || !funding.TryGetValue(id, out var f)
                || f.EligiblePartnerIds is null || f.Id != id || f.CommercialRevision != c.CommercialRevision
                || f.TermsFingerprint != c.TermsFingerprint || f.PayloadHash != source.PayloadHash || f.Scope != authority.Scope
                || f.CartId != authority.CartId || f.CartVersion != authority.CartVersion || f.EvaluatedAt != authority.EvaluatedAt
                || f.Currency != authority.Currency || f.BaselineFingerprint != authority.BaselineFingerprint
                || f.Policy != policy.Identity || f.SalesChannel != authority.SalesChannel) return null;
            budget.ChargeWork((long)t.Document.FundingPlans.Count + c.Gates!.Decisions.Count
                + c.AuthorizedPaidSellers.Count + f.EligiblePartnerIds.Count);
            var gate = c.Gates.Decisions.SingleOrDefault(g => g.GateId == "GATE-BUDGET-FUNDING-RESIDUAL-REFUND");
            if (gate is not { Status: CampaignGateStatus.SatisfiedByApprovedEvidence, ProofReference: not null }
                || gate.ProofReference != f.FundingProofReference) return null;
            var roles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var plan in t.Document.FundingPlans)
            {
                token.ThrowIfCancellationRequested();
                if (plan?.Allocations is null) return null;
                budget.ChargeWork(plan.Allocations.Count);
                foreach (var a in plan.Allocations)
                {
                    if (a is null || a.PartyType is not ("platform" or "seller" or "partner")) return null;
                    roles.Add(a.PartyType);
                }
            }
            var sellers = c.AuthorizedPaidSellers.ToHashSet();
            if (gifts.TryGetValue(id, out var gift) && gift.Facts?.Gifts is { } rows)
            {
                budget.ChargeWork(rows.Count);
                foreach (var row in rows)
                {
                    token.ThrowIfCancellationRequested();
                    if (row?.Effective is not { } effective || effective.SupplierPartyId == Guid.Empty) return null;
                    sellers.Add(effective.SupplierPartyId);
                }
            }
            var partners = f.EligiblePartnerIds.ToHashSet();
            if (partners.Count != f.EligiblePartnerIds.Count || partners.Contains(Guid.Empty)) return null;
            limits.Add(id, new(source, authored, gate.ProofReference, roles, sellers, partners));
        }
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var semantic = new HashSet<CampaignSelectedMovementIdentity>();
        var windows = new HashSet<(Guid, Guid?, string?)>();
        var result = new Dictionary<CampaignCompositionCandidateId, List<CampaignSelectedCapacityBinding>>();
        foreach (var b in owner.Bindings)
        {
            token.ThrowIfCancellationRequested();
            if (b?.Identity is not { } k || b.CandidateId is null || !limits.TryGetValue(b.CandidateId, out var m)
                || k.CampaignId != b.CandidateId.CampaignId || b.CommercialRevision != m.Source.Candidate.CommercialRevision
                || b.TermsFingerprint != m.Source.Candidate.TermsFingerprint || b.PayloadHash != m.Source.PayloadHash
                || b.GateProofReference != m.GateProof || string.IsNullOrWhiteSpace(b.BucketKey)
                || !keys.Add(b.BucketKey) || !semantic.Add(k)) return null;
            budget.ChargePayload(4L * (b.BucketKey.Length + (long)(b.ProofReference?.Length ?? 0)
                + (b.GateProofReference?.Length ?? 0) + (b.TermsFingerprint?.Length ?? 0) + (b.PayloadHash?.Length ?? 0)));
            int scale; long? cap;
            var id = k.CampaignId; var currency = authority.Currency.Code;
            switch (k.Kind)
            {
                case CampaignSelectedMovementKind.LifetimeBudget:
                    if (k != new CampaignSelectedMovementIdentity(k.Kind, id, currency) || b.WindowEnd.HasValue) return null;
                    scale = authority.Currency.Scale; cap = m.Limits.BudgetCapMinor; break;
                case CampaignSelectedMovementKind.OrderCount:
                    if (k != new CampaignSelectedMovementIdentity(k.Kind, id) || b.WindowEnd.HasValue) return null;
                    scale = 0; cap = m.Limits.MaxCampaignOrders; break;
                case CampaignSelectedMovementKind.CustomerCount:
                    if (m.Limits.MaxUsesPerCustomer is not int customerCap || owner.CustomerId is not Guid customer
                        || m.Limits.PerCustomerPeriod is not { } period || k.WindowStart is not DateTimeOffset start
                        || k != new CampaignSelectedMovementIdentity(k.Kind, id, CustomerId: customer, Period: period, WindowStart: start)
                        || start.Offset != TimeSpan.Zero || start > authority.EvaluatedAt
                        || !CampaignSelectedCapacityPhase.ValidWindow(b.WindowEnd, start, authority.EvaluatedAt, period)
                        || !windows.Add((id, customer, period))) return null;
                    scale = 0; cap = customerCap; break;
                case CampaignSelectedMovementKind.FunderCost:
                    if (k.PartyType is not ("platform" or "seller" or "partner") || !m.Roles.Contains(k.PartyType)
                        || k != new CampaignSelectedMovementIdentity(k.Kind, id, currency, k.PartyType, k.ProviderId)
                        || b.WindowEnd.HasValue
                        || k.PartyType == "seller" && (k.ProviderId is not Guid seller || !m.Sellers.Contains(seller))
                        || k.PartyType == "partner" && (k.ProviderId is not Guid partner || !m.Partners.Contains(partner))) return null;
                    budget.ChargeWork(m.Limits.FunderLimits.Count);
                    if (!CampaignRewardLimitPolicy.TryResolveFunder(m.Limits, k.PartyType, k.ProviderId, out var match)
                        || match is null) return null;
                    scale = authority.Currency.Scale; cap = match.CapMinor; break;
                default: return null;
            }
            if (!CampaignSelectedCapacityPhase.TryResolveBinding(b, scale, cap, capacity, out _)) return null;
            if (!result.TryGetValue(b.CandidateId, out var list)) result.Add(b.CandidateId, list = []);
            list.Add(b);
        }
        return result.ToDictionary(p => p.Key, p => (IReadOnlyList<CampaignSelectedCapacityBinding>)p.Value.AsReadOnly());
    }
}
