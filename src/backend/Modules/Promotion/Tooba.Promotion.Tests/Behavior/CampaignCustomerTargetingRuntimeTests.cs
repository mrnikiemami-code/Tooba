using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.CustomerAudience;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// Behavior lock for runtime typed membership targeting. Membership is proven by the owner contract one
/// buyer at a time; a missing identity or owner outage is a typed fault and never a silent match.
/// Direct-customer leaves carry no membership fact here, so a typed tree without a typed match excludes.
/// </summary>
public sealed class CampaignCustomerTargetingRuntimeTests
{
    private static readonly Guid Buyer = Guid.Parse("01a030d1-40cb-7000-b000-6d31739956c5");

    private static CampaignCustomerTreeNode GroupNode(Guid? id, Guid? parent, string side, int order, string op) =>
        new(id ?? Guid.NewGuid(), parent, side, order, "group", op);

    private static CampaignCustomerTreeNode Leaf(Guid id, Guid parent, string side, int order, string kind) =>
        new(id, parent, side, order, kind, "in");

    /// <summary>Include root holds <paramref name="include"/>; exclude root holds <paramref name="excludes"/>.</summary>
    private static CampaignCustomerTreeDefinition Tree(CampaignCustomerTreeNode include, params CampaignCustomerTreeNode[] excludes)
    {
        var includeRoot = GroupNode(null, null, "include", 0, "all");
        var excludeRoot = GroupNode(null, null, "exclude", 0, "any");
        return new CampaignCustomerTreeDefinition("selected",
        [
            includeRoot,
            excludeRoot,
            include with { ParentId = includeRoot.Id },
            .. excludes.Select(n => n with { ParentId = excludeRoot.Id })
        ]);
    }

    private static Task<bool> EvaluateAsync(CampaignCustomerTreeDefinition definition, PromotionEligibilityFacts facts,
        ICustomerAudienceMembershipEligibility membership)
    {
        var campaign = Guid.NewGuid();
        var policy = new CampaignCustomerEligibilityPolicy(
            new Dictionary<Guid, Guid>(),
            new Dictionary<Guid, CampaignCustomerTargeting> { [campaign] = new(definition, true) },
            membership, new Dictionary<Guid, AudienceScope> { [campaign] = new("tenant", "IR", null) });
        return policy.MatchesCustomerAsync(campaign, facts.CustomerPartyId ?? Guid.Empty, facts, default);
    }

    private static PromotionEligibilityFacts Facts(Guid? buyer = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(), "IR", "Marketplace", "IRR", buyer ?? Buyer, null, 1m, 1_000m, null);

    [Fact]
    public void Persisted_tree_reopens_camel_case_json_with_tuple_contract()
    {
        var includeRoot = Guid.NewGuid();
        var excludeRoot = Guid.NewGuid();
        var level = Guid.NewGuid();
        var group = Guid.NewGuid();
        var definition = new CampaignCustomerTreeDefinition("selected",
        [
            GroupNode(includeRoot, null, "include", 0, "all"),
            GroupNode(excludeRoot, null, "exclude", 0, "any"),
            Leaf(level, includeRoot, "include", 0, "membership_level"),
            Leaf(group, excludeRoot, "exclude", 0, "customer_group")
        ]);
        var json = CampaignCustomerTargetTree.Create(Guid.NewGuid(), definition).DefinitionJson;
        Assert.Contains("\"parentId\"", json, StringComparison.Ordinal);
        Assert.Contains("\"sortOrder\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Item1", json, StringComparison.Ordinal);
        var reopened = JsonSerializer.Deserialize<CampaignCustomerTreeDefinition>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(level, reopened.Nodes.Single(n => n.Kind == "membership_level").Id);
        Assert.Equal("exclude", reopened.Nodes.Single(n => n.Kind == "customer_group").Side);
    }

    [Fact]
    public async Task Effective_level_membership_includes_the_buyer()
    {
        var include = Guid.NewGuid();
        var tree = Tree(Leaf(include, Guid.Empty, "include", 0, "membership_level"));
        var facts = Facts();

        Assert.True(await EvaluateAsync(tree, facts, new FakeMembership(new Dictionary<Guid, bool> { [include] = true })));
        Assert.False(await EvaluateAsync(tree, facts, new FakeMembership(new Dictionary<Guid, bool> { [include] = false })));
    }

