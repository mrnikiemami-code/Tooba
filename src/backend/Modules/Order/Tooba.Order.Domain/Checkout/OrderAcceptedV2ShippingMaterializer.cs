using Tooba.BuildingBlocks;

namespace Tooba.Order.Domain.Checkout;

/// <summary>Dedicated V2 group factory. Legacy Materialize continues to require its own original
/// all-line rule and charge semantics. V2 explicitly accounts for non-shippable lines and identified
/// gift/bundle destinations without rewriting owner evidence or using an unproved no-group fallback.</summary>
public static class OrderAcceptedV2ShippingMaterializer
{
    public static OrderAcceptedV2ShippingResult Materialize(Guid checkoutId, string currency, int currencyScale,
        IReadOnlyList<OrderAcceptedV2ShippingMaterial> materials,
        IReadOnlyDictionary<Guid, Guid> sellerByOrderLine, IReadOnlyDictionary<Guid, Guid> sellerOrderByParty,
        IReadOnlyList<Guid> nonShippableOrderLineIds, DateTimeOffset now)
    {
        if (checkoutId == Guid.Empty || string.IsNullOrWhiteSpace(currency) || currencyScale is < 0 or > 4
            || materials is null || sellerByOrderLine is null || sellerOrderByParty is null
            || nonShippableOrderLineIds is null || sellerByOrderLine.Count == 0)
            throw new ContractOperationException("order.v2.material.invalid");
        var groups = new List<OrderShippingGroup>(materials.Count);
        var groupIds = new HashSet<Guid>();
        var assigned = new HashSet<Guid>();
        decimal net = 0;
        foreach (var material in materials)
        {
            if (material?.OriginalPlan is not { AcceptedEvidence: not null } plan
                || plan.ShippingGroupId == Guid.Empty || !groupIds.Add(plan.ShippingGroupId)
                || plan.Currency != currency || !sellerOrderByParty.TryGetValue(plan.SellerPartyId, out var sellerOrder)
                || material.OrderLineIds is not { Count: > 0 })
                throw new ContractOperationException("order.v2.material.invalid");
            var customerNet = OrderAcceptedV2Amounts.Money(material.NetMinor, currencyScale);
            if (customerNet > plan.ShippingCharge)
                throw new ContractOperationException("order.v2.material.invalid");
            var group = OrderShippingGroup.Create(plan, checkoutId, sellerOrder, now);
            foreach (var id in material.OrderLineIds)
            {
                if (!sellerByOrderLine.TryGetValue(id, out var seller) || seller != plan.SellerPartyId || !assigned.Add(id))
                    throw new ContractOperationException(OrderShippingGroupFault.DuplicateLineMembership);
                group.AddLine(id);
            }
            groups.Add(group);
            net = checked(net + customerNet);
        }
        foreach (var id in nonShippableOrderLineIds)
            if (!sellerByOrderLine.ContainsKey(id) || !assigned.Add(id))
                throw new ContractOperationException(OrderShippingGroupFault.DuplicateLineMembership);
        if (assigned.Count != sellerByOrderLine.Count)
            throw new ContractOperationException(OrderShippingGroupFault.MissingLineMembership);
        return new(groups.AsReadOnly(), net);
    }
}
