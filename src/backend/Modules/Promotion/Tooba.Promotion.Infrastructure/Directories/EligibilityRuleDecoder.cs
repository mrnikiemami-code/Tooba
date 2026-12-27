using System.Text.Json;
using System.Collections.Immutable;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record FrozenSelection(Guid SelectionSetId, Guid NodeId, Guid PromotionVersionId,
    string ReferenceKind, int MemberCount);

internal sealed record FrozenRule(PromotionConditionNode[] Nodes, FrozenSelection[] Sets,
    IReadOnlyDictionary<Guid, PromotionProductQuantityOperands> Minimums,
    Guid? SellerPartyId, string? Market, string? Currency, string? SalesChannel,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo);

internal static class EligibilityRuleDecoder
{
    internal sealed record Quantity(Guid NodeId, Guid ProductId, int RequiredQuantity);
    internal sealed record Document(int Format, Guid? SellerPartyId, string? Market, string? Currency,
        string? SalesChannel, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo,
        ImmutableArray<RawNode> Nodes, ImmutableArray<FrozenSelection> Sets, ImmutableArray<Quantity> Quantities);

    internal sealed record RawNode(Guid NodeId, Guid PromotionVersionId, Guid? ParentNodeId,
        short Depth, int SortOrder, string NodeKind, string? GroupOperator, string? PredicateFamily,
        string? PredicateFact, string? ComparisonOperator, bool IncludeDescendants, int MemberCount,
        DateTimeOffset CreatedAt, Guid? ScopeSellerId, decimal? ValueAmount, decimal? ValueAmountUpper,
        string? ValueCurrency, string? ValueUnit, string? HistoryWindow, int? ValueWindowDays,
        DateOnly? ValueDateFrom, DateOnly? ValueDateTo, TimeOnly? ValueTimeFrom, TimeOnly? ValueTimeTo,
        ImmutableArray<string>? ReferenceCodes, string? ReferenceKind, ImmutableArray<Guid>? PaymentMethodIds);

