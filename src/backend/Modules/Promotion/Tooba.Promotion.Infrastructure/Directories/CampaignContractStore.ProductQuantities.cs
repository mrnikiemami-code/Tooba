using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    /// <summary>Read exact bounded per-node operands; missing or corrupt material is never a default.</summary>
    private async Task<IReadOnlyDictionary<Guid, PromotionProductQuantityOperands>> ReadProductQuantityOperandsAsync(
        IReadOnlyList<PromotionConditionNode> nodes, CancellationToken token)
    {
        if (nodes.Count == 0) return new Dictionary<Guid, PromotionProductQuantityOperands>();
        if (nodes.Any(n => n.NodeKind != "predicate" || n.PredicateFact != PromotionConditionNode.ProductQuantityFact
            || n.ComparisonOperator != "gte" || n.MemberCount != 0 || n.ParentNodeId is null))
            throw ScopeRejected();
        var ids = nodes.Select(x => x.NodeId).ToArray();
        var limit = checked(ids.Length * PromotionProductQuantityOperands.MaximumProducts);
        var stored = await db.Set<PromotionConditionProductQuantity>().AsNoTracking()
            .Where(x => ids.Contains(x.NodeId)).OrderBy(x => x.NodeId).ThenBy(x => x.ProductId)
            .Take(limit + 1).ToArrayAsync(token);
        if (stored.Length > limit) throw ScopeRejected();
        var byNode = stored.ToLookup(x => x.NodeId);
        var result = new Dictionary<Guid, PromotionProductQuantityOperands>();
        foreach (var node in nodes)
        {
            var operands = new PromotionProductQuantityOperands(byNode[node.NodeId]
                .Select(x => new PromotionProductQuantity(x.ProductId, x.RequiredQuantity)).ToArray());
            operands.RequireValid();
            result.Add(node.NodeId, operands);
        }
        return result;
    }

    // Frozen presentation uses the already admitted IDs only, and reads names from the
    // owner for the configured cultures. Labels never replace identities or change economic hashes.
    private async Task<CampaignParticipationConditionSummary> FreezeConditionProductLabelsAsync(
        CampaignParticipationConditionSummary conditions, CancellationToken token)
    {
        var productIds = Enumerate(conditions.Root).Distinct().OrderBy(x => x).ToArray();
        if (productIds.Length == 0) return conditions;
        if (productIds.Length > PromotionProductQuantityOperands.MaximumProducts) throw ScopeRejected();
        var registry = await languages.ListAsync(token);
        var cultures = registry.Where(x => x.IsActive == true || x.IsDefault)
            .Select(x => x.Culture).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (cultures.Length is < 1 or > 32) throw ScopeRejected();
        var labels = new SortedDictionary<string, IReadOnlyDictionary<Guid, string>>(StringComparer.Ordinal);
        foreach (var culture in cultures)
        {
            var names = await scopeResolver.ReadQualificationProductNamesAsync(productIds, culture, token);
            if (names.Count == productIds.Length && names.Keys.ToHashSet().SetEquals(productIds))
                labels.Add(culture, names);
        }
        if (labels.Count == 0) throw ScopeRejected();
        return conditions with { ProductLabels = labels };

        static IEnumerable<Guid> Enumerate(CampaignParticipationConditionNode? node)
        {
            if (node is null) yield break;
            if (node.ProductQuantities is { } quantities)
                foreach (var row in quantities.Rows) yield return row.ProductId;
            foreach (var child in node.Children)
                foreach (var id in Enumerate(child)) yield return id;
        }
    }

    // SaveDraft and Confirm use the same owner proof, inside their existing transaction.
    private async Task<PersistedScope?> RequireTypedConditionScopeAsync(CommercialCampaign campaign,
        string currency, CancellationToken token)
    {
        var counts = await (from node in db.Set<PromotionConditionNode>().AsNoTracking()
                            join version in db.Set<PromotionVersion>().AsNoTracking()
                                on node.PromotionVersionId equals version.PromotionVersionId
                            join rule in db.Promotions.AsNoTracking()
                                on version.PromotionId equals rule.PromotionId
                            where rule.CampaignId == campaign.CampaignId && rule.RuleSchemaVersion == 1
                                && version.State == "draft"
                                && (node.PredicateFamily == PromotionConditionNode.ProductQuantityFamily
                                    || node.PredicateFamily == PromotionConditionNode.SalePriceFamily
                                    || node.PredicateFamily == PromotionConditionNode.BundleRevisionFamily)
                            select node.PredicateFamily).GroupBy(x => x).Select(g => new { Family = g.Key, Count = g.Count() })
                            .ToArrayAsync(token);
        if (counts.Length == 0) return null;
        var quantityCount = counts.SingleOrDefault(x => x.Family == PromotionConditionNode.ProductQuantityFamily)?.Count ?? 0;
        var priceCount = counts.SingleOrDefault(x => x.Family == PromotionConditionNode.SalePriceFamily)?.Count ?? 0;
        var bundleCount = counts.SingleOrDefault(x => x.Family == PromotionConditionNode.BundleRevisionFamily)?.Count ?? 0;
        var scope = await BuildPersistedScopeAsync(campaign, token, expectedCurrency: currency);
        if (bundleCount > 0 && (bundleCount != 1 || scope.BundleRevisions is not { Count: > 0 })) throw ScopeRejected();
        var operands = ProductOperands(scope.Conditions.Root).ToArray();
        if (operands.Length != quantityCount || CountPrice(scope.Conditions.Root) != priceCount) throw ScopeRejected();
        if (priceCount > 0)
        {
            if (scope.StoredSelector is null) throw ScopeRejected();
            await scopeResolver.RequireStoredSalePriceScopeAsync(campaign.Market, currency, scope.StoredSelector,
                new StoredScopeProbe(db, scope.Groups), token);
        }
        if (quantityCount > 0)
        {
            var proof = await scopeResolver.ReadQualificationProductsAsync(campaign.SellerPartyId,
                campaign.Market, currency, new(scope.Spec, scope.DirectBatches, scope.StoredSelector,
                    scope.StoredSelector is null ? null : new StoredScopeProbe(db, scope.Groups)), token);
            foreach (var operand in operands)
                operand.RequireExactProducts(proof.Complete, proof.ProductIds);
        }
        return scope;

        static int CountPrice(CampaignParticipationConditionNode? n) =>
            n is null ? 0 : (n.SalePrice is null ? 0 : 1) + n.Children.Sum(CountPrice);

        static IEnumerable<PromotionProductQuantityOperands> ProductOperands(CampaignParticipationConditionNode? n)
        {
            if (n is null) yield break;
            if (n.ProductQuantities is { } quantities) yield return quantities;
            foreach (var child in n.Children)
                foreach (var value in ProductOperands(child)) yield return value;
        }
    }
}
