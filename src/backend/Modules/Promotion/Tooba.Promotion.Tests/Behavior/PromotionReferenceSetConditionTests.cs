using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionReferenceSetConditionTests
{
    [Fact]
    public void Five_reference_facts_keep_canonical_values_without_legacy_or_large_membership()
    {
        var now = DateTimeOffset.UnixEpoch;
        var version = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", now);
        PromotionReferenceSetOperands[] cases =
        [
            new("market", "in", ["retail", "wholesale"]),
            new("currency", "neq", ["IRR"]),
            new("shipping_method", "not_in", ["post:standard"], SellerId: Guid.NewGuid()),
            new("payment_method", "eq", PaymentMethodIds: [Guid.NewGuid()]),
            new("weekday", "in", ["thu", "fri"])
        ];
        for (int i = 0; i < cases.Length; i++)
        {
            var node = PromotionConditionNode.CreateReferenceSet(Guid.NewGuid(), version, root, i, cases[i], now);
            Assert.Equal(cases[i].Fact, node.PredicateFact);
            Assert.False(node.IsDirectTarget);
            Assert.Equal(0, node.MemberCount);
            Assert.Throws<ContractOperationException>(() => node.ApplyMembershipDelta(1, 0));
        }
    }

    [Fact]
    public void Empty_duplicate_mixed_and_illegal_scope_are_rejected()
    {
        PromotionReferenceSetOperands[] cases =
        [
            new("market", "in", []),
            new("currency", "eq", ["USD", "IRR"]),
            new("currency", "in", ["usd"]),
            new("currency", "in", ["USD", "USD"]),
            new("weekday", "in", ["unknown"]),
            new("weekday", "in", ["fri"], SellerId: Guid.NewGuid()),
            new("payment_method", "eq", PaymentMethodIds: [Guid.Empty]),
            new("payment_method", "eq", PaymentMethodIds: [Guid.NewGuid()], SellerId: Guid.NewGuid()),
            new("market", "in", ["retail"], PaymentMethodIds: [Guid.NewGuid()]),
            new("shipping_method", "all_of", ["post:standard"]),
            new("market", "in", Enumerable.Range(0, 201).Select(i => $"m{i}").ToArray())
        ];
        foreach (var value in cases) Assert.Throws<ContractOperationException>(() => value.RequireValid());
    }
}
