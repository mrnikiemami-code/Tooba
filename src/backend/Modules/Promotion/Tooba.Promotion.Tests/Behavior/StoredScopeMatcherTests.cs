using Tooba.Promotion.Application.Promotions.Ports;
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
