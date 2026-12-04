using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionAuthoringDraftCqrsTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Fact]
    public async Task Create_passes_authorized_owner_and_normalized_metadata_and_read_is_separate()
    {
        var store = new Store();
        var owner = Guid.NewGuid();
        var created = await new CreatePromotionAuthoringDraftCommandHandler(store)
            .Handle(new(owner, "  Campaign  ", Now, null), default);
        Assert.True(created.IsSuccess);
        Assert.Equal(owner, created.Value.SellerPartyId);
        Assert.Equal("Campaign", created.Value.Name);
        Assert.Equal(1L, created.Value.Revision);
        Assert.Equal(1, store.Writes);
        var read = await new GetPromotionAuthoringDraftQueryHandler(store)
            .Handle(new(new(created.Value.PromotionId, owner)), default);
        Assert.True(read.IsSuccess);
        Assert.Equal(created.Value, read.Value);
        Assert.Equal(1, store.Writes);
        var denied = await new GetPromotionAuthoringDraftQueryHandler(store)
            .Handle(new(new(created.Value.PromotionId, Guid.NewGuid())), default);
        Assert.Equal(PromotionErrorCodes.Missing, denied.FirstError.Code);
    }

    [Fact]
    public async Task Invalid_identity_and_window_reject_before_write()
    {
        var store = new Store();
        var handler = new CreatePromotionAuthoringDraftCommandHandler(store);
        foreach (var command in new CreatePromotionAuthoringDraftCommand[]
        {
            new(Guid.Empty, "Campaign", Now, null),
            new(null, " ", Now, null),
            new(null, new string('x', 257), Now, null),
            new(null, "Campaign", Now, Now)
        })
        {
            var result = await handler.Handle(command, default);
            Assert.Equal(PromotionErrorCodes.CampaignValidation, result.FirstError.Code);
        }
        Assert.Equal(0, store.Writes);
    }

    private sealed class Store : IPromotionAuthoringDraftStore
    {
        private PromotionAuthoringDraft? _draft;
        public int Writes { get; private set; }
        public Task<PromotionAuthoringDraft> CreateAsync(Guid? sellerId, string name,
            DateTimeOffset from, DateTimeOffset? to, CancellationToken token)
        {
            Writes++;
            var draft = new PromotionAuthoringDraft(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                1, 1, name, sellerId, from, to);
            _draft = draft;
            return Task.FromResult(draft);
        }

        public Task<PromotionAuthoringDraft> GetAsync(PromotionMembershipScope scope, CancellationToken token)
        {
            if (_draft is not { } draft || draft.PromotionId != scope.PromotionId
                || (scope.SellerPartyId is not null && draft.SellerPartyId != scope.SellerPartyId))
                throw new ContractOperationException(PromotionErrorCodes.Missing);
            return Task.FromResult(draft);
        }
    }
}
