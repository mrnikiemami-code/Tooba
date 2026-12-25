using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class StoredScopeMatcherTests
{
    private static PromotionStoredScopeSelector Leaf(string field, string op, Guid id) =>
        new("leaf", null, field, op, id, null, null);
    private static PromotionStoredScopeSelector Group(string op, params PromotionStoredScopeSelector[] children) =>
        new("group", op, null, null, null, null, children);
    private static StoredScopeCandidate Candidate(params Guid[] categories) =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(), categories);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Category_conjunction_preserves_intersection_or_boolean_fallback(bool overlap)
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var x = Guid.NewGuid();
        var y = Guid.NewGuid();
        var common = Guid.NewGuid();
        var probe = new Probe(new()
        {
            [a] = overlap ? new HashSet<Guid> { x, common } : new HashSet<Guid> { x },
            [b] = overlap ? new HashSet<Guid> { y, common } : new HashSet<Guid> { y },
        });
        var matcher = await StoredScopeMatcher.PrepareAsync(Group("all", Leaf("category", "any", a),
            Leaf("category", "any", b)), probe, "IR", "IRR", default);
        Assert.Equal(!overlap, matcher.Matches(Candidate(x, y), await probe.ReadMatchesAsync([x, y], default)));
        Assert.False(matcher.Matches(Candidate(x), await probe.ReadMatchesAsync([x], default)));
        Assert.Equal(overlap, matcher.Matches(Candidate(common), await probe.ReadMatchesAsync([common], default)));
    }

    [Fact]
    public async Task Null_brand_context_and_not_keep_existing_dynamic_semantics()
    {
        var set = Guid.NewGuid();
        var category = Guid.NewGuid();
        var probe = new Probe(new() { [set] = new HashSet<Guid> { category } });
        var negativeBrand = Leaf("brand", "none", set);
        var context = new PromotionStoredScopeSelector("leaf", null, "currency", "eq", null, ["IRR"], null);
        var conjunction = await StoredScopeMatcher.PrepareAsync(Group("all", negativeBrand, context), probe, "IR", "IRR", default);
        var general = await StoredScopeMatcher.PrepareAsync(Group("any", negativeBrand, Group("not", context)),
            probe, "IR", "IRR", default);
        var matches = await probe.ReadMatchesAsync([], default);
        Assert.True(conjunction.Matches(Candidate(), matches));
        Assert.False(general.Matches(Candidate(), matches));
        var not = await StoredScopeMatcher.PrepareAsync(Group("not", Leaf("category", "any", set)), probe, "IR", "IRR", default);
        Assert.True(not.Matches(Candidate(), matches));
        Assert.False(not.Matches(Candidate(category), await probe.ReadMatchesAsync([category], default)));
    }

    private static PromotionStoredScopeSelector Price(string op, decimal threshold, decimal? upper = null, string currency = "IRR") =>
        new("leaf", null, "salePrice", op, null, null, null, new PromotionSalePriceOperands(op, threshold, upper, currency));

    [Theory]
    [InlineData("eq", true)]
    [InlineData("ne", false)]
    [InlineData("gt", false)]
    [InlineData("gte", true)]
    [InlineData("lt", false)]
    [InlineData("lte", true)]
    [InlineData("between", true)]
    public async Task Sale_price_uses_exact_canonical_threshold(string op, bool expected)
    {
        var probe = new Probe(new());
        var matcher = await StoredScopeMatcher.PrepareAsync(Group("all", Price(op, 12.25m,
            op == "between" ? 12.5m : null)), probe, "IR", "IRR", default);
        Assert.Equal(expected, matcher.Matches(Candidate() with { SalePrice = 12.25m, SalePriceCurrency = "IRR" },
            await probe.ReadMatchesAsync([], default)));
    }

    [Fact]
    public async Task Nested_price_never_widens_on_invalid_operands_or_missing_price()
    {
        var probe = new Probe(new());
        var currency = new PromotionStoredScopeSelector("leaf", null, "currency", "eq", null, ["IRR"], null);
        foreach (var invalid in new[] { Price("eq", 5, 6), Price("between", 6, 5), Price("gt", 5, currency: "USD"),
                     Price("gt", 0.00001m) })
            await Assert.ThrowsAsync<ContractOperationException>(() => StoredScopeMatcher.PrepareAsync(
                Group("any", currency, Group("not", invalid)), probe, "IR", "IRR", default));
        var matcher = await StoredScopeMatcher.PrepareAsync(Group("any", currency, Group("not", Price("gte", 20))),
            probe, "IR", "IRR", default);
        var matches = await probe.ReadMatchesAsync([], default);
        Assert.Throws<ContractOperationException>(() => matcher.Matches(Candidate(), matches));
        Assert.Throws<ContractOperationException>(() => matcher.Matches(Candidate() with
            { SalePrice = 10, SalePriceCurrency = "USD" }, matches));
        Assert.True(matcher.Matches(Candidate() with { SalePrice = 10, SalePriceCurrency = "IRR" }, matches));
    }

    [Fact]
    public async Task Nested_price_boolean_uses_actual_price()
    {
        var probe = new Probe(new());
        var matcher = await StoredScopeMatcher.PrepareAsync(Group("not", Group("any", Price("lt", 10),
            Price("gt", 20))), probe, "IR", "IRR", default);
        var matches = await probe.ReadMatchesAsync([], default);
        Assert.True(matcher.Matches(Candidate() with { SalePrice = 10, SalePriceCurrency = "IRR" }, matches));
        Assert.True(matcher.Matches(Candidate() with { SalePrice = 20, SalePriceCurrency = "IRR" }, matches));
        Assert.False(matcher.Matches(Candidate() with { SalePrice = 21, SalePriceCurrency = "IRR" }, matches));
    }

    private static PromotionItemScopeSelector InitialPrice(string op, string? from, string? to = null, string currency = "IRR") =>
        new("leaf", null, "salePrice", op, [], from, to, currency, null);

    [Theory]
    [InlineData("lt")]
    [InlineData("lte")]
    public void Unary_ui_threshold_and_legacy_to_normalize_to_same_operand(string op)
    {
        Assert.True(ItemScopeResolver.TryReadSalePrice(InitialPrice(op, "12.25"), "IRR", out var ui));
        Assert.True(ItemScopeResolver.TryReadSalePrice(InitialPrice(op, null, "12.25"), "IRR", out var legacy));
        Assert.Equal(ui, legacy);
        Assert.Equal(12.25m, ui!.Threshold);
        Assert.False(ItemScopeResolver.TryReadSalePrice(InitialPrice(op, "12.25", "12.25"), "IRR", out _));
    }

    [Fact]
    public void Initial_selector_invalid_leaf_is_rejected_before_evaluation()
    {
        var valid = InitialPrice("gte", "1");
        var bad = InitialPrice("gte", "1", currency: "USD");
        PromotionItemScopeSelector Not(PromotionItemScopeSelector child) =>
            new("group", "not", null, null, null, null, null, null, [child]);
        PromotionItemScopeSelector Any(params PromotionItemScopeSelector[] children) =>
            new("group", "any", null, null, null, null, null, null, children);
        Assert.True(ItemScopeResolver.ValidateDynamicSelector(Any(valid, Not(InitialPrice("between", "1", "2"))), "IRR", out var price));
        Assert.True(price);
        Assert.False(ItemScopeResolver.ValidateDynamicSelector(Any(valid, Not(bad)), "IRR", out _));
        Assert.False(ItemScopeResolver.ValidateDynamicSelector(Any(valid, Not(new("leaf", null, "unknown", "eq", ["x"], null, null, null, null))), "IRR", out _));
        Assert.False(ItemScopeResolver.ValidateDynamicSelector(Any(valid, Not(InitialPrice("between", "2", "1"))), "IRR", out _));
    }

    private sealed class Probe(Dictionary<Guid, HashSet<Guid>> sets) : IPromotionStoredScopeProbe
    {
        public Task<bool> HasIntersectionAsync(IReadOnlyList<Guid> selectionSetIds, CancellationToken token) =>
            Task.FromResult(sets[selectionSetIds[0]].Any(id => selectionSetIds.All(set => sets[set].Contains(id))));

        public Task<IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>> ReadMatchesAsync(
            IReadOnlyCollection<Guid> candidateIds, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>>(sets.ToDictionary(
                entry => entry.Key, entry => (IReadOnlySet<Guid>)entry.Value.Intersect(candidateIds).ToHashSet()));
    }
}
