using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>One bounded Offer/Catalog fact used for stored-scope membership checks.</summary>
internal sealed record StoredScopeCandidate(Guid ProductId, Guid VariantId, Guid? BrandId,
    Guid SellerId, IReadOnlyList<Guid> CategoryIds)
{
    internal IReadOnlyList<Guid> Values(string field) => field switch
    {
        "product" => [ProductId],
        "variant" => [VariantId],
        "brand" => BrandId is { } brand ? [brand] : [],
        "seller" => [SellerId],
        "category" => CategoryIds,
        _ => throw StoredScopeMatcher.Invalid(),
    };
}

/// <summary>
/// Preserves the existing resolver's two dynamic semantics: an extractable conjunction uses
/// intersected positive sets and unioned exclusions per dimension; if any positive intersection
/// is empty, or an OR/NOT occurs, the canonical general boolean evaluation is used instead.
/// No whole selection is read, and a missing brand has the same distinct null behavior in each mode.
/// </summary>
internal sealed class StoredScopeMatcher
{
    private readonly PromotionStoredScopeSelector root;
    private readonly IReadOnlyList<PromotionStoredScopeSelector>? conjunction;
    private readonly string market;
    private readonly string currency;

    private StoredScopeMatcher(PromotionStoredScopeSelector root, IReadOnlyList<PromotionStoredScopeSelector>? conjunction,
        string market, string currency)
    {
        this.root = root;
        this.conjunction = conjunction;
        this.market = market;
        this.currency = currency;
    }

    internal static ContractOperationException Invalid() => new(PromotionErrorCodes.BenefitSelectionInvalid);

    internal static async Task<StoredScopeMatcher> PrepareAsync(PromotionStoredScopeSelector root,
        IPromotionStoredScopeProbe probe, string market, string currency, CancellationToken token)
    {
        var leaves = new List<PromotionStoredScopeSelector>();
        var allOnly = true;
        void Visit(PromotionStoredScopeSelector node)
        {
            if (node.Kind == "group")
            {
                if (node.Children is not { Count: > 0 } || node.Operator is not ("all" or "any" or "not")
                    || node.Operator == "not" && node.Children.Count != 1) throw Invalid();
                if (node.Operator != "all") allOnly = false;
                foreach (var child in node.Children) Visit(child);
                return;
            }
            if (node.Kind != "leaf" || node.LeafOperator is not ("any" or "none" or "eq" or "ne"))
                throw Invalid();
            if (node.Field is "market" or "currency")
            {
                if (node.SelectionSetId is not null || node.Codes is not { Count: > 0 }
                    || node.Codes.Any(string.IsNullOrWhiteSpace)
                    || (node.LeafOperator is "eq" or "ne") && node.Codes.Count != 1) throw Invalid();
            }
            else if (node.Field is not ("product" or "variant" or "brand" or "category" or "seller")
                || node.SelectionSetId is null || node.SelectionSetId == Guid.Empty || node.Codes is not null)
                throw Invalid();
            leaves.Add(node);
        }
        Visit(root);
        if (allOnly)
        {
            foreach (var group in leaves.Where(x => x.SelectionSetId is not null && Positive(x))
                .GroupBy(x => x.Field))
            {
                var sets = group.Select(x => x.SelectionSetId!.Value).Distinct().ToArray();
                // Same fallback as TryExtractConjunction / ApplySelection when inclusion
                // intersection becomes empty, especially important for multi-category products.
                if (sets.Length > 1 && !await probe.HasIntersectionAsync(sets, token))
                {
                    allOnly = false;
                    break;
                }
            }
        }
        return new StoredScopeMatcher(root, allOnly ? leaves : null, market, currency);
    }

    private static bool Positive(PromotionStoredScopeSelector node) => node.LeafOperator is "any" or "eq";

    internal bool Matches(StoredScopeCandidate candidate, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> matches)
    {
        bool Member(PromotionStoredScopeSelector leaf, Guid value) =>
            leaf.SelectionSetId is { } id && matches.TryGetValue(id, out var values) && values.Contains(value);
        bool ContextMatches(PromotionStoredScopeSelector leaf) => ItemScopeResolver.ConstantSelectionMatches(
            leaf.LeafOperator, leaf.Codes, leaf.Field == "market" ? market : currency);

        bool Boolean(PromotionStoredScopeSelector node)
        {
            if (node.Kind == "group")
                return node.Operator switch
                {
                    "all" => node.Children!.All(Boolean),
                    "any" => node.Children!.Any(Boolean),
                    "not" => !Boolean(node.Children!.Single()),
                    _ => throw Invalid(),
                };
            if (node.Field is "market" or "currency") return ContextMatches(node);
            var values = candidate.Values(node.Field!);
            // General evaluator uses SelectionLeafMatches, which rejects a null brand even
            // for none/ne. Category uses SelectionListMatches, where an empty set is valid.
            if (node.Field == "brand" && values.Count == 0) return false;
            var hit = values.Any(value => Member(node, value));
            return Positive(node) ? hit : !hit;
        }

        if (conjunction is null) return Boolean(root);
        if (conjunction.Where(x => x.SelectionSetId is null).Any(x => !ContextMatches(x))) return false;
        foreach (var group in conjunction.Where(x => x.SelectionSetId is not null).GroupBy(x => x.Field))
        {
            var values = candidate.Values(group.Key!);
            var include = group.Where(Positive).ToArray();
            var exclude = group.Where(x => !Positive(x)).ToArray();
            if (include.Length > 0 && !values.Any(value => include.All(leaf => Member(leaf, value)))) return false;
            if (exclude.Any(leaf => values.Any(value => Member(leaf, value)))) return false;
        }
        return true;
    }
}
