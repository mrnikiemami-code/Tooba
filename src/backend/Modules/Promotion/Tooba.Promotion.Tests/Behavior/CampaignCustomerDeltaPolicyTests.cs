using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerDeltaPolicyTests
{
    [Fact]
    public void Combined_limit_is_200_not_200_per_direction()
    {
        var ids = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray();
        var valid = CampaignCustomerDeltaPolicy.Validate(ids[..100], ids[100..200]);
        Assert.Equal(200, valid.Add.Length + valid.Remove.Length);
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDeltaPolicy.Validate(ids[..100], ids[100..]));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDeltaPolicy.Validate([], []));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDeltaPolicy.Validate([Guid.Empty], []));
    }

    [Fact]
    public void Rejects_duplicate_and_overlapping_ids()
    {
        var id = Guid.NewGuid();
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDeltaPolicy.Validate([id, id], []));
        Assert.Throws<ContractOperationException>(() => CampaignCustomerDeltaPolicy.Validate([id], [id]));
    }

    [Fact]
    public void Effective_count_can_be_cleared_without_mutating_committed_base()
    {
        var now = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), "Test", now, null, now);
        var criterion = Guid.NewGuid();
        var set = CampaignCustomerSelectionSet.Create(Guid.NewGuid(), campaign, "include", criterion, now);
        set.ApplyCommittedDelta(1, 15000, 0);
        var session = CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "include", criterion, set, now);
        session.ApplyDelta(1, 10, 20, now);
        Assert.Equal(14990, session.MemberCount);
        session.ApplyDelta(2, 0, 14990, now);
        Assert.Equal(0, session.MemberCount);
        Assert.Equal(15000, set.MemberCount);
        Assert.Throws<ContractOperationException>(() => session.ApplyDelta(2, 0, 0, now));
    }
}
