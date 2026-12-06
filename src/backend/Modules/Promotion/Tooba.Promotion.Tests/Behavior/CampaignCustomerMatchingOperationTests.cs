using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCustomerMatchingOperationTests
{
    [Fact]
    public void Receipt_is_exact_and_survives_later_session_changes()
    {
        var now = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), "Test", now, null, now);
        var session = CampaignCustomerEditSession.Create(Guid.NewGuid(), Guid.NewGuid(), campaign, "include", Guid.NewGuid(), null, now);
        var hash = new string('A', 64);
        session.ApplyDelta(1, 15000, 0, now);
        var key = Guid.NewGuid();
        var receipt = CampaignCustomerMatchingOperation.Create(session, key, hash, 1, 15000, 15000);
        session.ApplyDelta(2, 0, 1, now);
        session.Cancel(3, now);
        receipt.RequireReplay(hash, 1, 15000);
        Assert.Equal(key, receipt.OperationId);
        Assert.Equal(2L, receipt.ResultRevision);
        Assert.Equal(15000, receipt.MemberCount);
        Assert.Throws<ContractOperationException>(() => receipt.RequireReplay(new string('B', 64), 1, 15000));
        Assert.Throws<ContractOperationException>(() => receipt.RequireReplay(hash, 2, 15000));
        Assert.Throws<ContractOperationException>(() => receipt.RequireReplay(hash, 1, 14999));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData(null)]
    public void Invalid_fingerprints_are_rejected(string? hash) =>
        Assert.False(CampaignCustomerMatchingOperation.IsFingerprint(hash));
}
