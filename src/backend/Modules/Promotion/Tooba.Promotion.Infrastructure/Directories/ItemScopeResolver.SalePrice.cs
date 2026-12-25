using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class ItemScopeResolver
{
    public async Task RequireStoredSalePriceScopeAsync(string? market, string currency,
        PromotionStoredScopeSelector selector, IPromotionStoredScopeProbe probe, CancellationToken token)
    {
        var ctx = Context(currency);
        if (market is null || market != ctx.Market) Invalid();
        await StoredScopeMatcher.PrepareAsync(selector, probe, ctx.Market, ctx.Currency, token);
    }

    // The approved authoring form uses From for every unary operator. Accept the previous
    // server-side To convention for lt/lte only when From is absent. Never accept both.
    internal static bool TryReadSalePrice(PromotionItemScopeSelector node, string currency,
        out PromotionSalePriceOperands? operands)
    {
        operands = null;
        if (node.Kind != "leaf" || node.Field != "salePrice" || node.LeafOperator is null
            || node.RefIds is { Count: > 0 } || node.Children is { Count: > 0 }
            || node.Currency is null) return false;
        var fromPresent = !string.IsNullOrEmpty(node.From);
        var toPresent = !string.IsNullOrEmpty(node.To);
        decimal threshold;
        decimal? upper = null;
        if (node.LeafOperator == "between")
        {
            if (!PromotionSalePriceOperands.TryReadThreshold(node.From, out threshold) || !PromotionSalePriceOperands.TryReadThreshold(node.To, out var end)) return false;
            upper = end;
        }
        else if (node.LeafOperator is "lt" or "lte")
        {
            if (fromPresent == toPresent || !PromotionSalePriceOperands.TryReadThreshold(fromPresent ? node.From : node.To, out threshold)) return false;
        }
        else if (!fromPresent || toPresent || !PromotionSalePriceOperands.TryReadThreshold(node.From, out threshold)) return false;
        var result = new PromotionSalePriceOperands(node.LeafOperator, threshold, upper, node.Currency);
        if (!result.IsValidFor(currency)) return false;
        operands = result;
        return true;
    }

    // Validate every reachable leaf before any pushdown, empty result, or boolean short circuit.
    internal static bool ValidateDynamicSelector(PromotionItemScopeSelector root, string currency, out bool containsPrice)
    {
        var count = 0;
        var hasPrice = false;
        bool Visit(PromotionItemScopeSelector node, int depth)
        {
            if (++count > 256 || depth > 8 || node is null) return false;
            if (node.Kind == "group")
            {
                if (node.Operator is not ("all" or "any" or "not") || node.Children is not { Count: > 0 }
                    || node.Operator == "not" && node.Children.Count != 1
                    || node.Field is not null || node.LeafOperator is not null || node.RefIds is { Count: > 0 }
                    || !string.IsNullOrEmpty(node.From) || !string.IsNullOrEmpty(node.To) || node.Currency is not null)
                    return false;
                foreach (var child in node.Children)
                    if (!Visit(child, depth + 1)) return false;
                return true;
            }
            if (node.Kind != "leaf" || node.Operator is not null || node.Children is { Count: > 0 }) return false;
            if (node.Field == "salePrice")
            {
                hasPrice = true;
                return TryReadSalePrice(node, currency, out _);
            }
            if (node.Field is not ("product" or "variant" or "brand" or "category" or "seller" or "market" or "currency")
                || node.LeafOperator is not ("eq" or "ne" or "any" or "none")
                || node.RefIds is not { Count: > 0 } || node.RefIds.Any(string.IsNullOrWhiteSpace)
                || (node.LeafOperator is "eq" or "ne") && node.RefIds.Count != 1
                || !string.IsNullOrEmpty(node.From) || !string.IsNullOrEmpty(node.To) || node.Currency is not null) return false;
            return node.Field switch
            {
                "market" => node.RefIds.All(x => x.Length <= 16 && x.Trim() == x),
                "currency" => node.RefIds.All(x => x.Length == 3 && x.All(ch => ch is >= 'A' and <= 'Z')),
                _ => node.RefIds.All(x => Guid.TryParseExact(x, "D", out var id) && id != Guid.Empty),
            };
        }
        var valid = Visit(root, 1);
        containsPrice = hasPrice;
        return valid;
    }
}
