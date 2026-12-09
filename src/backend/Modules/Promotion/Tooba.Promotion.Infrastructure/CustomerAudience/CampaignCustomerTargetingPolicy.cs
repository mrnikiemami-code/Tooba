using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.CustomerAudience;

/// <summary>
/// Typed membership criterion evaluation over the campaign-owned persisted tree.
/// Membership facts come from the CustomerAudience owner contract; Promotion never reads its tables.
/// Unknown or duplicate modes and malformed trees never match silently.
/// </summary>
internal static class CampaignCustomerTargetingPolicy
{
    // Persisted trees are written with JsonSerializerDefaults.Web (camelCase); reads must therefore be
    // case-insensitive or a perfectly valid saved tree would deserialize to nulls and fail validation.
    private static readonly System.Text.Json.JsonSerializerOptions PersistedShape = new(System.Text.Json.JsonSerializerDefaults.Web);

    /// <summary>Zero typed leaves keeps the existing unconstrained direct-customer behavior.</summary>
    internal static bool HasTypedCriteria(CampaignCustomerTreeDefinition tree) => TypedLeaves(tree).Count > 0;

    internal static IReadOnlyList<CampaignCustomerTreeNode> TypedLeaves(CampaignCustomerTreeDefinition tree) =>
        tree.Nodes.Where(n => n.Kind is "membership_level" or "customer_group").ToArray();

    internal static IReadOnlyList<CampaignCustomerTreeNode> RelevantLeaves(CampaignCustomerTreeDefinition tree) =>
        tree.Nodes.Where(n => n.Kind != "group" && (tree.Mode != "all" || n.Side == "exclude"))
            .OrderBy(n => n.Side == "exclude" ? 0 : 1).ThenBy(n => n.SortOrder).ThenBy(n => n.Id).ToArray();

    internal static CampaignCustomerTreeNode IncludeRoot(CampaignCustomerTreeDefinition tree) =>
        tree.Nodes.SingleOrDefault(n => n.ParentId is null && n.Side == "include")
        ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

    internal static CampaignCustomerTreeNode ExcludeRoot(CampaignCustomerTreeDefinition tree) =>
        tree.Nodes.SingleOrDefault(n => n.ParentId is null && n.Side == "exclude")
        ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

    internal static IReadOnlyList<CampaignCustomerTreeNode> Children(CampaignCustomerTreeDefinition tree, Guid parentId) =>
        tree.Nodes.Where(n => n.ParentId == parentId).OrderBy(n => n.SortOrder).ThenBy(n => n.Id).ToArray();

    /// <summary>
    /// Owner-proven membership per typed leaf. Direct leaves are not part of the runtime buyer proof
    /// (sessions own direct-customer selection), so only typed leaves are consulted.
    /// </summary>
    internal delegate Task<bool> TypedMemberProbe(CampaignCustomerTreeNode node);

    /// <summary>Inclusion group semantics: all/any/not over typed membership leaves.</summary>
    internal static async Task<bool> EvaluateIncludeAsync(CampaignCustomerTreeDefinition tree, Guid groupId, TypedMemberProbe isTyped)
    {
        var group = tree.Nodes.Single(n => n.Id == groupId);
        var children = Children(tree, groupId);
        if (children.Count == 0) return false;
        switch (group.Operator)
        {
            case "all":
                foreach (var child in children)
                {
                    if (!await EvaluateNodeAsync(tree, child, isTyped)) return false;
                }

                return true;
            case "any":
                foreach (var child in children)
                {
                    if (await EvaluateNodeAsync(tree, child, isTyped)) return true;
                }

                return false;
            case "not":
                return !await EvaluateNodeAsync(tree, children[0], isTyped);
            default:
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
    }

    /// <summary>Exclude-side nodes are shallow; any matching exclude drops the customer.</summary>
    internal static async Task<bool> EvaluateExcludeAsync(CampaignCustomerTreeDefinition tree, TypedMemberProbe isTyped)
    {
        foreach (var child in Children(tree, ExcludeRoot(tree).Id))
        {
            if (await EvaluateNodeAsync(tree, child, isTyped)) return true;
        }

        return false;
    }

    private static async Task<bool> EvaluateNodeAsync(CampaignCustomerTreeDefinition tree, CampaignCustomerTreeNode node,
        TypedMemberProbe probe)
    {
        if (node.Kind == "group") return await EvaluateIncludeAsync(tree, node.Id, probe);
        var member = await probe(node);
        return node.Operator switch
        {
            "in" => member,
            "not_in" => !member,
            _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation)
        };
    }

    /// <summary>The persisted tree must still validate; corrupted json never matches.</summary>
    internal static CampaignCustomerTreeDefinition ReadValidated(string definitionJson) =>
        CampaignCustomerTargetTree.Validate(
            System.Text.Json.JsonSerializer.Deserialize<CampaignCustomerTreeDefinition>(definitionJson, PersistedShape)
            ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation));
}