    // The immutable DTO contains only the frozen rule, not membership rows or domain entities.
    internal static Document? Parse(string payload)
    {
        try { return JsonSerializer.Deserialize<Document>(payload); }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    internal static FrozenRule? Decode(EligibilityRule stored) => Decode(stored.PromotionVersionId, Parse(stored.Payload));

    internal static FrozenRule? Decode(Guid versionId, Document? doc)
    {
        try
        {
            if (doc is not { Format: 1 } || doc.Nodes.IsDefaultOrEmpty || doc.Sets.IsDefault || doc.Quantities.IsDefault
                || doc.Nodes.Length > PromotionVersion.MaxConditionNodes
                || doc.Sets.Length > doc.Nodes.Length
                || doc.EffectiveFrom == default || doc.Nodes.Any(x => x is null)
                || doc.Sets.Any(x => x is null || x.SelectionSetId == Guid.Empty
                    || x.PromotionVersionId != versionId || x.MemberCount is < 1 or > PromotionConditionSelectionSet.MaximumStaticMembers)
                || doc.Quantities.Length > doc.Nodes.Length * PromotionProductQuantityOperands.MaximumProducts
                || doc.Quantities.Any(x => x is null)
                || doc.Sets.Select(x => x.SelectionSetId).Distinct().Count() != doc.Sets.Length)
                return null;

            var sets = doc.Sets.ToDictionary(x => x.NodeId);
            var minimums = doc.Quantities.GroupBy(x => x.NodeId).ToDictionary(g => g.Key,
                g => new PromotionProductQuantityOperands(g.Select(x =>
                    new PromotionProductQuantity(x.ProductId, x.RequiredQuantity)).ToArray()));
            var built = new Dictionary<Guid, PromotionConditionNode>();
            foreach (var raw in doc.Nodes.OrderBy(x => x.Depth).ThenBy(x => x.SortOrder))
            {
                if (raw.PromotionVersionId != versionId || built.ContainsKey(raw.NodeId))
                    return null;
                PromotionConditionNode? parent = null;
                if (raw.ParentNodeId is Guid id && !built.TryGetValue(id, out parent)) return null;
                var node = Restore(raw, parent, minimums);
                if (node is null || node.Depth != raw.Depth || node.PredicateFamily != raw.PredicateFamily
                    || node.PredicateFact != raw.PredicateFact || node.ComparisonOperator != raw.ComparisonOperator
                    || node.GroupOperator != raw.GroupOperator) return null;
                if (node.IsMembershipPredicate)
                {
                    if (!sets.TryGetValue(node.NodeId, out var set) || set.MemberCount != raw.MemberCount
                        || set.ReferenceKind != node.MembershipReferenceFact) return null;
                    node.ApplyMembershipDelta(raw.MemberCount, 0);
                }
                built.Add(node.NodeId, node);
            }
            if (sets.Count != built.Values.Count(n => n.IsMembershipPredicate)
                || minimums.Count != built.Values.Count(n => n.PredicateFamily == PromotionConditionNode.ProductQuantityFamily))
                return null;
            return new FrozenRule(built.Values.ToArray(), doc.Sets.ToArray(), minimums, doc.SellerPartyId, doc.Market,
                doc.Currency, doc.SalesChannel, doc.EffectiveFrom, doc.EffectiveTo);
        }
        catch (JsonException) { return null; }
        catch (ContractOperationException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private static PromotionConditionNode? Restore(RawNode x, PromotionConditionNode? parent,
        Dictionary<Guid, PromotionProductQuantityOperands> quantities)
    {
        var id = x.NodeId;
        var version = x.PromotionVersionId;
        var sort = x.SortOrder;
        var at = x.CreatedAt;
        if (x.NodeKind == "group" && x.GroupOperator is { } group)
            return PromotionConditionNode.CreateGroup(id, version, parent, sort, group, at);
        if (parent is null || x.NodeKind != "predicate" || x.PredicateFact is not { } fact
            || x.ComparisonOperator is not { } op) return null;
        return x.PredicateFamily switch
        {
            "target" => PromotionConditionNode.CreateDirectTarget(id, version, parent, sort,
                fact, op, x.IncludeDescendants, at),
            "qualifying_quantity" when x.ReferenceKind is { } kind && x.ValueAmount is decimal min =>
                PromotionConditionNode.CreateQualifyingQuantity(id, version, parent, sort,
                    new PromotionQualifyingQuantityOperands(kind, op, min, x.ValueAmountUpper), at),
            PromotionConditionNode.ProductQuantityFamily when quantities.TryGetValue(id, out var rows) =>
                PromotionConditionNode.CreateProductQuantities(id, version, parent, sort, rows, at),
            PromotionConditionNode.BundleRevisionFamily => PromotionConditionNode.CreateBundleRevisions(
                id, version, parent, sort, PromotionBundleRevisionOperands.FromCodes(x.ReferenceCodes?.ToArray()), at),
            PromotionConditionNode.SalePriceFamily when x.ValueAmount is decimal price && x.ValueCurrency is { } currency =>
                PromotionConditionNode.CreateSalePrice(id, version, parent, sort,
                    new PromotionSalePriceOperands(op, price, x.ValueAmountUpper, currency), currency, at),
            "context_set" or "payment_set" or "logistics_set" or "weekday_set" =>
                PromotionConditionNode.CreateReferenceSet(id, version, parent, sort,
                    new PromotionReferenceSetOperands(fact, op, x.ReferenceCodes?.ToArray(), x.PaymentMethodIds?.ToArray(), x.ScopeSellerId), at),
            "time" or "history" or "money" => PromotionConditionNode.CreateScalar(id, version, parent, sort,
                new PromotionScalarOperands(fact, op, x.ScopeSellerId, x.ValueAmount, x.ValueAmountUpper,
                    x.ValueCurrency, x.ValueUnit, x.HistoryWindow, x.ValueWindowDays, x.ValueDateFrom, x.ValueDateTo,
                    x.ValueTimeFrom, x.ValueTimeTo), at),
            _ => null
        };
    }
}
