using Tooba.BuildingBlocks;
using Tooba.Order.Domain;
using Tooba.Order.Domain.Checkout;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderAcceptedV2AggregateTests
{
    [Fact]
    public void V2_aggregate_keeps_original_minor_allocation_and_separates_owner_shipping_from_customer_net()
    {
        var at = ShippingGroupAcceptedEvidenceTests.Now;
        var checkout = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var sellerOrder = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var facts = new OrderAcceptedV2LineFacts(lineId, sellerOrder, seller,
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false, false,
            Guid.NewGuid(), "piece", "piece", 0, 3, 1,
            33.5m, "IRR", 0, 101, 1, 100, Guid.NewGuid(), "Taxable", 9m, 9, 0,
            Guid.NewGuid(), null, true, 7, "fixture-owner-policy", "fixture-owner", at);
        var line = OrderLine.FromAcceptedV2(facts);
        var order = SellerOrder.Open(checkout, seller, "fixture-1", OrderMode.OnlinePurchase,
            "IRR", [line], QuantityRoundingMode.Nearest, 0);
        Assert.Equal(lineId, line.LineId);
        Assert.Equal(101m, line.LineTotalSnapshot); // not 33.5 * 3 = 100.5
        Assert.Equal(100m, line.PostDiscountTaxExclusiveSnapshot);
        Assert.Equal(109m, order.GrandTotalSnapshot);
        var date = DateOnly.FromDateTime(at.UtcDateTime).AddDays(2);
        var groupId = Guid.NewGuid();
        var evidence = ShippingGroupAcceptedEvidenceTests.Evidence(Guid.NewGuid(), Guid.NewGuid(), 20m, 0m,
            owner: ShippingGroupOwner.Marketplace());
        var plan = new OrderShippingGroupPlan(groupId, seller, "post:standard", null, null, "fixture", null,
            20m, "IRR", date, date, "09:00-17:00", 2, [Guid.NewGuid()], evidence);
        var mapped = OrderAcceptedV2ShippingMaterializer.Materialize(checkout, "IRR", 0,
            [new(plan, [lineId], 10)], new Dictionary<Guid, Guid> { [lineId] = seller },
            new Dictionary<Guid, Guid> { [seller] = sellerOrder }, [], at);
        var accepted = new OrderAcceptedV2CheckoutFacts(checkout, "fixture-v2", Guid.NewGuid(), OrderMode.OnlinePurchase,
            Guid.NewGuid(), Guid.NewGuid(), "IR", "IRR", default, 0, 119, at,
            "fixture", "", "", "", "", "", "", "", "");
        var result = CheckoutGroup.SubmitAcceptedV2(accepted, [order], mapped);
        Assert.Equal(10m, result.ShippingAmount);
        Assert.Equal(20m, Assert.Single(result.ShippingGroups).ShippingChargeSnapshot);
        Assert.Equal(20m, result.ShippingGroups[0].AcceptedEvidence!.PayableAtCheckoutAmount);
        Assert.Throws<ContractOperationException>(() => CheckoutGroup.SubmitAcceptedV2(
            accepted with { AcceptedPayableMinor = 129 }, [order], mapped));
    }
}
