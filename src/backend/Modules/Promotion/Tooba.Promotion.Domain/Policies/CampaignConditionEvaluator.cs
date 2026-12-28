using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>خط خرید مجاز؛ یا یک Offer مستقل، یا یک نسخه دقیق از بسته با قیمت مستقل کل بسته.</summary>
public sealed record EligibilityPurchase(Guid LineId, Guid? OfferId, Guid SellerId, Guid? VariantId,
    Guid? ProductId, decimal Quantity, decimal? SalePrice, decimal? MerchandiseAmount,
    decimal? UnitGrams, Guid? BrandId = null, IReadOnlySet<Guid>? Categories = null,
    IReadOnlySet<Guid>? CategoriesWithAncestors = null, ScopedBundleKey? Bundle = null,
    Guid? PriceId = null, Guid? MerchandisingCampaignId = null,
    string? BundleCompositionFingerprint = null, int? PriceCurrencyScale = null)
{
    /// <summary>Non-economic S13 owner facts from the same request; never part of a public S12 DTO.</summary>
    public CampaignRewardPaidLineFacts? RewardFacts { get; init; }

    /// <summary>هویت انحصاری خط را کنترل می‌کند؛ بسته هرگز با Offer یکی از اجزا نمایش داده نمی‌شود.</summary>
    public bool HasValidIdentity => Quantity > 0 && HasValidReference
        && (Bundle is null || Quantity == decimal.Truncate(Quantity));

    /// <summary>هویت مرجع بدون ادعای خرید؛ فقط برای کارت بدون سبد به کار می‌رود.</summary>
    public bool HasValidReference => LineId != Guid.Empty && SellerId != Guid.Empty
        && (Bundle is { } bundle
            ? bundle.BundleId != Guid.Empty && bundle.BundleRevision > 0
                && OfferId is null && VariantId is null && ProductId is null
                && BrandId is null && Categories is null && CategoriesWithAncestors is null
            : OfferId is Guid offer && offer != Guid.Empty
                && VariantId is Guid variant && variant != Guid.Empty
                && ProductId is Guid product && product != Guid.Empty);

    /// <summary>خط بسته از هویت و نسخه واقعی خرید مالک ساخته می‌شود؛ اجزا خطوط خرید مستقل نیستند.</summary>
    public static EligibilityPurchase ForBundle(Guid lineId, Guid sellerId, ScopedBundleKey bundle,
        decimal quantity, decimal? unitPrice, decimal? merchandiseAmount, decimal? unitGrams, Guid? priceId = null,
        string? compositionFingerprint = null, int? priceCurrencyScale = null) =>
        new(lineId, null, sellerId, null, null, quantity, unitPrice, merchandiseAmount, unitGrams, Bundle: bundle, PriceId: priceId,
            BundleCompositionFingerprint: compositionFingerprint, PriceCurrencyScale: priceCurrencyScale);

    /// <summary>کارت صرفاً مرجع است؛ هیچ مقدار خریدی ندارد.</summary>
    public bool IsCardReference => HasValidReference && Bundle is null && Quantity == 0 && MerchandiseAmount is null
        && LineId == OfferId;
}

/// <summary>سابقه معتبر در بازه، ارز و دامنه همان گره.</summary>
public sealed record EligibilityHistory(int? OrderCount, decimal? NetSpend);

/// <summary>ورودی معتبر یک قانون؛ مجموعه عضویت‌ها فقط اشتراک با شناسه‌های درخواست است.</summary>
public sealed record EligibilityFacts(string Market, string Currency, DateTimeOffset? LocalTime,
    bool HasCart, IReadOnlyList<EligibilityPurchase> Purchases,
    IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> Members,
    IReadOnlyDictionary<Guid, PromotionProductQuantityOperands> Minimums,
    IReadOnlyDictionary<Guid, EligibilityHistory> History,
    IReadOnlyDictionary<Guid, IReadOnlySet<string>> Shipping, Guid? PaymentMethod,
    IReadOnlyDictionary<Guid, DateTimeOffset>? NodeLocalTimes = null,
    IReadOnlyDictionary<Guid, Guid>? NodePaymentMethods = null,
    IReadOnlySet<Guid>? AuthorizedSellers = null);

/// <summary>مقدار واقعی شرط تعدادی در محدوده مجاز؛ نتیجه همان گره مستقل از نتیجه کل قانون است.</summary>
public sealed record EligibilityQuantityMeasure(Guid NodeId, string Fact, Guid? ProductId,
    decimal Actual, decimal Required, decimal? Upper, bool Passed);

