using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// درخت نسخهٔ تألیفی Promotion: گروه‌های منطقی، مراجع مستقیم، شروط عددی و مجموعه‌های عضویت.
/// این مدل مرز تألیف است و به‌تنهایی موتور ارزیابی یا مجوز فعال‌سازی نیست.
/// </summary>
public sealed class PromotionConditionNode
{
    private PromotionConditionNode() { }

    public Guid NodeId { get; private set; }
    public Guid PromotionVersionId { get; private set; }
    public Guid? ParentNodeId { get; private set; }
    public short? ParentDepth { get; private set; }
    public short Depth { get; private set; }
    public int SortOrder { get; private set; }
    public string NodeKind { get; private set; } = "";
    public string? GroupOperator { get; private set; }
    public string? PredicateFamily { get; private set; }
    public string? PredicateFact { get; private set; }
    public string? ComparisonOperator { get; private set; }
    public bool IncludeDescendants { get; private set; }
    /// <summary>تعداد اعضای مستقیم؛ فقط همراه با تغییر واقعی عضویت در همان تراکنش تغییر می‌کند.</summary>
    public int MemberCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? ScopeSellerId { get; private set; }
    public decimal? ValueAmount { get; private set; }
    public decimal? ValueAmountUpper { get; private set; }
    public string? ValueCurrency { get; private set; }
    public string? ValueUnit { get; private set; }
    public string? HistoryWindow { get; private set; }
    public int? ValueWindowDays { get; private set; }
    public DateOnly? ValueDateFrom { get; private set; }
    public DateOnly? ValueDateTo { get; private set; }
    public TimeOnly? ValueTimeFrom { get; private set; }
    public TimeOnly? ValueTimeTo { get; private set; }

    public string[]? ReferenceCodes { get; private set; }
    public string? ReferenceKind { get; private set; }
    public Guid[]? PaymentMethodIds { get; private set; }

    public bool IsDirectTarget => NodeKind == "predicate" && PredicateFamily == "target";
    public bool IsMembershipPredicate => NodeKind == "predicate" && (PredicateFamily is "target" or "qualifying_quantity");
    public string? MembershipReferenceFact => PredicateFamily == "qualifying_quantity" ? ReferenceKind : IsDirectTarget ? PredicateFact : null;
    public bool IsSingleton => ComparisonOperator is "eq" or "neq";

    public static PromotionConditionNode CreateGroup(
        Guid id, Guid versionId, PromotionConditionNode? parent, int sortOrder, string op, DateTimeOffset now)
    {
        if (op is not ("all" or "any" or "not")) Reject();
        var node = Create(id, versionId, parent, sortOrder, now);
        node.NodeKind = "group";
        node.GroupOperator = op;
        return node;
    }

    public static PromotionConditionNode CreateDirectTarget(
        Guid id, Guid versionId, PromotionConditionNode parent, int sortOrder, string fact, string op,
        bool includeDescendants, DateTimeOffset now)
    {
        if (parent is null || !IsTargetFact(fact) || !IsTargetOperator(fact, op)
            || (includeDescendants && fact != "category_id")) Reject();
        var node = Create(id, versionId, parent, sortOrder, now);
        node.NodeKind = "predicate";
        node.PredicateFamily = "target";
        node.PredicateFact = fact;
        node.ComparisonOperator = op;
        node.IncludeDescendants = includeDescendants;
        return node;
    }

    public static PromotionConditionNode CreateScalar(Guid id, Guid versionId, PromotionConditionNode parent,
        int sortOrder, PromotionScalarOperands operands, DateTimeOffset now)
    {
        if (parent is null || operands is null) Reject();
        var family = operands!.RequireValid();
        var node = Create(id, versionId, parent, sortOrder, now);
        node.NodeKind = "predicate";
        node.PredicateFamily = family;
        node.PredicateFact = operands.Fact;
        node.ComparisonOperator = operands.Operator;
        node.ScopeSellerId = operands.SellerId;
        node.ValueAmount = operands.Value;
        node.ValueAmountUpper = operands.UpperValue;
        node.ValueCurrency = operands.Currency;
        node.ValueUnit = operands.Unit;
        node.HistoryWindow = operands.HistoryWindow;
        node.ValueWindowDays = operands.WindowDays;
        node.ValueDateFrom = operands.DateFrom;
        node.ValueDateTo = operands.DateTo;
        node.ValueTimeFrom = operands.TimeFrom;
        node.ValueTimeTo = operands.TimeTo;
        return node;
    }

