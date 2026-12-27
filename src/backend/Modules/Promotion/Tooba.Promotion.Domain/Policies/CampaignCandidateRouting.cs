using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>شرط لازم برای حذف امن نسخه از جست‌وجو با نمایه عضویت کالا.</summary>
public static class CampaignCandidateRouting
{
    /// <summary>فقط زمانی درست است که هر راه موفق در هر قانون به یک شناسه خرید قطعی نیاز داشته باشد.</summary>
    public static bool RequiresPurchaseKey(IReadOnlyCollection<Guid> versions,
        IReadOnlyCollection<PromotionConditionNode> nodes)
    {
        if (versions.Count == 0 || versions.Contains(Guid.Empty)) return false;
        var byVersion = nodes.ToLookup(n => n.PromotionVersionId);
        return versions.All(v => RequiresKey(byVersion[v]));
    }

    private static bool RequiresKey(IEnumerable<PromotionConditionNode> nodes)
    {
        var tree = nodes.ToArray();
        var roots = tree.Where(n => n.ParentNodeId is null).ToArray();
        if (roots.Length != 1 || roots[0].Depth != 1 || roots[0].NodeKind != "group"
            || tree.Select(n => n.NodeId).Distinct().Count() != tree.Length) return false;

        // Process bottom-up. Unknown shapes always take the unrestricted path.
        var children = tree.ToLookup(n => n.ParentNodeId);
        var required = new HashSet<Guid>();
        foreach (var node in tree.OrderByDescending(n => n.Depth))
        {
            var group = children[node.NodeId].ToArray();
            if (node.Depth is < 1 or > 8 || group.Any(c => c.Depth != node.Depth + 1)) return false;
            if (node.IsDirectTarget && group.Length == 0 && node.MemberCount > 0
                && node.PredicateFact is "offer_id" or "product_id" or "variant_id" or "seller_party_id"
                && node.ComparisonOperator is "eq" or "in" or "all_of")
            {
                required.Add(node.NodeId);
                continue;
            }
            if (node.NodeKind != "group" || group.Length == 0) continue;
            // One necessary child suffices under AND. OR needs proof for every
            // alternative. A negation cannot inherit a positive requirement.
            if ((node.GroupOperator == "all" && group.Any(c => required.Contains(c.NodeId)))
                || (node.GroupOperator == "any" && group.All(c => required.Contains(c.NodeId))))
                required.Add(node.NodeId);
        }
        return required.Contains(roots[0].NodeId);
    }
}
