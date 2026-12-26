using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerTargetTreeTests
{
    [Fact]
    public void Direct_criterion_is_bound_to_persisted_side_and_kind()
    {
        var include = Guid.NewGuid();
        var exclude = Guid.NewGuid();
        var direct = Guid.NewGuid();
        var group = Guid.NewGuid();
        var definition = new CampaignCustomerTreeDefinition("selected",
        [
            new(include, null, "include", 0, "group", "all"),
            new(exclude, null, "exclude", 0, "group", "any"),
            new(direct, include, "include", 0, "direct_customer", "in"),
            new(group, exclude, "exclude", 0, "customer_group", "in")
        ]);
        var tree = CampaignCustomerTargetTree.Create(Guid.NewGuid(), definition);
        tree.RequireDirectCriterion("include", direct);
        var newCriterion = Guid.NewGuid();
        tree.RequireEditableDirectCriterion("include", newCriterion);
        Assert.Throws<ContractOperationException>(() => tree.RequireDirectCriterion("include", newCriterion));
        Assert.Throws<ContractOperationException>(() => tree.RequireEditableDirectCriterion("exclude", direct));
        Assert.Throws<ContractOperationException>(() => tree.RequireEditableDirectCriterion("exclude", group));
        Assert.Throws<ContractOperationException>(() => tree.RequireDirectCriterion("exclude", direct));
        Assert.Throws<ContractOperationException>(() => tree.RequireDirectCriterion("exclude", group));
        Assert.Throws<ContractOperationException>(() => tree.RequireDirectCriterion("include", Guid.NewGuid()));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerTargetTree.Validate(definition with
        {
            Nodes = definition.Nodes.Select(n => n.Id == direct ? n with { ParentId = exclude } : n).ToArray()
        }));
    }
}
