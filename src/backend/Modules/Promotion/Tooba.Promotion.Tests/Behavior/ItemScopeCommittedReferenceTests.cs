using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class ItemScopeCommittedReferenceTests
{
    private static readonly Guid SetId = Guid.NewGuid();
    private static readonly Guid SellerId = Guid.NewGuid();
    private static readonly Guid OfferId = Guid.NewGuid();
    private static readonly PromotionItemScopeSelectionRef Reference = new(SetId, 7, 1);
    private static readonly PromotionItemScopeSelectionSetSnapshot Snapshot =
        new(SetId, SellerId, "offer", "IRR", "IR", 1, 7, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Exact_committed_reference_reads_the_expected_members()
    {
        var store = new SelectionStore(Snapshot, [OfferId]);
        var result = await Read(store);
        Assert.Equal(OfferId, Assert.Single(result));
        Assert.Equal(2, store.MetadataReads);
        Assert.Equal(1, store.MemberReads);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("owner")]
    [InlineData("kind")]
    [InlineData("market")]
    [InlineData("currency")]
    [InlineData("revision")]
    [InlineData("count")]
    public async Task Wrong_committed_context_or_revision_is_rejected_before_member_read(string mismatch)
    {
        var invalid = mismatch switch
        {
            "id" => Snapshot with { SelectionSetId = Guid.NewGuid() },
            "owner" => Snapshot with { OwnerSellerId = Guid.NewGuid() },
            "kind" => Snapshot with { Kind = "product" },
            "market" => Snapshot with { Market = "EU" },
            "currency" => Snapshot with { Currency = "USD" },
            "revision" => Snapshot with { Revision = 8 },
            "count" => Snapshot with { MemberCount = 2 },
            _ => throw new ArgumentOutOfRangeException(nameof(mismatch)),
        };
        var store = new SelectionStore(invalid, [OfferId]);
        var error = await Assert.ThrowsAsync<ContractOperationException>(() => Read(store));
        Assert.Equal(PromotionErrorCodes.BenefitSelectionInvalid, error.Code);
        Assert.Equal(0, store.MemberReads);
    }

    [Fact]
    public async Task Same_count_new_revision_during_read_is_rejected()
    {
        var store = new SelectionStore(Snapshot, [OfferId]) { AfterRead = Snapshot with { Revision = 8 } };
        var error = await Assert.ThrowsAsync<ContractOperationException>(() => Read(store));
        Assert.Equal(PromotionErrorCodes.BenefitSelectionInvalid, error.Code);
        Assert.Equal(2, store.MetadataReads);
        Assert.Equal(1, store.MemberReads);
    }

    [Fact]
    public async Task Declared_count_must_equal_returned_members()
    {
        var store = new SelectionStore(Snapshot, []);
        await Assert.ThrowsAsync<ContractOperationException>(() => Read(store));
    }

    [Fact]
    public async Task Existing_empty_committed_selection_preserves_its_valid_identity()
    {
        var store = new SelectionStore(Snapshot with { MemberCount = 0 }, []);
        var result = await ItemScopeCommittedReferenceReader.ReadAsync(
            store, SellerId, "IR", "IRR", "offer", Reference with { MemberCount = 0 }, default);
        Assert.Empty(result);
    }

    private static Task<IReadOnlyList<Guid>> Read(SelectionStore store) =>
        ItemScopeCommittedReferenceReader.ReadAsync(store, SellerId, "IR", "IRR", "offer", Reference, default);

    private sealed class SelectionStore(PromotionItemScopeSelectionSetSnapshot snapshot, IReadOnlyList<Guid> members)
        : IPromotionItemScopeSelectionStore
    {
        public int MetadataReads { get; private set; }
        public int MemberReads { get; private set; }
        public PromotionItemScopeSelectionSetSnapshot? AfterRead { get; init; }

        public Task<PromotionItemScopeSelectionSetSnapshot> GetSetAsync(
            PromotionItemScopeSelectionOwner owner, Guid selectionSetId, CancellationToken token)
        {
            Assert.Equal<Guid?>(SellerId, owner.SellerPartyId);
            Assert.Equal(SetId, selectionSetId);
            MetadataReads++;
            return Task.FromResult(MetadataReads > 1 && AfterRead is { } after ? after : snapshot);
        }

        public Task<IReadOnlyList<Guid>> GetSetMemberIdsAsync(
            Guid? ownerSellerId, Guid selectionSetId, string kind, CancellationToken token)
        {
            Assert.Equal<Guid?>(SellerId, ownerSellerId);
            Assert.Equal(SetId, selectionSetId);
            Assert.Equal("offer", kind);
            MemberReads++;
            return Task.FromResult(members);
        }

        public Task<PromotionItemScopeSessionSnapshot> BeginSessionAsync(PromotionItemScopeSelectionOwner owner, Guid requestId,
            Guid? selectionSetId, long? expectedSetRevision, string kind, string currency, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionItemScopeSessionSnapshot> GetSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
            CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionItemScopeSelectionPage> QuerySelectedAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
            long expectedRevision, IReadOnlyCollection<Guid>? filterIds, int page, int pageSize, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ProbeAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
            long expectedRevision, IReadOnlyCollection<Guid> ids, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionItemScopeSessionSnapshot> ApplyDeltaAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
            long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionItemScopeSessionSnapshot> SelectAllMatchingAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
            long expectedRevision, Guid operationId, IReadOnlyCollection<Guid> matchingIds, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionItemScopeSessionSnapshot> ClearAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
            long expectedRevision, Guid operationId, CancellationToken token) => throw new NotSupportedException();
        public Task<PromotionItemScopeSessionSnapshot> ConfirmSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId,
            long expectedRevision, CancellationToken token) => throw new NotSupportedException();
        public Task CancelSessionAsync(PromotionItemScopeSelectionOwner owner, Guid sessionId, long expectedRevision,
            CancellationToken token) => throw new NotSupportedException();
    }
}
