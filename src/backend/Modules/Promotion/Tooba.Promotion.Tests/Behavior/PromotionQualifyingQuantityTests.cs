using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionQualifyingQuantityTests
{
    [Fact]
    public void Qualifying_quantity_uses_large_server_owned_product_or_variant_membership()
    {
        var now = DateTimeOffset.UnixEpoch;
        var version = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", now);
        foreach (var kind in new[] { "product_id", "variant_id" })
        {
            var node = PromotionConditionNode.CreateQualifyingQuantity(Guid.NewGuid(), version, root, 0,
                new PromotionQualifyingQuantityOperands(kind, "eq", 10m), now);
            Assert.True(node.IsMembershipPredicate);
            Assert.Equal(kind, node.MembershipReferenceFact);
            var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, now);
            set.ApplyDelta(1, 200, 0);
            node.ApplyMembershipDelta(200, 0);
            Assert.Equal(200, node.MemberCount);
            Assert.Equal(200, set.MemberCount);
            Assert.NotNull(PromotionConditionMember.Create(set, Guid.NewGuid()));
            set.ApplyDelta(2, 200, 0);
            node.ApplyMembershipDelta(200, 0);
            Assert.Equal(400, node.MemberCount);
            Assert.Equal(400, set.MemberCount);
        }
    }

    [Fact]
    public void Qualifying_quantity_rejects_invalid_reference_kind_operator_and_ranges()
    {
        PromotionQualifyingQuantityOperands[] values =
        [
            new("offer_id", "gte", 1),
            new("product_id", "in", 1),
            new("variant_id", "between", 10, 9),
            new("variant_id", "between", 10, null),
            new("product_id", "eq", -1),
            new("product_id", "eq", 1, 2),
        ];
        foreach (var value in values)
            Assert.Throws<ContractOperationException>(() => value.RequireValid());
    }

    [Fact]
    public void Qualifying_quantity_remains_distinct_from_cart_total_quantity()
    {
        var now = DateTimeOffset.UnixEpoch;
        var version = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", now);
        var node = PromotionConditionNode.CreateQualifyingQuantity(Guid.NewGuid(), version, root, 0,
            new PromotionQualifyingQuantityOperands("product_id", "gte", 10), now);
        Assert.Equal("qualifying_quantity", node.PredicateFact);
        Assert.Equal("product_id", node.MembershipReferenceFact);
        Assert.NotEqual("cart_quantity", node.PredicateFact);
    }
}
