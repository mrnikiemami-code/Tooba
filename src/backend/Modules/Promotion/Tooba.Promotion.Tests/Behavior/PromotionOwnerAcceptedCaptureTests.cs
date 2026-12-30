using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionOwnerAcceptedCaptureTests
{
    [Fact]
    public void Accepted_capture_key_binds_exact_intent_operation_subject_window_and_selections()
    {
        var scope = new CampaignPolicyScope("test", ToobaEdition.SingleStore, "tenant", Guid.NewGuid(), "market");
        var actor = Guid.NewGuid(); var at = DateTimeOffset.UnixEpoch.AddDays(1);
        var digest = new string('a', 64);
        var choice = new CheckoutGiftSelection(Guid.NewGuid(), Guid.NewGuid(), digest, Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), digest);
        var r = new ReservePromotionClaimRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 1, 2, digest, 1, new(null, 1, [choice], Guid.NewGuid()));
        var expected = new PromotionAcceptedReserveIdentity(scope.DeploymentId, scope.Edition.ToString(), scope.TenantId,
            scope.StoreId, scope.Market, digest, digest, 1, "IRR", 0, at, at.AddMinutes(1), "TEST-CAPTURE");
        string Key(Guid user, ReservePromotionClaimRequest request, PromotionAcceptedReserveIdentity e) =>
            PromotionOwnerAcceptedFactsAssembler.Fingerprint(scope, user, request, e, new(new(100_000, 1_000_000)), default);
        var key = Key(actor, r, expected);
        Assert.NotEqual(key, Key(Guid.NewGuid(), r, expected));
        Assert.NotEqual(key, Key(actor, r with { OperationId = Guid.NewGuid() }, expected));
        Assert.NotEqual(key, Key(actor, r with { CartVersion = 2 }, expected));
        Assert.NotEqual(key, Key(actor, r with { Selections = r.Selections with { ProtectedCouponReference = null } }, expected));
        Assert.NotEqual(key, Key(actor, r with { Selections = r.Selections with
            { Gifts = [choice with { EffectiveCommitmentId = Guid.NewGuid() }] } }, expected));
        Assert.NotEqual(key, Key(actor, r, expected with { AcceptedUntil = at.AddMinutes(2) }));
        Assert.NotEqual(key, Key(actor, r, expected with { AcceptanceReference = "OTHER" }));
    }
}
