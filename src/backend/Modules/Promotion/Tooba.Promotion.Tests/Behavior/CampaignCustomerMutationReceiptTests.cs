using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerMutationReceiptTests
{
    [Fact]
    public void Delta_replay_is_order_independent_but_kind_and_payload_bound()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var hash = CampaignCustomerMutationFingerprint.Create("delta", [a,b], []);
        Assert.Equal(hash, CampaignCustomerMutationFingerprint.Create("delta", [b,a], []));
        Assert.NotEqual(hash, CampaignCustomerMutationFingerprint.Create("delta", [a], [b]));
        var now = DateTimeOffset.UtcNow;
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), null, "Test", now, null, now);
        var session = CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "include", Guid.NewGuid(), null, now);
        session.ApplyDelta(1, 2, 0, now);
        var receipt = CampaignCustomerMatchingOperation.CreateDelta(session, Guid.NewGuid(), hash, 1, "delta", 2, 2, 0);
        receipt.RequireReplay(hash, 1, 2, "delta");
        Assert.Throws<ContractOperationException>(() => receipt.RequireReplay(hash, 1, 2, "matching"));
        session.ApplyDelta(2, 0, 2, now);
        var clearHash = CampaignCustomerMutationFingerprint.Create("clear", [], []);
        var clear = CampaignCustomerMatchingOperation.CreateDelta(session, Guid.NewGuid(), clearHash, 2, "clear", 0, 0, 2);
        Assert.Equal(2, clear.RemovedCount);
        Assert.Equal(0, clear.MemberCount);
        Assert.Throws<ContractOperationException>(() => clear.RequireReplay(hash, 2, 0, "delta"));
    }
}