/// <summary>نتیجه نامعلوم با null و بدون خط مشمول بازگردانده می‌شود.</summary>
public sealed record EligibilityMatch(bool? Eligible, IReadOnlyList<Guid> LineIds,
    IReadOnlyList<EligibilityQuantityMeasure>? Quantities = null);

/// <summary>ارزیابی خالص درخت یک نسخه با حفظ همبستگی ردیف و منطق سه‌مقداری.</summary>
public static class CampaignConditionEvaluator
{
    private static readonly EligibilityMatch Unknown = new(null, Array.Empty<Guid>());

    /// <summary>همه داده‌ها از پیش بارگیری می‌شوند. هیچ دسترسی بیرونی هنگام ارزیابی وجود ندارد.</summary>
    public static EligibilityMatch Evaluate(Guid version, IReadOnlyList<PromotionConditionNode> nodes, EligibilityFacts facts)
    {
        if (version == Guid.Empty || nodes.Count is 0 or > PromotionVersion.MaxConditionNodes || string.IsNullOrWhiteSpace(facts.Market)
            || string.IsNullOrWhiteSpace(facts.Currency)
            || nodes.Any(n => n.PromotionVersionId != version || n.NodeId == Guid.Empty || n.Depth is < 1 or > 8)
            || nodes.Select(n => n.NodeId).Distinct().Count() != nodes.Count
            || facts.Purchases.Any(x => facts.HasCart ? !x.HasValidIdentity : !x.IsCardReference)
            || !facts.HasCart && facts.Purchases.Count != 1
            || facts.Purchases.Select(x => x.LineId).Distinct().Count() != facts.Purchases.Count)
            return Unknown;

        var roots = nodes.Where(n => n.ParentNodeId == null).ToArray();
        if (roots.Length != 1 || roots[0].Depth != 1 || roots[0].NodeKind != "group") return Unknown;
        var root = roots[0];
        var children = nodes.Where(n => n.ParentNodeId.HasValue)
            .GroupBy(n => n.ParentNodeId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(n => n.SortOrder).ToArray());
        var top = children.GetValueOrDefault(root.NodeId) ?? [];
        var envelope = root.GroupOperator == "all" && top.Length == 2
            && top[0].SortOrder == 0 && top[1].SortOrder == 1 && top.All(n => n.NodeKind == "group");
        var leaves = new Dictionary<Guid, Func<EligibilityPurchase, bool?>>();
        var quantities = new List<EligibilityQuantityMeasure>();
        var visited = 0;

        bool Prepare(PromotionConditionNode n)
        {
            visited++;
            var group = children.GetValueOrDefault(n.NodeId) ?? [];
            if (group.Select(child => child.SortOrder).Distinct().Count() != group.Length) return false;
            if (n.NodeKind == "predicate")
            {
                if (group.Length != 0) return false;
                var predicate = Bind(n, facts, quantities);
                if (predicate is null) return false;
                leaves.Add(n.NodeId, predicate);
                return true;
            }
            if (n.NodeKind != "group" || n.GroupOperator is not ("all" or "any" or "not")) return false;
            if (group.Length == 0)
                // S11 explicitly recognizes a single authored all-root as all-items.
                // An absent rule or any other empty group is not equivalent to that contract.
                return n.GroupOperator == "all" && (nodes.Count == 1 && n.NodeId == root.NodeId
                    || envelope && n.ParentNodeId == root.NodeId);
            if (n.GroupOperator == "not" && group.Length != 1) return false;
            return group.All(child => child.Depth == n.Depth + 1 && Prepare(child));
        }

        bool? Visit(PromotionConditionNode n, EligibilityPurchase line)
        {
            if (leaves.TryGetValue(n.NodeId, out var leaf)) return leaf(line);
            var group = children.GetValueOrDefault(n.NodeId) ?? [];
            if (n.GroupOperator == "not") return !Visit(group[0], line);
            var all = n.GroupOperator == "all";
            var missing = false;
            foreach (var child in group)
            {
                var result = Visit(child, line);
                if (result == !all) return !all;
                missing |= result is null;
            }
            return missing ? null : all;
        }

        try
        {
            if (!Prepare(root) || visited != nodes.Count) return Unknown;
            var hits = new List<Guid>();
            var unresolved = false;
            foreach (var line in facts.Purchases)
            {
                var match = Visit(root, line);
                if (match == true) hits.Add(line.LineId);
                unresolved |= match is null;
            }
            if (hits.Count == 0 && unresolved) return Unknown;
            hits.Sort();
            return new EligibilityMatch(hits.Count != 0, hits.ToArray(), hits.Count == 0 || !facts.HasCart
                ? [] : quantities.OrderBy(x => x.NodeId).ThenBy(x => x.ProductId).ToArray());
        }
        catch (ContractOperationException) { return Unknown; }
        catch (OverflowException) { return Unknown; }
    }

