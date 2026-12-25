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

    // SaveDraft and Confirm use the same owner proof, inside their existing transaction.
    private async Task<PersistedScope?> RequireProductQuantityScopeAsync(CommercialCampaign campaign,
        string currency, CancellationToken token)
    {
        var count = await (from node in db.Set<PromotionConditionNode>().AsNoTracking()
                           join version in db.Set<PromotionVersion>().AsNoTracking()
                               on node.PromotionVersionId equals version.PromotionVersionId
                           join rule in db.Promotions.AsNoTracking()
                               on version.PromotionId equals rule.PromotionId
                           where rule.CampaignId == campaign.CampaignId && rule.RuleSchemaVersion == 1
                               && version.State == "draft"
                               && node.PredicateFamily == PromotionConditionNode.ProductQuantityFamily
                           select node.NodeId).CountAsync(token);
        if (count == 0) return null;

        var scope = await BuildPersistedScopeAsync(campaign, token);
        var operands = ProductOperands(scope.Conditions.Root).ToArray();
        if (operands.Length != count) throw ScopeRejected();
        var proof = await scopeResolver.ReadQualificationProductsAsync(campaign.SellerPartyId,
            campaign.Market, currency, new(scope.Spec, scope.DirectBatches, scope.StoredSelector,
                scope.StoredSelector is null ? null : new StoredScopeProbe(db, scope.Groups)), token);
        foreach (var operand in operands)
            operand.RequireExactProducts(proof.Complete, proof.ProductIds);
        return scope;

        static IEnumerable<PromotionProductQuantityOperands> ProductOperands(CampaignParticipationConditionNode? n)
        {
            if (n is null) yield break;
            if (n.ProductQuantities is { } quantities) yield return quantities;
            foreach (var child in n.Children)
                foreach (var value in ProductOperands(child)) yield return value;
        }
    }
}