    [Fact]
    public async Task Multiple_groups_follow_all_any_and_not_operators()
    {
        var g1 = Guid.NewGuid();
        var g2 = Guid.NewGuid();
        var includeRoot = Guid.NewGuid();
        var excludeRoot = Guid.NewGuid();
        var all = new CampaignCustomerTreeDefinition("selected",
        [
            GroupNode(includeRoot, null, "include", 0, "all"),
            GroupNode(excludeRoot, null, "exclude", 0, "any"),
            Leaf(g1, includeRoot, "include", 0, "customer_group"),
            Leaf(g2, includeRoot, "include", 1, "customer_group")
        ]);
        var any = all with
        {
            Nodes = all.Nodes.Select(n => n.Id == includeRoot ? n with { Operator = "any" } : n).ToArray()
        };
        var notGroup = Guid.NewGuid();
        var not = new CampaignCustomerTreeDefinition("selected",
        [
            GroupNode(includeRoot, null, "include", 0, "all"),
            GroupNode(excludeRoot, null, "exclude", 0, "any"),
            GroupNode(notGroup, includeRoot, "include", 0, "not"),
            Leaf(g1, notGroup, "include", 0, "customer_group")
        ]);

        Assert.False(await EvaluateAsync(all, Facts(), new FakeMembership(new Dictionary<Guid, bool> { [g1] = true, [g2] = false })));
        Assert.True(await EvaluateAsync(all, Facts(), new FakeMembership(new Dictionary<Guid, bool> { [g1] = true, [g2] = true })));
        Assert.True(await EvaluateAsync(any, Facts(), new FakeMembership(new Dictionary<Guid, bool> { [g1] = false, [g2] = true })));
        Assert.False(await EvaluateAsync(any, Facts(), new FakeMembership(new Dictionary<Guid, bool> { [g1] = false, [g2] = false })));
        Assert.True(await EvaluateAsync(not, Facts(), new FakeMembership(new Dictionary<Guid, bool> { [g1] = false })));
        Assert.False(await EvaluateAsync(not, Facts(), new FakeMembership(new Dictionary<Guid, bool> { [g1] = true })));
    }

    [Fact]
    public async Task Excluded_group_drops_an_otherwise_matching_buyer()
    {
        var include = Guid.NewGuid();
        var excluded = Guid.NewGuid();
        var tree = Tree(
            Leaf(include, Guid.Empty, "include", 0, "membership_level"),
            Leaf(excluded, Guid.Empty, "exclude", 0, "customer_group"));
        var facts = Facts();

        Assert.False(await EvaluateAsync(tree, facts,
            new FakeMembership(new Dictionary<Guid, bool> { [include] = true, [excluded] = true })));
        Assert.True(await EvaluateAsync(tree, facts,
            new FakeMembership(new Dictionary<Guid, bool> { [include] = true, [excluded] = false })));
    }

