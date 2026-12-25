using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Supplemental versioned condition-only comparison. Never replaces a frozen consent hash.</summary>
public static class CampaignConditionSemanticFingerprint
{
    /// <summary>Compare one structural tree using complete member digests keyed by the original node ID.
    /// Node and version IDs are used only to follow links, never serialized as business material.</summary>
    public static string Compute(IReadOnlyList<PromotionConditionNode> nodes,
        IReadOnlyDictionary<Guid, string> memberDigests,
        IReadOnlyDictionary<Guid, PromotionProductQuantityOperands> productQuantities)
    {
        if (nodes.Count == 0 || nodes.Select(n => n.PromotionVersionId).Distinct().Count() != 1)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var roots = nodes.Where(n => n.ParentNodeId is null).ToArray();
        if (roots.Length != 1) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var children = nodes.Where(n => n.ParentNodeId is not null)
            .ToLookup(n => n.ParentNodeId!.Value);
        var visited = new HashSet<Guid>();
        static string? Dec(decimal? value) => value?.ToString("G29", CultureInfo.InvariantCulture);
        object Visit(PromotionConditionNode node)
        {
            if (!visited.Add(node.NodeId)) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            var descendants = children[node.NodeId].OrderBy(n => n.SortOrder).ToArray();
            if (descendants.Select(n => n.SortOrder).Distinct().Count() != descendants.Length
                || (node.NodeKind != "group" && descendants.Length != 0))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            var members = memberDigests.GetValueOrDefault(node.NodeId);
            var quantities = productQuantities.GetValueOrDefault(node.NodeId);
            if (node.IsMembershipPredicate != (members is not null)
                || (node.PredicateFamily == PromotionConditionNode.ProductQuantityFamily) != (quantities is not null))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            quantities?.RequireValid();
            return new
            {
                node.NodeKind, node.GroupOperator, node.PredicateFamily, node.PredicateFact,
                node.ComparisonOperator, node.IncludeDescendants, node.ScopeSellerId,
                ValueAmount = Dec(node.ValueAmount), ValueAmountUpper = Dec(node.ValueAmountUpper),
                node.ValueCurrency, node.ValueUnit, node.HistoryWindow, node.ValueWindowDays,
                node.ValueDateFrom, node.ValueDateTo, node.ValueTimeFrom, node.ValueTimeTo,
                ReferenceCodes = node.ReferenceCodes?.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                node.ReferenceKind, PaymentMethodIds = node.PaymentMethodIds?.OrderBy(x => x).ToArray(),
                Members = members,
                ProductQuantities = quantities?.Rows.OrderBy(x => x.ProductId).ToArray(),
                Children = descendants.Select(Visit).ToArray(),
            };
        }
        var tree = Visit(roots[0]);
        if (visited.Count != nodes.Count) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return Hash("condition-semantic-v1|" + JsonSerializer.Serialize(tree));
    }

    /// <summary>Combine the selected authored tree hashes, independent of physical version ordering.</summary>
    public static string Combine(IEnumerable<string> treeHashes) =>
        Hash("condition-forest-v1|" + JsonSerializer.Serialize(treeHashes.OrderBy(x => x, StringComparer.Ordinal)));

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
