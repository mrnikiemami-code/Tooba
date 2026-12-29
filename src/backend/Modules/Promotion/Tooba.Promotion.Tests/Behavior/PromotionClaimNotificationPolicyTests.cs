using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionClaimNotificationPolicyTests
{
    [Fact]
    public void Duplicate_requires_durable_event_identity_and_version_older_or_reordered_reads_primary()
    {
        var reserved = Guid.NewGuid(); var terminal = Guid.NewGuid();
        Assert.Equal(PromotionNotificationDecision.ReadPrimary, PromotionClaimNotificationPolicy.BeforeRead(terminal, 2, null, 0));
        Assert.Equal(PromotionNotificationDecision.Duplicate, PromotionClaimNotificationPolicy.BeforeRead(terminal, 2, terminal, 2));
        Assert.Equal(PromotionNotificationDecision.ReadPrimary, PromotionClaimNotificationPolicy.BeforeRead(reserved, 1, terminal, 2));
        Assert.Equal(PromotionNotificationDecision.ReadPrimary, PromotionClaimNotificationPolicy.BeforeRead(Guid.NewGuid(), 2, terminal, 2));
        Assert.Equal(PromotionNotificationDecision.Invalid, PromotionClaimNotificationPolicy.BeforeRead(Guid.Empty, 2, null, 0));
    }

    [Fact]
    public void Primary_projection_never_regresses_or_infers_economic_effect_from_event()
    {
        var claim = Guid.NewGuid(); var checkout = Guid.NewGuid();
        var until = DateTimeOffset.UnixEpoch.AddDays(10);
        var current = new PromotionClaimSnapshot(claim, checkout, PromotionClaimStatus.Consumed, 2, until);
        var old = current with { Status = PromotionClaimStatus.Reserved, Version = 1 };
        Assert.Equal(PromotionNotificationDecision.RecordPrimary, PromotionClaimNotificationPolicy.AfterRead(claim, checkout, 2, 0, current));
        Assert.Equal(PromotionNotificationDecision.RecordPrimary, PromotionClaimNotificationPolicy.AfterRead(claim, checkout, 1, 0, current));
        Assert.Equal(PromotionNotificationDecision.AlreadyObserved, PromotionClaimNotificationPolicy.AfterRead(claim, checkout, 1, 2, current));
        Assert.Equal(PromotionNotificationDecision.RetryPrimary, PromotionClaimNotificationPolicy.AfterRead(claim, checkout, 2, 0, old));
        Assert.Equal(PromotionNotificationDecision.RetryPrimary, PromotionClaimNotificationPolicy.AfterRead(claim, checkout, 1, 2, old));
        Assert.Equal(PromotionNotificationDecision.RetryPrimary, PromotionClaimNotificationPolicy.AfterRead(Guid.NewGuid(), checkout, 2, 0, current));
    }
}
