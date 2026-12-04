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
    private static readonly Guid SelectionSet = Guid.NewGuid();

    [Fact]
    public async Task Atomic_batch_uses_a_durable_session_then_confirms_only_the_staged_revision()
    {
        var store = new Store();
        var id = Guid.NewGuid();
        var result = await new ApplyPromotionMembershipDeltaCommandHandler(store)
            .Handle(new(Scope, Version, SelectionSet, 7, 3, "fa-IR", [id], []), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "begin", "stage", "confirm" }, store.Calls);
        Assert.Equal(7L, store.BeginVersionRevision);
        Assert.Equal(3L, store.BeginSetRevision);
        Assert.Equal(2L, store.ConfirmedSessionRevision);
        Assert.Equal(id, store.Added.Single());
    }

    [Fact]
    public async Task Oversized_or_conflicting_delta_is_rejected_before_opening_a_session()
    {
        var store = new Store();
        var ids = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray();
        var handler = new ApplyPromotionMembershipDeltaCommandHandler(store);
        var oversized = await handler.Handle(new(Scope, Version, SelectionSet, 7, 3, "fa-IR", ids, []), default);
        var conflicting = await handler.Handle(new(Scope, Version, SelectionSet, 7, 3, "fa-IR", [ids[0]], [ids[0]]), default);
        Assert.True(oversized.IsFailure);
        Assert.True(conflicting.IsFailure);
        Assert.Empty(store.Calls);
    }

    [Fact]
    public async Task Cancel_is_attempted_with_latest_session_revision_after_a_failed_confirm()
    {
        var store = new Store { FailConfirm = true };
        var result = await new ApplyPromotionMembershipDeltaCommandHandler(store)
            .Handle(new(Scope, Version, SelectionSet, 7, 3, "en-US", [Guid.NewGuid()], []), default);
        Assert.True(result.IsFailure);
        Assert.Equal(3L, store.CancelledSessionRevision);
        Assert.Contains("cancel", store.Calls);
    }

    private sealed class Store : IPromotionConditionMembershipStore
    {
        public List<string> Calls { get; } = [];
        public long BeginVersionRevision { get; private set; }
        public long BeginSetRevision { get; private set; }
        public long ConfirmedSessionRevision { get; private set; }
        public long CancelledSessionRevision { get; private set; }
        public Guid[] Added { get; private set; } = [];
        public bool FailConfirm { get; init; }
        private readonly Guid _sessionId = Guid.NewGuid();

        public Task<PromotionSelectionEditSessionSnapshot> BeginEditAsync(PromotionMembershipScope scope, Guid versionId,
            Guid selectionSetId, long expectedVersionRevision, long expectedSetRevision, CancellationToken token)
        {
            Calls.Add("begin");
            Assert.Equal(Scope, scope);
            Assert.Equal(Version, versionId);
            Assert.Equal(SelectionSet, selectionSetId);
            BeginVersionRevision = expectedVersionRevision;
            BeginSetRevision = expectedSetRevision;
            return Task.FromResult(new PromotionSelectionEditSessionSnapshot(_sessionId, selectionSetId,
                expectedVersionRevision, expectedSetRevision, 1, 10, "editing", DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddHours(2), null));
        }

        public Task<PromotionSelectionEditSessionSnapshot> ApplyEditDeltaAsync(PromotionMembershipScope scope,
            Guid sessionId, long expectedSessionRevision, string locale, IReadOnlyCollection<Guid> add,
            IReadOnlyCollection<Guid> remove, CancellationToken token)
        {
            Calls.Add("stage");
            Assert.Equal(_sessionId, sessionId);
            Assert.Equal(1L, expectedSessionRevision);
            Added = add.ToArray();
            return Task.FromResult(new PromotionSelectionEditSessionSnapshot(_sessionId, SelectionSet,
                7, 3, 2, 11, "editing", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(2), null));
        }

        public Task<PromotionMembershipReceipt> ConfirmEditAsync(PromotionMembershipScope scope, Guid sessionId,
            long expectedSessionRevision, CancellationToken token)
        {
            Calls.Add("confirm");
            ConfirmedSessionRevision = expectedSessionRevision;
            if (FailConfirm) throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
            return Task.FromResult(new PromotionMembershipReceipt(1, 0, 11, 8, 4));
        }

        public Task<PromotionSelectionEditSessionSnapshot> CancelEditAsync(PromotionMembershipScope scope,
            Guid sessionId, long expectedSessionRevision, CancellationToken token)
        {
            Calls.Add("cancel");
            CancelledSessionRevision = expectedSessionRevision;
            return Task.FromResult(new PromotionSelectionEditSessionSnapshot(_sessionId, SelectionSet,
                7, 3, expectedSessionRevision, 10, "cancelled", DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow));
        }

        public Task<PromotionMembershipTarget> InspectAsync(PromotionMembershipScope scope, Guid versionId, Guid selectionSetId, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<PromotionMembershipPage> ReadPageAsync(PromotionMembershipScope scope, Guid versionId, Guid selectionSetId,
            Guid? afterReferenceId, int pageSize, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionMembershipPage> ProbeAsync(PromotionMembershipScope scope, Guid versionId, Guid selectionSetId,
            IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionSelectionEditSessionSnapshot> GetEditSessionAsync(PromotionMembershipScope scope, Guid sessionId, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<PromotionSelectionEditPage> ReadEditPageAsync(PromotionMembershipScope scope, Guid sessionId,
            Guid? afterReferenceId, int pageSize, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ProbeEditAsync(PromotionMembershipScope scope, Guid sessionId,
            IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
        public Task<int> CleanupExpiredAsync(DateTimeOffset now, int batchSize, CancellationToken token) => throw new NotSupportedException();
    }
}