    private static Func<EligibilityPurchase, bool?>? Bind(PromotionConditionNode n, EligibilityFacts f, List<EligibilityQuantityMeasure> quantities)
    {
        var fact = n.PredicateFact;
        var op = n.ComparisonOperator;
        if (fact is null || op is null) return null;
        var lines = f.Purchases;
        if (n.ScopeSellerId is Guid scopedSeller && f.AuthorizedSellers is { } authorized && !authorized.Contains(scopedSeller))
            return _ => null;
        if (n.IsMembershipPredicate)
        {
            if (!f.Members.TryGetValue(n.NodeId, out var ids) || n.MemberCount < 1
                || ids.Count > n.MemberCount || ids.Contains(Guid.Empty)) return null;
            n.RequireMembershipCount(n.MemberCount);
            if (n.PredicateFamily == "qualifying_quantity")
            {
                if (fact != "qualifying_quantity" || n.ReferenceKind is null || n.ValueAmount is not decimal minimum) return null;
                new PromotionQualifyingQuantityOperands(n.ReferenceKind, op, minimum, n.ValueAmountUpper).RequireValid();
                var total = lines.Where(x => (n.ReferenceKind == "product_id" ? x.ProductId : x.VariantId) is Guid key
                        && ids.Contains(key))
                    .Sum(x => x.Quantity);
                if (f.HasCart && Compare(total, n) is bool qualified)
                    quantities.Add(new(n.NodeId, fact, null, total, minimum, n.ValueAmountUpper, qualified));
                return _ => f.HasCart ? Compare(total, n) : null;
            }
            if (!PromotionConditionNode.IsTargetFact(fact) || (n.IncludeDescendants && fact != "category_id")) return null;
            if (fact == "offer_id" && op == "all_of")
            {
                var complete = lines.Where(x => x.OfferId is Guid key && ids.Contains(key))
                    .Select(x => x.OfferId).Distinct().Count() == n.MemberCount;
                return line => f.HasCart && line.OfferId is Guid offer ? complete && ids.Contains(offer) : null;
            }
            if (op is not ("in" or "not_in") && (fact == "offer_id" || op is not ("eq" or "neq"))) return null;
            return line =>
            {
                bool? found = fact switch
                {
                    "offer_id" => line.OfferId is Guid offer ? ids.Contains(offer) : null,
                    "seller_party_id" => ids.Contains(line.SellerId),
                    "product_id" => line.ProductId is Guid product ? ids.Contains(product) : null,
                    "variant_id" => line.VariantId is Guid variant ? ids.Contains(variant) : null,
                    "brand_id" => line.BrandId is { } brand ? ids.Contains(brand) : null,
                    "category_id" => (n.IncludeDescendants ? line.CategoriesWithAncestors : line.Categories)?.Overlaps(ids),
                    _ => null
                };
                return op is "neq" or "not_in" ? !found : found;
            };
        }
        if (n.PredicateFamily == PromotionConditionNode.ProductQuantityFamily)
        {
            if (fact != PromotionConditionNode.ProductQuantityFact || op != "gte"
                || !f.Minimums.TryGetValue(n.NodeId, out var minimums)) return null;
            minimums.RequireValid();
            var totals = lines.Where(x => x.ProductId.HasValue)
                .GroupBy(x => x.ProductId!.Value).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
            var pass = minimums.Rows.All(x => totals.GetValueOrDefault(x.ProductId) >= x.RequiredQuantity);
            if (f.HasCart)
                foreach (var row in minimums.Rows)
                    quantities.Add(new(n.NodeId, fact, row.ProductId, totals.GetValueOrDefault(row.ProductId),
                        row.RequiredQuantity, null, totals.GetValueOrDefault(row.ProductId) >= row.RequiredQuantity));
            return _ => f.HasCart ? pass : null;
        }
        if (n.PredicateFamily == PromotionConditionNode.BundleRevisionFamily)
        {
            if (fact != PromotionConditionNode.BundleRevisionFact || op != "in") return null;
            var keys = PromotionBundleRevisionOperands.FromCodes(n.ReferenceCodes).Keys.ToHashSet();
            return x => x.Bundle is { } key && keys.Contains(key);
        }
        if (n.PredicateFamily == PromotionConditionNode.SalePriceFamily)
        {
            if (fact != PromotionConditionNode.SalePriceFact || n.ValueAmount is not decimal threshold
                || n.ValueCurrency is null) return null;
            new PromotionSalePriceOperands(op, threshold, n.ValueAmountUpper, n.ValueCurrency).RequireValid(f.Currency);
            // offer_sale_price is an Offer fact, not the independently authored whole bundle price.
            return x => x.OfferId.HasValue ? Compare(x.SalePrice, n) : null;
        }
        if (fact is "market" or "currency" or "shipping_method" or "payment_method" or "weekday")
        {
            if (new PromotionReferenceSetOperands(fact, op, n.ReferenceCodes, n.PaymentMethodIds, n.ScopeSellerId)
                .RequireValid() != n.PredicateFamily) return null;
            var localTime = f.NodeLocalTimes is null ? f.LocalTime
                : f.NodeLocalTimes.TryGetValue(n.NodeId, out var nodeTime) ? nodeTime : (DateTimeOffset?)null;
            var paymentMethod = f.NodePaymentMethods is null ? f.PaymentMethod
                : f.NodePaymentMethods.TryGetValue(n.NodeId, out var nodeMethod) ? nodeMethod : (Guid?)null;
            bool? member = fact switch
            {
                "market" => n.ReferenceCodes!.Contains(f.Market),
                "currency" => n.ReferenceCodes!.Contains(f.Currency),
                "weekday" when localTime is { } at => n.ReferenceCodes!.Contains(at.ToString("ddd",
                    System.Globalization.CultureInfo.InvariantCulture).ToLowerInvariant()),
                "payment_method" when paymentMethod is { } method && method != Guid.Empty => n.PaymentMethodIds!.Contains(method),
                "shipping_method" when f.Shipping.TryGetValue(n.NodeId, out var methods) && methods.Count > 0 =>
                    op is "eq" or "neq" ? methods.SetEquals(n.ReferenceCodes!) : methods.Overlaps(n.ReferenceCodes!),
                _ => null
            };
            return _ => op is "neq" or "not_in" ? !member : member;
        }
        if (new PromotionScalarOperands(fact, op, n.ScopeSellerId, n.ValueAmount, n.ValueAmountUpper,
            n.ValueCurrency, n.ValueUnit, n.HistoryWindow, n.ValueWindowDays, n.ValueDateFrom, n.ValueDateTo,
            n.ValueTimeFrom, n.ValueTimeTo).RequireValid() != n.PredicateFamily) return null;
        if (fact == "clock_range")
        {
            var time = f.NodeLocalTimes is null ? f.LocalTime
                : f.NodeLocalTimes.TryGetValue(n.NodeId, out var nodeTime) ? nodeTime : (DateTimeOffset?)null;
            if (time is not { } local || n.ValueTimeFrom == n.ValueTimeTo) return _ => null;
            var inside = TimeOnly.FromDateTime(local.DateTime).IsBetween(n.ValueTimeFrom!.Value, n.ValueTimeTo!.Value);
            return _ => inside;
        }
        var history = f.History.GetValueOrDefault(n.NodeId);
        if (fact == "first_purchase") return _ => history?.OrderCount is int count && count >= 0 ? count == 0 : null;
        var scope = lines.Where(x => n.ScopeSellerId is null || x.SellerId == n.ScopeSellerId).ToArray();
        decimal? amount = fact switch
        {
            "history_order_count" => history?.OrderCount,
            "history_purchase_amount" => history?.NetSpend,
            "cart_quantity" when f.HasCart => scope.Sum(x => x.Quantity),
            "cart_line_count" when f.HasCart => scope.Length,
            "cart_amount" when f.HasCart && n.ValueCurrency == f.Currency && scope.All(x => x.MerchandiseAmount >= 0)
                => scope.Sum(x => x.MerchandiseAmount),
            "cart_weight" when f.HasCart && scope.All(x => x.UnitGrams >= 0)
                => scope.Sum(x => x.UnitGrams * x.Quantity) / (n.ValueUnit == "kg" ? 1000m : 1m),
            _ => null
        };
        if (f.HasCart && (fact is "cart_quantity" or "cart_line_count") && amount is decimal actual
            && n.ValueAmount is decimal required && Compare(actual, n) is bool passed)
            quantities.Add(new(n.NodeId, fact, null, actual, required, n.ValueAmountUpper, passed));
        return _ => Compare(amount, n);
    }

    private static bool? Compare(decimal? actual, PromotionConditionNode n)
    {
        if (actual is not decimal value || value < 0 || n.ValueAmount is not decimal target) return null;
        return n.ComparisonOperator switch
        {
            "eq" => value == target, "neq" or "ne" => value != target,
            "gt" => value > target, "gte" => value >= target,
            "lt" => value < target, "lte" => value <= target,
            "between" => value >= target && value <= n.ValueAmountUpper,
            _ => null
        };
    }
}
