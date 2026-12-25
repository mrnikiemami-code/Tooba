using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Versioned comparison of authored customer scope, not its mutable runtime audience.</summary>
public static class CampaignCustomerSemanticFingerprint
{
    /// <summary>Hashes validated topology and exact direct membership digests; preserves owner classification IDs.</summary>
    public static string Compute(CampaignCustomerTreeDefinition? tree, IReadOnlyDictionary<Guid, string> directMemberDigests)
    {
        if (tree is null)
        {
            if (directMemberDigests.Count != 0) Invalid();
            return Hash("customer-semantic-v1|no-tree");
        }
        var definition = CampaignCustomerTargetTree.Validate(tree);
        var directIds = definition.Nodes.Where(n => n.Kind == "direct_customer").Select(n => n.Id).ToHashSet();
        if (directMemberDigests.Keys.Any(id => !directIds.Contains(id))) Invalid();
        var children = definition.Nodes.Where(n => n.ParentId is not null).ToLookup(n => n.ParentId!.Value);
        object Visit(CampaignCustomerTreeNode node) => new
        {
            node.Side, node.Kind, node.Operator,
            // Classification criterion IDs are authoritative owner references; direct/group IDs are topology.
            Reference = node.Kind is "membership_level" or "customer_group" ? (Guid?)node.Id : null,
            Members = node.Kind == "direct_customer"
                ? directMemberDigests.GetValueOrDefault(node.Id, Hash("")) : null,
            Children = children[node.Id].OrderBy(n => n.SortOrder).Select(Visit).ToArray(),
        };
        var roots = definition.Nodes.Where(n => n.ParentId is null)
            .OrderBy(n => n.Side, StringComparer.Ordinal).Select(Visit).ToArray();
        return Hash("customer-semantic-v1|" + JsonSerializer.Serialize(new { definition.Mode, Roots = roots }));
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static void Invalid() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
