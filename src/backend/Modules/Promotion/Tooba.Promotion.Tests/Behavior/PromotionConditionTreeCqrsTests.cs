using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionConditionTreeCqrsTests
{
    private static readonly PromotionMembershipScope Scope = new(Guid.NewGuid(), Guid.NewGuid());
    private static readonly Guid Version = Guid.NewGuid();
    private static readonly Guid Parent = Guid.NewGuid();

    [Fact]
    public void Two_conditions_can_adopt_the_same_committed_source_without_sharing_identity()
    {
        var now = DateTimeOffset.UtcNow;
        var source = Guid.NewGuid();
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), Version, null, 0, "all", now);
        var first = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), Version, root, 0, "offer_id", "in", false, now);
        var second = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), Version, root, 1, "offer_id", "in", false, now);
        var a = PromotionConditionSelectionSet.Adopt(Guid.NewGuid(), source, first, 500_000, 7, now);
        var b = PromotionConditionSelectionSet.Adopt(Guid.NewGuid(), source, second, 500_000, 7, now);
        Assert.NotEqual(a.SelectionSetId, b.SelectionSetId);
        Assert.NotEqual(source, a.SelectionSetId);
        Assert.NotEqual(source, b.SelectionSetId);
        Assert.Equal(source, a.AdoptedItemScopeSetId);
        Assert.Equal(source, b.AdoptedItemScopeSetId);
        Assert.Equal(500_000, a.MemberCount);
        Assert.Equal(7L, a.Revision);
        a.ApplyDelta(7, 0, 1);
        Assert.Null(a.AdoptedItemScopeSetId);
        Assert.Equal(source, b.AdoptedItemScopeSetId);
        Assert.Equal(500_000, b.MemberCount);
    }

    [Fact]
    public void Product_minimums_are_distinct_typed_operands_not_aggregate_membership()
    {
        var now = DateTimeOffset.UtcNow;
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), Version, null, 0, "all", now);
        var rows = Enumerable.Range(1, 40).Select(i => new PromotionProductQuantity(Guid.NewGuid(), i)).ToArray();
        var valid = new PromotionProductQuantityOperands(rows);
        var node = PromotionConditionNode.CreateProductQuantities(Guid.NewGuid(), Version, root, 0, valid, now);
        var persisted = PromotionConditionProductQuantity.CreateRows(node, valid);
        Assert.Equal(40, persisted.Count);
        Assert.Equal("gte", node.ComparisonOperator);
        Assert.Null(node.ValueAmount);
        Assert.False(node.IsMembershipPredicate);
        Assert.All(persisted, row => Assert.Equal(rows.Single(x => x.ProductId == row.ProductId).RequiredQuantity, row.RequiredQuantity));
        foreach (var invalid in new[]
        {
            new PromotionProductQuantityOperands([]),
            new PromotionProductQuantityOperands(rows.Append(new(Guid.NewGuid(), 1)).ToArray()),
            new PromotionProductQuantityOperands([rows[0], rows[0]]),
            new PromotionProductQuantityOperands([new(Guid.Empty, 1)]),
            new PromotionProductQuantityOperands([new(Guid.NewGuid(), 0)])
        })
            Assert.Throws<ContractOperationException>(() => invalid.RequireValid());
    }

    [Fact]
    public void Product_minimums_require_exact_complete_authoritative_product_set()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var operands = new PromotionProductQuantityOperands([new(a, 2), new(b, int.MaxValue)]);
        operands.RequireExactProducts(true, [b, a]);
        Assert.Throws<ContractOperationException>(() => operands.RequireExactProducts(false, [a, b]));
        foreach (var invalid in new Guid[][] { [a], [a, a], [a, Guid.NewGuid()], [a, b, Guid.NewGuid()] })
            Assert.Throws<ContractOperationException>(() => operands.RequireExactProducts(true, invalid));
    }

    [Fact]
    public async Task Product_minimums_cannot_bypass_workspace_through_append()
    {
        var store = new Store();
        var input = new PromotionConditionNodeInput(null, null, null, false,
            ProductQuantities: new([new(Guid.NewGuid(), 1)]));
        var result = await new AppendPromotionConditionNodeCommandHandler(store)
            .Handle(new(Scope, Version, Parent, 7, input), default);
        Assert.Equal(PromotionErrorCodes.CampaignValidation, result.FirstError.Code);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Append_uses_scope_and_expected_revision_and_read_is_independent()
    {
        var store = new Store();
        var input = new PromotionConditionNodeInput(null, "brand_id", "in", false);
        var result = await new AppendPromotionConditionNodeCommandHandler(store)
            .Handle(new(Scope, Version, Parent, 7, input), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(8L, result.Value.Revision);
        Assert.Equal(0, result.Value.Node.MemberCount);
        var read = await new ReadPromotionConditionNodesQueryHandler(store)
            .Handle(new(Scope, Version, Parent, 1, 20), default);
        Assert.True(read.IsSuccess);
        Assert.Equal(result.Value.Node, Assert.Single(read.Value.Rows));
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public async Task Invalid_version_and_stale_revision_never_write()
    {
        var store = new Store();
        var handler = new AppendPromotionConditionNodeCommandHandler(store);
        var input = new PromotionConditionNodeInput("not", null, null, false);
        var invalid = await handler.Handle(new(Scope, Guid.Empty, Parent, 7, input), default);
        Assert.Equal(PromotionErrorCodes.CampaignValidation, invalid.FirstError.Code);
        var stale = await handler.Handle(new(Scope, Version, Parent, 6, input), default);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict, stale.FirstError.Code);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Scalar_round_trips_and_mixed_or_invalid_shape_never_writes()
    {
        var store = new Store();
        var handler = new AppendPromotionConditionNodeCommandHandler(store);
        var scalar = new PromotionScalarOperands("cart_amount", "between", Value: 10m, UpperValue: 20m, Currency: "USD");
        foreach (var invalid in new[]
        {
            new PromotionConditionNodeInput("all", null, null, false, scalar),
            new PromotionConditionNodeInput(null, "brand_id", "in", false, scalar),
            new PromotionConditionNodeInput(null, null, null, false, scalar with { UpperValue = 1m })
        })
        {
            var rejected = await handler.Handle(new(Scope, Version, Parent, 7, invalid), default);
            Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.FirstError.Code);
        }
        Assert.Equal(0, store.Writes);
        var added = await handler.Handle(new(Scope, Version, Parent, 7, new(null, null, null, false, scalar)), default);
        Assert.True(added.IsSuccess);
        var read = await new ReadPromotionConditionNodesQueryHandler(store)
            .Handle(new(Scope, Version, Parent, 1, 20), default);
        Assert.Equal(scalar, Assert.Single(read.Value.Rows).Scalar);
        Assert.Equal(1, store.Writes);
    }

    private sealed class Store : IPromotionConditionTreeStore
    {
        private PromotionConditionNodeView? _node;
        public int Writes { get; private set; }

        public Task<PromotionConditionNodeReceipt> AppendAsync(PromotionMembershipScope scope, Guid versionId,
            Guid parentId, long expectedRevision, PromotionConditionNodeInput input, CancellationToken token)
        {
            Assert.Equal(Scope, scope);
            Assert.Equal(Version, versionId);
            Assert.Equal(Parent, parentId);
            if (expectedRevision != 7)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            Writes++;
            var node = new PromotionConditionNodeView(Guid.NewGuid(), parentId, 2, 0, "predicate",
                null, input.Scalar?.Fact ?? input.TargetFact, input.Scalar?.Operator ?? input.ComparisonOperator,
                input.IncludeDescendants, 0, null, null, input.Scalar);
            _node = node;
            return Task.FromResult(new PromotionConditionNodeReceipt(node, 8));
        }

        public Task<PromotionConditionNodePage> ReadChildrenAsync(PromotionMembershipScope scope, Guid versionId,
            Guid parentId, int page, int pageSize, CancellationToken token)
        {
            Assert.Equal(Scope, scope);
            Assert.Equal(Version, versionId);
            Assert.Equal(Parent, parentId);
            Assert.Equal(1, page);
            Assert.Equal(20, pageSize);
            return Task.FromResult(new PromotionConditionNodePage(
                _node is { } node ? new[] { node } : Array.Empty<PromotionConditionNodeView>(),
                Writes, 7 + Writes));
        }

        public Task<PromotionConditionNodeView> ReadNodeAsync(PromotionMembershipScope scope, Guid versionId,
            Guid nodeId, CancellationToken token)
        {
            Assert.Equal(Scope, scope);
            Assert.Equal(Version, versionId);
            if (nodeId == Guid.Empty)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            if (_node is { } node && node.NodeId == nodeId)
                return Task.FromResult(node);
            throw new ContractOperationException(PromotionErrorCodes.Missing);
        }

        public Task<PromotionConditionTreeSnapshot> ReplaceAsync(PromotionMembershipScope scope, Guid versionId,
            long expectedRevision, PromotionConditionReplacementInput input, CancellationToken token)
        {
            Assert.Equal(Scope, scope);
            Assert.Equal(Version, versionId);
            if (expectedRevision != 7)
                throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            Writes++;
            var root = new PromotionConditionNodeView(Guid.NewGuid(), null, 0, 0, "group",
                input.Root.GroupOperator, input.Root.TargetFact, input.Root.ComparisonOperator,
                input.Root.IncludeDescendants, 0, null, null, input.Root.Scalar);
            _node = root;
            return Task.FromResult(new PromotionConditionTreeSnapshot(root.NodeId, CountNodes(input.Root), 8));
        }

        private static int CountNodes(PromotionConditionReplacementNode node) =>
            1 + (node.Children?.Sum(CountNodes) ?? 0);
    }
}
