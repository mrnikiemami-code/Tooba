using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionMembershipCqrsTests
{
    private static readonly PromotionMembershipScope Scope = new(Guid.NewGuid(), Guid.NewGuid());
    private static readonly Guid Version = Guid.NewGuid();
    private static readonly Guid Node = Guid.NewGuid();

    [Fact]
    public async Task Actual_node_fact_and_authenticated_seller_scope_are_used()
    {
        var store = new Store();
        var admission = new Admission();
        var ids = new[] { Guid.NewGuid() };
        var result = await new ApplyPromotionMembershipDeltaCommandHandler(store, admission)
            .Handle(new(Scope, Version, Node, 7, "fa-IR", ids, []), default);
        Assert.True(result.IsSuccess);
        Assert.Equal("brand_id", admission.Fact);
        Assert.Equal(Scope.SellerPartyId, admission.Seller);
        Assert.Equal(ids, admission.Ids);
        Assert.Equal(1, store.Writes);
        Assert.Equal(8L, result.Value.Revision);
    }

    [Fact]
    public async Task Admin_edit_of_seller_draft_uses_persisted_owner_for_admission_and_write()
    {
        var owner = Guid.NewGuid();
        var admin = new PromotionMembershipScope(Scope.PromotionId, null);
        var store = new Store { ExpectedScope = admin, OwnerSellerId = owner };
        var admission = new Admission();
        var result = await new ApplyPromotionMembershipDeltaCommandHandler(store, admission)
            .Handle(new(admin, Version, Node, 7, "fa-IR", [Guid.NewGuid()], []), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(owner, admission.Seller);
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public async Task Admin_edit_of_platform_draft_does_not_invent_seller()
    {
        var admin = new PromotionMembershipScope(Scope.PromotionId, null);
        var store = new Store { ExpectedScope = admin, OwnerSellerId = null };
        var admission = new Admission();
        var result = await new ApplyPromotionMembershipDeltaCommandHandler(store, admission)
            .Handle(new(admin, Version, Node, 7, "fa-IR", [Guid.NewGuid()], []), default);
        Assert.True(result.IsSuccess);
        Assert.Null(admission.Seller);
    }

    [Fact]
    public async Task Stale_revision_does_not_query_external_owners_or_write()
    {
        var store = new Store();
        var admission = new Admission();
        var result = await new ApplyPromotionMembershipDeltaCommandHandler(store, admission)
            .Handle(new(Scope, Version, Node, 6, "fa-IR", [Guid.NewGuid()], []), default);
        Assert.True(result.IsFailure);
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict, result.FirstError.Code);
        Assert.Equal(0, admission.Calls);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Missing_owner_or_reference_rejects_without_writing()
    {
        var store = new Store { Missing = true };
        var admission = new Admission();
        var handler = new ApplyPromotionMembershipDeltaCommandHandler(store, admission);
        var command = new ApplyPromotionMembershipDeltaCommand(Scope, Version, Node, 7, "fa-IR", [Guid.NewGuid()], []);
        var missing = await handler.Handle(command, default);
        Assert.Equal(PromotionErrorCodes.Missing, missing.FirstError.Code);
        Assert.Equal(0, admission.Calls);
        store.Missing = false;
        admission.Reject = true;
        var rejected = await handler.Handle(command, default);
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.FirstError.Code);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Oversized_or_conflicting_delta_is_rejected_before_storage_or_admission()
    {
        var store = new Store();
        var admission = new Admission();
        var handler = new ApplyPromotionMembershipDeltaCommandHandler(store, admission);
        var ids = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray();
        var oversized = await handler.Handle(new(Scope, Version, Node, 7, "fa-IR", ids, []), default);
        var conflicting = await handler.Handle(new(Scope, Version, Node, 7, "fa-IR", [ids[0]], [ids[0]]), default);
        Assert.True(oversized.IsFailure);
        Assert.True(conflicting.IsFailure);
        Assert.Equal(0, store.Inspections);
        Assert.Equal(0, admission.Calls);
        Assert.Equal(0, store.Writes);
    }

    private sealed class Admission : IPromotionDirectReferenceAdmission
    {
        public int Calls { get; private set; }
        public bool Reject { get; set; }
        public string? Fact { get; private set; }
        public Guid? Seller { get; private set; }
        public Guid[] Ids { get; private set; } = [];
        public Task RequireEligibleAsync(string fact, string locale, Guid? sellerPartyId,
            IReadOnlyCollection<Guid> ids, CancellationToken token)
        {
            Calls++;
            Fact = fact;
            Seller = sellerPartyId;
            Ids = ids.ToArray();
            if (Reject) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return Task.CompletedTask;
        }
    }

    private sealed class Store : IPromotionConditionMembershipStore
    {
        public bool Missing { get; set; }
        public PromotionMembershipScope ExpectedScope { get; init; } = Scope;
        public Guid? OwnerSellerId { get; init; } = Scope.SellerPartyId;
        public int Inspections { get; private set; }
        public int Writes { get; private set; }

        public Task<PromotionMembershipTarget> InspectAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId, CancellationToken token)
        {
            Inspections++;
            Assert.Equal(ExpectedScope, scope);
            Assert.Equal(Version, versionId);
            Assert.Equal(Node, nodeId);
            if (Missing) throw new ContractOperationException(PromotionErrorCodes.Missing);
            return Task.FromResult(new PromotionMembershipTarget("brand_id", 10, 7, OwnerSellerId));
        }
        public Task<PromotionMembershipReceipt> ApplyAdmittedDeltaAsync(PromotionMembershipScope scope, Guid versionId,
            Guid nodeId, string expectedFact, Guid? expectedOwnerSellerId, long expectedRevision, IReadOnlyCollection<Guid> add,
            IReadOnlyCollection<Guid> remove, CancellationToken token)
        {
            Assert.Equal(ExpectedScope, scope);
            Assert.Equal(Version, versionId);
            Assert.Equal(Node, nodeId);
            Assert.Equal("brand_id", expectedFact);
            Assert.Equal(OwnerSellerId, expectedOwnerSellerId);
            Assert.Equal(7L, expectedRevision);
            Writes++;
            return Task.FromResult(new PromotionMembershipReceipt(add.Count, remove.Count, 10 + add.Count - remove.Count, 8));
        }
        public Task<PromotionMembershipPage> ReadPageAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
            int page, int pageSize, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionMembershipPage> ProbeAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
            IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
    }
}