    [Fact]
    public async Task Missing_buyer_identity_is_a_typed_fault_and_never_matches()
    {
        var include = Guid.NewGuid();
        var tree = Tree(Leaf(include, Guid.Empty, "include", 0, "membership_level"));

        var ex = await Assert.ThrowsAsync<ContractOperationException>(() => EvaluateAsync(tree,
            Facts(buyer: Guid.Empty), new FakeMembership(new Dictionary<Guid, bool> { [include] = true })));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, ex.Code);
    }

    [Fact]
    public async Task Owner_outage_fails_closed_as_campaign_validation()
    {
        var include = Guid.NewGuid();
        var tree = Tree(Leaf(include, Guid.Empty, "include", 0, "membership_level"));

        var ex = await Assert.ThrowsAsync<ContractOperationException>(() => EvaluateAsync(tree, Facts(),
            new FakeMembership(new Dictionary<Guid, bool>(), throwOn: include)));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, ex.Code);
    }

    [Fact]
    public async Task Retired_or_out_of_scope_reference_is_not_a_match()
    {
        var include = Guid.NewGuid();
        var tree = Tree(Leaf(include, Guid.Empty, "include", 0, "membership_level"));

        Assert.False(await EvaluateAsync(tree, Facts(),
            new FakeMembership(new Dictionary<Guid, bool>(), errorOn: (include, CustomerAudienceErrorCodes.Retired))));
        Assert.False(await EvaluateAsync(tree, Facts(),
            new FakeMembership(new Dictionary<Guid, bool>(), errorOn: (include, CustomerAudienceErrorCodes.Missing))));
    }

    [Fact]
    public async Task Negative_leaf_never_inverts_an_invalid_reference()
    {
        var id = Guid.NewGuid();
        var tree = Tree(Leaf(id, Guid.Empty, "include", 0, "membership_level") with { Operator = "not_in" });
        Assert.True(await EvaluateAsync(tree, Facts(), new FakeMembership(new() { [id] = false })));
        Assert.False(await EvaluateAsync(tree, Facts(), new FakeMembership(new() { [id] = true })));
        Assert.False(await EvaluateAsync(tree, Facts(), new FakeMembership(new(), errorOn: (id, CustomerAudienceErrorCodes.Retired))));
    }

    [Fact]
    public async Task All_mode_ignores_hidden_include_but_applies_exclusions()
    {
        var include = Guid.NewGuid();
        var exclude = Guid.NewGuid();
        var tree = Tree(Leaf(include, Guid.Empty, "include", 0, "membership_level"),
            Leaf(exclude, Guid.Empty, "exclude", 0, "customer_group")) with { Mode = "all" };
        Assert.True(await EvaluateAsync(tree, Facts(), new FakeMembership(new() { [exclude] = false }, throwOn: include)));
        Assert.False(await EvaluateAsync(tree, Facts(), new FakeMembership(new() { [exclude] = true })));
    }

    [Fact]
    public async Task Direct_and_typed_membership_use_explicit_customer_identity_and_exclusions()
    {
        var campaign = Guid.NewGuid();
        var level = Guid.NewGuid();
        var direct = Guid.NewGuid();
        var tree = Tree(Leaf(level, Guid.Empty, "include", 0, "membership_level"),
            Leaf(direct, Guid.Empty, "exclude", 0, "direct_customer"));
        var excluded = true;
        var policy = new CampaignCustomerEligibilityPolicy(new Dictionary<Guid, Guid>(),
            new Dictionary<Guid, CampaignCustomerTargeting> { [campaign] = new(tree, true) },
            new FakeMembership(new() { [level] = true }),
            new Dictionary<Guid, AudienceScope> { [campaign] = new("tenant", "IR", null) },
            (c, n, buyer, _) => { Assert.Equal(campaign, c); Assert.Equal(direct, n.Id); Assert.Equal(Buyer, buyer); return Task.FromResult<bool?>(excluded); });
        await Assert.ThrowsAsync<ContractOperationException>(() => policy.MatchesAsync(campaign, Facts(), default));
        Assert.False(await policy.MatchesCustomerAsync(campaign, Buyer, Facts(), default));
        excluded = false;
        Assert.True(await policy.MatchesCustomerAsync(campaign, Buyer, Facts(), default));
    }

    [Fact]
    public async Task Unknown_authored_kind_fails_closed()
    {
        var includeRoot = Guid.NewGuid();
        var excludeRoot = Guid.NewGuid();
        var leaf = Guid.NewGuid();
        var definition = new CampaignCustomerTreeDefinition("selected",
        [
            GroupNode(includeRoot, null, "include", 0, "all"),
            GroupNode(excludeRoot, null, "exclude", 0, "any"),
            Leaf(leaf, includeRoot, "include", 0, "membership_level")
        ]);
        var campaign = Guid.NewGuid();
        var broken = new CampaignCustomerEligibilityPolicy(
            new Dictionary<Guid, Guid>(),
            new Dictionary<Guid, CampaignCustomerTargeting> {
                [campaign] = new(definition with
                {
                    Nodes = definition.Nodes.Select(n => n.Id == leaf ? n with { Kind = "membership" } : n).ToArray()
                }, true)
            },
            new FakeMembership(new Dictionary<Guid, bool> { [leaf] = true }), new Dictionary<Guid, AudienceScope> { [campaign] = new("tenant", "IR", null) });

        var ex = await Assert.ThrowsAsync<ContractOperationException>(() => broken.MatchesCustomerAsync(campaign, Buyer, Facts(), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, ex.Code);
    }

    private sealed class FakeMembership(Dictionary<Guid, bool> member, Guid? throwOn = null, (Guid, string)? errorOn = null)
        : ICustomerAudienceMembershipEligibility
    {
        public Task<bool?> ProbeAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId, Guid customerUserId,
            CancellationToken token)
        {
            if (throwOn == referenceId) throw new ContractOperationException(CustomerAudienceErrorCodes.Unavailable);
            if (errorOn is { } error && error.Item1 == referenceId)
                throw new ContractOperationException(error.Item2);
            return Task.FromResult<bool?>(member.TryGetValue(referenceId, out var value) && value);
        }
    }
}
