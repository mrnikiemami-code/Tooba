using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignConditionSemanticFingerprintTests
{
    [Fact]
    public void Reidentified_typed_tree_is_stable_but_members_price_and_quantity_are_material()
    {
        var product = Guid.NewGuid();
        var member = Guid.NewGuid().ToString("D");
        string Read(string membership, decimal price, int quantity)
        {
            var version = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", now);
            var reference = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0, "product_id", "in", false, now);
            var sale = PromotionConditionNode.CreateSalePrice(Guid.NewGuid(), version, root, 1,
                new PromotionSalePriceOperands("gte", price, null, "IRR"), "IRR", now);
            var operands = new PromotionProductQuantityOperands([new PromotionProductQuantity(product, quantity)]);
            var minimum = PromotionConditionNode.CreateProductQuantities(Guid.NewGuid(), version, root, 2, operands, now);
            return CampaignConditionSemanticFingerprint.Compute([minimum, root, sale, reference],
                new Dictionary<Guid, string> { [reference.NodeId] = membership },
                new Dictionary<Guid, PromotionProductQuantityOperands> { [minimum.NodeId] = operands });
        }
        var original = Read(member, 2.5000m, 3);
        Assert.Equal(original, Read(member, 2.5m, 3));
        Assert.NotEqual(original, Read(Guid.NewGuid().ToString("D"), 2.5m, 3));
        Assert.NotEqual(original, Read(member, 2.5001m, 3));
        Assert.NotEqual(original, Read(member, 2.5m, 4));
    }
}
