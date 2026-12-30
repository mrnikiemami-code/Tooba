using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Structural bridge from the final-fenced S12/S13 request to S14. No new owner read,
// economic baseline, policy approvals, resource consumption or independent proposal summation.
internal static class CampaignCompositionPartitionProjection
{
    internal static CampaignCompositionBatchProjection? Project(PreparedCartEligibility prepared,
        CampaignCartEligibilityPreview preview, IReadOnlyList<CampaignRewardCandidatePreparation> candidates,
        CampaignCompositionEvidence? evidence, IReadOnlyDictionary<string, int>? currencyScales,
        CampaignRewardWorkBudget budget, CancellationToken token, QuantityRoundingMode? ownerRounding = null, bool prepareEmptyQuoteBasis = false)
    {
        token.ThrowIfCancellationRequested();
        if (prepared.Cart.CartId != preview.CartId || prepared.Cart.Version != preview.CartVersion
            || prepared.At != preview.EvaluatedAt || prepared.PaidPurchases is null
            || !prepared.CompositionLinesComplete
            || !CampaignCompositionInputReader.IsComplete(preview, candidates, evidence, budget, token))
            return null;
        var paid = new Dictionary<string, IReadOnlyList<CampaignCompositionPaidInput>>(StringComparer.Ordinal);
        foreach (var (currency, lines) in prepared.PaidPurchases)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(lines.Count);
            budget.ChargePayload(160L * lines.Count);
            paid.Add(currency, lines.Select(p => new CampaignCompositionPaidInput(
                CampaignCartEligibilityReader.MapPurchase(p), p.RewardFacts)).ToArray());
        }
        CampaignPolicyScope? scope = prepared.Store.MerchandisingStoreId is Guid store
            ? new(prepared.Context.Edition.DeploymentId, prepared.Context.Edition.Edition,
                prepared.Context.Tenant?.TenantId.Value, store, preview.Market) : null;
        var projection = Build(preview, candidates, evidence!, paid, currencyScales, scope, budget, token);
        return projection is null ? null : CampaignSelectedMerchandiseProjection.Prepare(projection,
            prepared.PaidPurchases, candidates, ownerRounding, budget, token, prepareEmptyQuoteBasis);
    }

    // Only callers with IsComplete and the final Cart/Promotion owner fence may use this mapper.
    internal static CampaignCompositionBatchProjection? Build(CampaignCartEligibilityPreview preview,
        IReadOnlyList<CampaignRewardCandidatePreparation> candidates, CampaignCompositionEvidence evidence,
        IReadOnlyDictionary<string, IReadOnlyList<CampaignCompositionPaidInput>> paid,
        IReadOnlyDictionary<string, int>? currencyScales, CampaignPolicyScope? scope,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!evidence.Complete || preview.CartId == Guid.Empty || preview.CartVersion <= 0
            || evidence.Selections is not { } selections || selections.CartId != preview.CartId
            || selections.CartVersion != preview.CartVersion || selections.ShippingGroups is null
            || evidence.Currencies.Count != paid.Count || candidates.Count != preview.Decisions.Count
            || !evidence.Currencies.ToHashSet(StringComparer.Ordinal).SetEquals(paid.Keys))
            return null;
        budget.ChargeWork((long)evidence.Currencies.Count + candidates.Count + evidence.Revisions.Count
            + evidence.SellingConsents.Count + selections.ShippingGroups.Count);
        var headers = evidence.Revisions.ToDictionary(h => h.RevisionId);
        var consent = evidence.SellingConsents.ToDictionary(c => (c.RevisionId, c.SellerPartyId));
        var byCurrency = candidates.ToLookup(c => c.Eligibility.Currency, StringComparer.Ordinal);
        var groups = selections.ShippingGroups.ToLookup(g => g.Currency, StringComparer.Ordinal);
        if (byCurrency.Any(g => !paid.ContainsKey(g.Key)) || groups.Any(g => !paid.ContainsKey(g.Key))) return null;
        var partitions = new List<CampaignCompositionPartitionInput>(paid.Count);
        var allLines = new HashSet<Guid>();
        var allGroups = new HashSet<Guid>();
        var shippedLines = new HashSet<Guid>();
        var seen = new HashSet<Guid>();
        foreach (var currency in evidence.Currencies.Order(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (!paid.TryGetValue(currency, out var rows) || rows.Count == 0) return null;
            ChargeSort(rows.Count, budget);
            var lineMap = new Dictionary<Guid, CampaignCompositionPaidInput>();
            foreach (var line in rows)
            {
                token.ThrowIfCancellationRequested();
                var p = line.Purchase;
                if (p.LineId == Guid.Empty || p.SellerId == Guid.Empty || p.Quantity <= 0
                    || !allLines.Add(p.LineId) || !lineMap.TryAdd(p.LineId, line)
                    || line.OwnerFacts is { } owner && owner.LineId != p.LineId) return null;
            }
            int? scale = currencyScales is not null && currencyScales.TryGetValue(currency, out var configured)
                && configured is >= 0 and <= 4 ? configured : null;
            var negatives = new List<Guid>();
            var seeds = new List<CampaignCompositionCandidateSeed>();
            foreach (var c in byCurrency[currency])
            {
                token.ThrowIfCancellationRequested();
                var d = c.Eligibility;
                if (!headers.TryGetValue(d.RevisionId, out var header) || !seen.Add(d.RevisionId)
                    || header.CampaignId != d.CampaignId || header.Currency != currency) return null;
                if (d.Eligible == false)
                {
                    negatives.Add(d.RevisionId);
                    continue;
                }
                if (d.Eligible != true || c.Terms is not { } terms || c.Facts is not { } facts
                    || c.PayloadHash is null || facts.CurrencyScale is not int candidateScale
                    || candidateScale != terms.CurrencyScale || scale != candidateScale) return null;
                budget.ChargeWork((long)d.Purchases.Count + facts.PaidLines.Count + d.SourceVersions.Count
                    + terms.Document.Benefits.Count + (facts.ExecutionGates?.Count ?? 0) + facts.UnresolvedGates.Count);
                // Do not mistake an independently priced candidate for the full cart basis.
                var matchedOwners = new Dictionary<Guid, CampaignRewardPaidLineFacts>();
                foreach (var owner in facts.PaidLines)
                    if (!matchedOwners.TryAdd(owner.LineId, owner)) return null;
                var sellers = new HashSet<Guid>();
                foreach (var p in d.Purchases)
                {
                    token.ThrowIfCancellationRequested();
                    if (!lineMap.TryGetValue(p.LineId, out var line) || line.Purchase != p
                        || !matchedOwners.TryGetValue(p.LineId, out var owner) || line.OwnerFacts != owner)
                        return null;
                    sellers.Add(p.SellerId);
                }
                var matchedConsent = new List<CampaignCompositionSellingConsent>();
                if (evidence.Marketplace && header.SellerPartyId is null)
                    foreach (var seller in sellers)
                    {
                        if (!consent.TryGetValue((header.RevisionId, seller), out var letter)) return null;
                        matchedConsent.Add(letter);
                    }
                // Preserve every authored benefit and every applicable gate. No proof
                // of approval is inferred from a calculated or NoAward S13 proposal.
                var required = new SortedSet<string>(CampaignRewardExecutionGatePolicy.FromTerms(terms,
                    evidence.Marketplace), StringComparer.Ordinal);
                required.UnionWith(facts.ExecutionGates ?? []);
                foreach (var gate in required) budget.ChargePayload(4L * gate.Length);
                foreach (var gate in facts.UnresolvedGates) budget.ChargePayload(4L * gate.Length);
                foreach (var source in d.SourceVersions)
                    budget.ChargePayload(32L + 4L * ((long)source.Authority.Length + source.Reference.Length + (source.Version?.Length ?? 0)));
                budget.ChargePayload(256L + 16L * ((long)terms.Document.Benefits.Count + d.LineIds.Count + sellers.Count)
                    + 80L * matchedConsent.Count);
                ChargeSort(d.LineIds.Count, budget);
                ChargeSort(terms.Document.Benefits.Count, budget);
                ChargeSort(sellers.Count, budget);
                ChargeSort(d.SourceVersions.Count, budget);
                seeds.Add(new(new(d.CampaignId, d.RevisionId), header, c.PayloadHash,
                    Freeze(terms.Document.Benefits.Select(b => b.BenefitId).Order()),
                    Freeze(d.LineIds.Order()), Freeze(sellers.Order()), Freeze(matchedConsent.OrderBy(c => c.SellerPartyId)),
                    Freeze(d.SourceVersions.OrderBy(s => s.NodeId).ThenBy(s => s.Authority, StringComparer.Ordinal)
                        .ThenBy(s => s.Reference, StringComparer.Ordinal).ThenBy(s => s.Version, StringComparer.Ordinal)), Freeze(required), Freeze(facts.UnresolvedGates.Order(StringComparer.Ordinal))));
            }
            var groupRows = new List<CampaignCompositionShippingGroup>();
            foreach (var g in groups[currency])
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(g.LineIds.Count);
                budget.ChargePayload(80L + 16L * g.LineIds.Count);
                if (g.GroupId == Guid.Empty || !allGroups.Add(g.GroupId) || g.LineIds.Count == 0
                    || g.LineIds.Distinct().Count() != g.LineIds.Count
                    || g.LineIds.Any(id => !shippedLines.Add(id) || !lineMap.TryGetValue(id, out var p) || p.Purchase.SellerId != g.SellerId))
                    return null;
                groupRows.Add(g with { LineIds = Freeze(g.LineIds.Order()) });
            }
            var frozenPaid = Freeze(rows.OrderBy(p => p.Purchase.LineId).Select(p => FreezePaid(p, budget)));
            var frozenGroups = Freeze(groupRows.OrderBy(g => g.GroupId));
            var resourceSeeds = CampaignCompositionResourceProjection.Project(frozenPaid, frozenGroups, budget, token);
            ChargeSort(seeds.Count, budget);
            ChargeSort(negatives.Count, budget);
            partitions.Add(new(currency, scale, frozenPaid, frozenGroups,
                Freeze(seeds.OrderBy(s => s.Id.CampaignId).ThenBy(s => s.Id.RevisionId)),
                Freeze(negatives.Order()), resourceSeeds));
        }
        if (seen.Count != headers.Count) return null;
        // Missing control-plane scope is not filled from channel, market or seller.
        return new(preview.CartId, preview.CartVersion, preview.EvaluatedAt,
            scope is { IsValid: true } && scope.Market == preview.Market ? scope : null,
            Freeze(partitions));
    }

    private static CampaignCompositionPaidInput FreezePaid(CampaignCompositionPaidInput line, CampaignRewardWorkBudget budget)
    {
        if (line.OwnerFacts?.Components is not { } components) return line;
        budget.ChargeWork(components.Count);
        budget.ChargePayload(96L * components.Count);
        return line with { OwnerFacts = line.OwnerFacts with { Components = Freeze(components) } };
    }

    internal static IReadOnlyList<T> Freeze<T>(IEnumerable<T> rows) => Array.AsReadOnly(rows.ToArray());

    internal static void ChargeSort(int count, CampaignRewardWorkBudget budget) =>
        budget.ChargeProduct(count, count <= 1 ? 1 : 2L * (1 + (int)Math.Ceiling(Math.Log2(count))));
}
