using System.Runtime.CompilerServices;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerMatchingBatchTests
{
    private static Guid Id(int index) => new(index, 0, 0, new byte[8]);

    private static async IAsyncEnumerable<Guid> Stream(int count, [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask;
        for (var i = 1; i <= count; i++)
        {
            token.ThrowIfCancellationRequested();
            yield return Id(i);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(201, 2)]
    [InlineData(15000, 75)]
    [InlineData(500000, 2500)]
    public async Task Streams_only_bounded_batches_and_counts_actual_additions(int total, int expectedBatches)
    {
        var calls = 0;
        var seen = 0;
        var added = await CampaignCustomerMatchingBatch.StageAsync(Stream(total), total, 0, (ids, _) =>
        {
            calls++;
            Assert.InRange(ids.Length, 1, 200);
            seen += ids.Length;
            return Task.FromResult(ids.Length);
        }, CancellationToken.None);
        Assert.Equal(expectedBatches, calls);
        Assert.Equal(total, seen);
        Assert.Equal(total, added);
    }

    [Fact]
    public async Task Already_selected_members_are_not_counted_again()
    {
        var added = await CampaignCustomerMatchingBatch.StageAsync(Stream(201), 201, 100,
            (ids, _) => Task.FromResult(ids.Count(id => id.CompareTo(Id(100)) > 0)), CancellationToken.None);
        Assert.Equal(101, added);
    }

    [Theory]
    [InlineData(201, 200)]
    [InlineData(200, 201)]
    public async Task Changed_source_count_is_rejected(int actual, int expected) =>
        await Assert.ThrowsAsync<ContractOperationException>(() => CampaignCustomerMatchingBatch.StageAsync(
            Stream(actual), expected, 0, (ids, _) => Task.FromResult(ids.Length), CancellationToken.None));

    [Fact]
    public async Task Capacity_is_checked_against_actual_union()
    {
        await Assert.ThrowsAsync<ContractOperationException>(() => CampaignCustomerMatchingBatch.StageAsync(
            Stream(2), 2, 499999, (ids, _) => Task.FromResult(ids.Length), CancellationToken.None));
        Assert.Equal(0, await CampaignCustomerMatchingBatch.StageAsync(
            Stream(2), 2, 500000, (_, _) => Task.FromResult(0), CancellationToken.None));
    }

    [Fact]
    public async Task Duplicate_or_unsorted_source_is_rejected()
    {
        static async IAsyncEnumerable<Guid> Duplicate()
        {
            await Task.CompletedTask;
            yield return Id(1);
            yield return Id(1);
        }
        await Assert.ThrowsAsync<ContractOperationException>(() => CampaignCustomerMatchingBatch.StageAsync(
            Duplicate(), 2, 0, (ids, _) => Task.FromResult(ids.Length), CancellationToken.None));
    }

    [Fact]
    public async Task Cancellation_stops_before_next_batch()
    {
        using var cts = new CancellationTokenSource();
        var calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CampaignCustomerMatchingBatch.StageAsync(
            Stream(1000), 1000, 0, (ids, _) =>
            {
                calls++;
                cts.Cancel();
                return Task.FromResult(ids.Length);
            }, cts.Token));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Directory_grant_is_actor_campaign_owner_and_market_bound()
    {
        var actor = Guid.NewGuid();
        var campaign = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var scope = new CampaignCustomerEditScope(new PromotionCampaignScope(campaign, seller), actor);
        var grant = new CampaignCustomerDirectoryGrant(actor, campaign, seller, "IR");
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, seller);
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDirectoryGrantPolicy.Require(scope, grant with { ActorUserId = Guid.NewGuid() }));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDirectoryGrantPolicy.Require(scope, grant with { CampaignId = Guid.NewGuid() }));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDirectoryGrantPolicy.Require(scope, grant with { SellerPartyId = Guid.NewGuid() }));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDirectoryGrantPolicy.Require(scope, grant with { Market = null }));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDirectoryGrantPolicy.Require(scope, grant with { Market = " " }));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(scope, grant, null));
        var admin = scope with { Campaign = scope.Campaign with { CallerSellerId = null } };
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(admin,
            grant with { SellerPartyId = null, Market = null }, seller));
        CampaignCustomerDirectoryGrantPolicy.RequireCampaignOwner(admin, grant with { SellerPartyId = null, Market = null }, null);
    }
}
