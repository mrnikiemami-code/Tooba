using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure acceptance and revalidation boundary for the owning Promotion module.</summary>
public static partial class CampaignAcceptedPlanPolicy
{
    private sealed record ReversalKey(Guid RevisionId, Guid PlanId, Guid AllocationId, int Dimension,
        int Role, Guid? ProviderId, Guid AttributedSellerId);

    private static int Role(string role) => role switch { "platform" => 1, "seller" => 2, "partner" => 3, _ => 0 };

    private static ReversalKey Route(CampaignAcceptedReversal proof) =>
        new(proof.RevisionId, proof.PlanId, proof.AllocationId, (int)proof.Dimension,
            Role(proof.PartyType), proof.ProviderId, proof.AttributedSellerId);

    private static Dictionary<ReversalKey, CampaignAcceptedReversal> WriteReversals(CampaignCanonicalWriter w,
        CampaignAcceptedOwnerEvidence owner, CampaignSelectedCompositionEvidence evidence, CancellationToken token) =>
        WriteReversals(w, CampaignEconomicReadWindow.FromAccepted(owner.Header), owner.Reversals, evidence, token);

    private static Dictionary<ReversalKey, CampaignAcceptedReversal> WriteReversals(CampaignCanonicalWriter w,
        CampaignEconomicReadWindow window, IReadOnlyList<CampaignAcceptedReversal> reversals,
        CampaignSelectedCompositionEvidence evidence, CancellationToken token)
    {
        // Match potential routes to actual authored allocation IDs/roles, not arbitrary customer-provided routes.
        var allocations = new Dictionary<(Guid, Guid, Guid), (string, Guid?)>();
        w.ChargeRows(evidence.Sources.Count, 0);
        foreach (var source in evidence.Sources)
        {
            var revision = source.Candidate.Id.RevisionId;
            Need(source.Terms.Document?.FundingPlans is not null);
            w.ChargeRows(source.Terms.Document.FundingPlans.Count, 0);
            foreach (var plan in source.Terms.Document.FundingPlans)
            {
                token.ThrowIfCancellationRequested();
                Need(plan is not null && plan.Allocations is not null);
                w.ChargeRows(plan.Allocations.Count, 0);
                foreach (var a in plan.Allocations)
                {
                    Need(a is not null);
                    allocations.Add((revision, plan.PlanId, a.AllocationId), (a.PartyType, a.PartyId));
                }
            }
        }
        var result = new Dictionary<ReversalKey, CampaignAcceptedReversal>();
        foreach (var proof in w.SortedUnique(reversals, x => (x.RevisionId, x.PlanId,
            x.AllocationId, (int)x.Dimension, Role(x.PartyType), x.ProviderId, x.AttributedSellerId),
            Comparer<(Guid, Guid, Guid, int, int, Guid?, Guid)>.Default))
        {
            var route = Route(proof);
            Need(allocations.TryGetValue((proof.RevisionId, proof.PlanId, proof.AllocationId), out var authored)
                && authored.Item1 == proof.PartyType && route.Role != 0 && Enum.IsDefined(proof.Dimension)
                && proof.AttributedSellerId != Guid.Empty
                && (proof.PartyType switch
                {
                    "platform" => proof.ProviderId is null && authored.Item2 is null,
                    "seller" => proof.ProviderId == proof.AttributedSellerId && (authored.Item2 is null || authored.Item2 == proof.ProviderId),
                    "partner" => proof.ProviderId.HasValue && authored.Item2 == proof.ProviderId,
                    _ => false
                }));
            Required(proof.Reference); Required(proof.Version); Window(window, proof.ValidFrom, proof.ValidUntil);
            result.Add(route, proof);
            w.Id(proof.RevisionId); w.Id(proof.PlanId); w.Id(proof.AllocationId); w.Number((int)proof.Dimension);
            w.Text(proof.PartyType); w.Id(proof.ProviderId); w.Id(proof.AttributedSellerId);
            w.Text(proof.Reference); w.Text(proof.Version); w.Time(proof.ValidFrom); w.Time(proof.ValidUntil);
        }
        return result;
    }

    private static void RequireReversals(CampaignCanonicalWriter w, CampaignSelectedPlanMaterialReceipt winner,
        Dictionary<ReversalKey, CampaignAcceptedReversal> routes, CancellationToken token)
    {
        // Check every actual positive monetary share (including gift and deferred) against its exact owner route.
        // No fallback from a partner to platform, from seller B to seller A, or across dimensions.
        w.ChargeRows(winner.Calculation.Calculation.Campaigns.Count, 0);
        foreach (var campaign in winner.Calculation.Calculation.Campaigns)
        {
            token.ThrowIfCancellationRequested();
            w.ChargeRows(campaign.Benefits.Count, 0);
            foreach (var benefit in campaign.Benefits)
            {
                w.ChargeRows(benefit.Funding.Shares.Count, 0);
                foreach (var share in benefit.Funding.Shares)
                {
                    token.ThrowIfCancellationRequested();
                    Need(share.Minor >= 0);
                    if (share.Minor == 0) continue;
                    var key = new ReversalKey(campaign.Id.RevisionId, share.PlanId, share.AllocationId,
                        (int)share.Dimension, Role(share.PartyType), share.ProviderPartyId, share.AttributedSellerPartyId);
                    Need(routes.ContainsKey(key));
                }
            }
        }
    }
}
