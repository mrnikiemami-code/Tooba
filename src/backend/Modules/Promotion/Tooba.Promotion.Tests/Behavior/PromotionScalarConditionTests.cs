using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionScalarConditionTests
{
    [Fact]
    public void All_eight_scalar_facts_have_typed_operands_and_no_memberships()
    {
        var now = DateTimeOffset.UnixEpoch;
        var version = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", now);
        var cases = new PromotionScalarOperands[]
        {
            new("first_purchase", "exists"),
            new("history_order_count", "gte", Value: 3, HistoryWindow: "days", WindowDays: 30),
            new("history_purchase_amount", "between", Value: 10, UpperValue: 20, Currency: "USD", HistoryWindow: "all"),
            new("cart_amount", "gt", Value: 300000, Currency: "IRR"),
            new("cart_line_count", "eq", Value: 2),
            new("cart_quantity", "lte", Value: 3.125m),
            new("cart_weight", "between", Value: 1, UpperValue: 2, Unit: "kg"),
            new("clock_range", "between", TimeFrom: new TimeOnly(22, 0), TimeTo: new TimeOnly(2, 0))
        };
        for (int i = 0; i < cases.Length; i++)
        {
            var operand = cases[i];
            var node = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, i, operand, now);
            Assert.Equal(operand.Fact, node.PredicateFact);
            Assert.Equal(operand.Operator, node.ComparisonOperator);
            Assert.Equal(operand.Value, node.ValueAmount);
            Assert.Equal(operand.TimeTo, node.ValueTimeTo);
            Assert.Equal(0, node.MemberCount);
            Assert.False(node.IsDirectTarget);
            Assert.Throws<ContractOperationException>(() => node.ApplyMembershipDelta(1, 0));
        }
    }

    [Fact]
    public void Sale_price_is_distinct_from_cart_amount_and_memberships()
    {
        var version = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", now);
        var node = PromotionConditionNode.CreateSalePrice(Guid.NewGuid(), version, root, 0,
            new PromotionSalePriceOperands("between", 12.25m, 20.125m, "USD"), "USD", now);
        Assert.Equal(PromotionConditionNode.SalePriceFamily, node.PredicateFamily);
        Assert.Equal(PromotionConditionNode.SalePriceFact, node.PredicateFact);
        Assert.Equal(12.25m, node.ValueAmount);
        Assert.Equal(20.125m, node.ValueAmountUpper);
        Assert.Equal("USD", node.ValueCurrency);
        Assert.False(node.IsMembershipPredicate);
        Assert.Throws<ContractOperationException>(() => node.ApplyMembershipDelta(1, 0));
        Assert.Throws<ContractOperationException>(() => PromotionConditionNode.CreateSalePrice(Guid.NewGuid(),
            version, root, 1, new PromotionSalePriceOperands("eq", 1, null, "USD"), "IRR", now));
    }

    [Fact]
    public void Sale_price_wire_never_rounds_long_decimal_operands()
    {
        var input = new PromotionSalePriceTerm("eq", "999999999999999.9999", null, "USD");
        Assert.Equal(input, PromotionSalePriceTerm.FromDomain(input.ToDomain()));
        Assert.Throws<ContractOperationException>(() =>
            new PromotionSalePriceTerm("eq", "1.00000000000000000000000000001", null, "USD").ToDomain());
        Assert.Throws<ContractOperationException>(() =>
            new PromotionSalePriceTerm("eq", "1", "1", "USD").ToDomain());
    }

    [Fact]
    public void Invalid_shapes_fail_closed_without_implicit_values_or_currency()
    {
        var cases = new PromotionScalarOperands[]
        {
            new("unknown", "eq", Value: 1),
            new("first_purchase", "neq"),
            new("first_purchase", "exists", SellerId: Guid.Empty),
            new("history_order_count", "eq", Value: 1.5m, HistoryWindow: "all"),
            new("history_order_count", "eq", Value: 1, HistoryWindow: "days", WindowDays: 0),
            new("history_purchase_amount", "eq", Value: 1, Currency: "USD", HistoryWindow: "dates",
                DateFrom: new DateOnly(2026, 12, 2), DateTo: new DateOnly(2026, 12, 1)),
            new("cart_amount", "eq", Value: 1),
            new("cart_amount", "eq", Value: 1, Currency: "usd"),
            new("cart_quantity", "eq", Value: -1),
            new("cart_quantity", "eq", Value: 0.00001m),
            new("cart_quantity", "between", Value: 2, UpperValue: 1),
            new("cart_quantity", "eq", Value: 2, UpperValue: 3),
            new("cart_weight", "eq", Value: 1, Unit: "lb"),
            new("clock_range", "between", SellerId: Guid.NewGuid(), TimeFrom: new TimeOnly(1,0), TimeTo: new TimeOnly(2,0)),
            new("clock_range", "between", TimeFrom: new TimeOnly(1,0,30), TimeTo: new TimeOnly(2,0))
        };
        foreach (var item in cases)
            Assert.Equal(PromotionErrorCodes.CampaignValidation,
                Assert.Throws<ContractOperationException>(() => item.RequireValid()).Code);
    }
}