    public static PromotionConditionNode CreateReferenceSet(Guid id, Guid versionId, PromotionConditionNode parent,
        int sortOrder, PromotionReferenceSetOperands operands, DateTimeOffset now)
    {
        if (parent is null || operands is null) Reject();
        var family = operands!.RequireValid();
        var node = Create(id, versionId, parent, sortOrder, now);
        node.NodeKind = "predicate";
        node.PredicateFamily = family;
        node.PredicateFact = operands.Fact;
        node.ComparisonOperator = operands.Operator;
        node.ScopeSellerId = operands.SellerId;
        node.ReferenceCodes = operands.Codes?.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        node.PaymentMethodIds = operands.PaymentMethodIds?.OrderBy(x => x).ToArray();
        return node;
    }

    public static PromotionConditionNode CreateQualifyingQuantity(Guid id, Guid versionId,
        PromotionConditionNode parent, int sortOrder, PromotionQualifyingQuantityOperands operands, DateTimeOffset now)
    {
        if (parent is null || operands is null) Reject();
        operands!.RequireValid();
        var node = Create(id, versionId, parent, sortOrder, now);
        node.NodeKind = "predicate";
        node.PredicateFamily = "qualifying_quantity";
        node.PredicateFact = "qualifying_quantity";
        node.ReferenceKind = operands.ReferenceKind;
        node.ComparisonOperator = operands.Operator;
        node.ValueAmount = operands.Value;
        node.ValueAmountUpper = operands.UpperValue;
        return node;
    }

    public static bool IsTargetFact(string fact) => fact is
        "offer_id" or "product_id" or "variant_id" or "brand_id" or "category_id" or "seller_party_id";

    private static bool IsTargetOperator(string fact, string op) =>
        fact == "offer_id" ? op is "in" or "not_in" or "all_of" : op is "eq" or "neq" or "in" or "not_in";

    private static PromotionConditionNode Create(
        Guid id, Guid versionId, PromotionConditionNode? parent, int sortOrder, DateTimeOffset now)
    {
        if (id == Guid.Empty || versionId == Guid.Empty || sortOrder < 0
            || (parent is null && sortOrder != 0)
            || (parent is not null && (parent.PromotionVersionId != versionId || parent.NodeKind != "group"
                || parent.Depth >= 8 || parent.NodeId == id))) Reject();

        return new PromotionConditionNode
        {
            NodeId = id, PromotionVersionId = versionId, ParentNodeId = parent?.NodeId,
            ParentDepth = parent?.Depth, Depth = (short)(parent is null ? 1 : parent.Depth + 1),
            SortOrder = sortOrder, CreatedAt = now
        };
    }

    /// <summary>NOT is unary; an incomplete draft may have zero children.</summary>
    public void RequireAppendChild(bool hasExistingChild)
    {
        if (NodeKind != "group" || (GroupOperator == "not" && hasExistingChild)) Reject();
    }

    public void RequireMembershipCount(int resultingCount)
    {
        // صفر فقط به‌عنوان پیش‌نویس ناقص مجاز است؛ انتشار در این مرحله وجود ندارد.
        if (!IsMembershipPredicate || resultingCount < 0 || (PredicateFamily == "target" && IsSingleton && resultingCount > 1)) Reject();
    }

    /// <summary>تغییر تعداد با تفاضل اعضای واقعاً اضافه/حذف‌شده، نه تعداد درخواست خام.</summary>
    public void ApplyMembershipDelta(int added, int removed)
    {
        if (added < 0 || removed < 0 || removed > MemberCount || added > int.MaxValue - (MemberCount - removed))
            Reject();
        var resulting = MemberCount - removed + added;
        RequireMembershipCount(resulting);
        MemberCount = resulting;
    }

    private static void Reject() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
