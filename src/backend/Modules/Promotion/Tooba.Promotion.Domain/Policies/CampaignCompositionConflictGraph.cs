using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

// Sparse graph of proved, immutable conflicts only. Capacity and result-dependent
// economics are evaluated for each whole alternative, never inferred from S13 previews.
internal sealed class CampaignCompositionConflictGraph
{
    private readonly HashSet<int>[] edges;
    private readonly CampaignCompositionCandidate[] candidates;

    private CampaignCompositionConflictGraph(CampaignCompositionCandidate[] candidates, HashSet<int>[] edges)
    {
        this.candidates = candidates;
        this.edges = edges;
    }

    internal bool CanAppend(int next, IReadOnlyList<int> selected, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        budget.ChargeWork(1L + selected.Count);
        if (selected.Count == 0) return true;
        if (!candidates[next].CombinableWithCampaigns || !candidates[selected[0]].CombinableWithCampaigns) return false;
        foreach (var other in selected)
        {
            token.ThrowIfCancellationRequested();
            if (edges[next].Contains(other)) return false;
        }
        return true;
    }

    internal static CampaignCompositionConflictGraph Build(CampaignCompositionCandidate[] candidates,
        ICampaignCompositionWorkBudget budget, CancellationToken token, bool singletonOnly = false)
    {
        budget.ChargeWork(candidates.Length);
        var index = new Dictionary<CampaignCompositionResourceKey, List<(int Candidate, long Start, long End)>>();
        var edges = new HashSet<int>[candidates.Length];
        for (var i = 0; i < candidates.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            edges[i] = new();
            // Globally exclusive campaigns have no possible pair; no dense complement graph.
            if (singletonOnly || !candidates[i].CombinableWithCampaigns) continue;
            budget.ChargeWork(candidates[i].InvariantClaims.Count);
            budget.ChargePayload(32L * candidates[i].InvariantClaims.Count);
            foreach (var slice in candidates[i].InvariantClaims)
            {
                token.ThrowIfCancellationRequested();
                if (!index.TryGetValue(slice.Key, out var list)) index.Add(slice.Key, list = []);
                list.Add((i, slice.OffsetScaled, slice.OffsetScaled + slice.QuantityScaled));
            }
        }
        foreach (var list in index.Values)
        {
            token.ThrowIfCancellationRequested();
            // Charge the entire worst case before allocating any edges for this shared key.
            budget.ChargeProduct(list.Count, list.Count);
            for (var a = 0; a < list.Count; a++)
                for (var b = a + 1; b < list.Count; b++)
                {
                    token.ThrowIfCancellationRequested();
                    var left = list[a];
                    var right = list[b];
                    if (left.Candidate == right.Candidate || left.Start >= right.End || right.Start >= left.End) continue;
                    if (edges[left.Candidate].Contains(right.Candidate)) continue;
                    budget.ChargePayload(32);
                    edges[left.Candidate].Add(right.Candidate);
                    edges[right.Candidate].Add(left.Candidate);
                }
        }
        return new(candidates, edges);
    }
}
