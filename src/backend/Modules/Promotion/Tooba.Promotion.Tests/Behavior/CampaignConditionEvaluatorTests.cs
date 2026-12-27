using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignConditionEvaluatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private readonly Guid version = Guid.NewGuid();
    private readonly EligibilityPurchase a = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), 10, 110, 1100, 100, Guid.NewGuid());
    private readonly EligibilityPurchase b = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), 20, 90, 1800, 200, Guid.NewGuid());

    private PromotionConditionNode Root(string op = "all") =>
        PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, op, Now);

    private EligibilityFacts Facts() => new("IR", "IRR", Now, true, [a, b],
        new Dictionary<Guid, IReadOnlySet<Guid>>(), new Dictionary<Guid, PromotionProductQuantityOperands>(),
        new Dictionary<Guid, EligibilityHistory>(), new Dictionary<Guid, IReadOnlySet<string>>(), null);

    [Fact]
    public void Brand_and_price_must_match_the_same_line()
    {
        var root = Root();
        var brand = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0,
            "brand_id", "eq", false, Now);
        brand.ApplyMembershipDelta(1, 0);
        var price = PromotionConditionNode.CreateSalePrice(Guid.NewGuid(), version, root, 1,
            new PromotionSalePriceOperands("lte", 100, null, "IRR"), "IRR", Now);
        var facts = Facts() with { Members = new Dictionary<Guid, IReadOnlySet<Guid>>
            { [brand.NodeId] = new HashSet<Guid> { a.BrandId!.Value } } };
        Assert.False(CampaignConditionEvaluator.Evaluate(version, [root, brand, price], facts).Eligible);
        var changed = facts with { Purchases = [a with { SalePrice = 100 }, b] };
        Assert.Equal(a.LineId, Assert.Single(CampaignConditionEvaluator.Evaluate(version, [root, brand, price], changed).LineIds));
    }

    [Theory]
    [InlineData(11, 19, false)]
    [InlineData(10, 20, true)]
    public void Independent_minimums_survive_split_lines(int first, int second, bool expected)
    {
        var root = Root();
        var required = new PromotionProductQuantityOperands([new(a.ProductId, first), new(b.ProductId, second)]);
        var node = PromotionConditionNode.CreateProductQuantities(Guid.NewGuid(), version, root, 0, required, Now);
        var facts = Facts() with {
            Purchases = [a with { Quantity = 4 }, a with { LineId = Guid.NewGuid(), Quantity = 6 }, b],
            Minimums = new Dictionary<Guid, PromotionProductQuantityOperands> { [node.NodeId] = required }
        };
        Assert.Equal<bool?>(expected, CampaignConditionEvaluator.Evaluate(version, [root, node], facts).Eligible);
    }

    [Fact]
    public void Missing_history_stays_unknown_under_negation()
    {
        var root = Root("not");
        var node = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new PromotionScalarOperands("first_purchase", "exists"), Now);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [root, node], Facts()).Eligible);
        var known = Facts() with { History = new Dictionary<Guid, EligibilityHistory> { [node.NodeId] = new(0, null) } };
        Assert.False(CampaignConditionEvaluator.Evaluate(version, [root, node], known).Eligible);
    }

    [Theory]
    [InlineData(22, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(12, false)]
    public void Overnight_interval_is_half_open(int hour, bool expected)
    {
        var root = Root();
        var node = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new PromotionScalarOperands("clock_range", "between", TimeFrom: new TimeOnly(22, 0), TimeTo: new TimeOnly(2, 0)), Now);
        Assert.Equal<bool?>(expected, CampaignConditionEvaluator.Evaluate(version, [root, node],
            Facts() with { LocalTime = Now.AddHours(hour) }).Eligible);
    }
}
