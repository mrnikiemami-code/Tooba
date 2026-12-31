using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionOwnerQuoteCaptureTests
{
    [Fact]
    public void Quote_owner_key_binds_edition_tenant_subject_channel_and_all_actual_selections()
    {
        var scope = new CampaignPolicyScope("test", ToobaEdition.SingleStore, "tenant-a", Guid.NewGuid(), "market");
        var actor = Guid.NewGuid();
        var a = new CheckoutGiftSelection(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid());
        var b = a with { BenefitId = Guid.NewGuid(), RowId = Guid.NewGuid() };
        var input = new CheckoutAssessmentRequest(Guid.NewGuid(), 4, Payment: new("IRR", Guid.NewGuid()),
            GiftSelections: [a, b], ShippingSelectionRevision: 2, ProtectedCouponReference: Guid.NewGuid());
        string Key(CampaignPolicyScope s, Guid user, int channel, CheckoutAssessmentRequest request) =>
            PromotionOwnerQuoteCapture.Fingerprint(s, user, channel, PromotionCheckoutV2Validation.FreezeQuote(request, 20),
                new(new(100_000, 1_000_000)), default);
        var key = Key(scope, actor, 0, input);
        Assert.Equal(key, Key(scope, actor, 0, input with { GiftSelections = [b, a] }));
        Assert.NotEqual(key, Key(scope with { TenantId = "tenant-b" }, actor, 0, input));
        Assert.NotEqual(key, Key(scope with { Edition = ToobaEdition.Marketplace, TenantId = null }, actor, 0, input));
        Assert.NotEqual(key, Key(scope, Guid.NewGuid(), 0, input));
        Assert.NotEqual(key, Key(scope, actor, 1, input));
        Assert.NotEqual(key, Key(scope, actor, 0, input with { ExpectedCartVersion = 5 }));
        Assert.NotEqual(key, Key(scope, actor, 0, input with { ShippingSelectionRevision = 3 }));
        Assert.NotEqual(key, Key(scope, actor, 0, input with { Payment = new("IRR", Guid.NewGuid()) }));
        Assert.NotEqual(key, Key(scope, actor, 0, input with { ProtectedCouponReference = null }));
        Assert.NotEqual(key, Key(scope, actor, 0, input with { GiftSelections = [a with { EffectiveCommitmentId = Guid.NewGuid() }, b] }));
    }

    [Fact]
    public void Quote_freezes_gift_choices_and_rejects_duplicate_or_excessive_rows()
    {
        var row = new CheckoutGiftSelection(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid());
        var rows = new List<CheckoutGiftSelection> { row };
        var request = new CheckoutAssessmentRequest(Guid.NewGuid(), 1, GiftSelections: rows);
        var frozen = PromotionCheckoutV2Validation.FreezeQuote(request, 1);
        rows.Clear();
        Assert.Equal(row, Assert.Single(frozen.GiftSelections!));
        Assert.Throws<ContractOperationException>(() => PromotionCheckoutV2Validation.FreezeQuote(
            request with { GiftSelections = [row, row] }, 2));
        Assert.Throws<ContractOperationException>(() => PromotionCheckoutV2Validation.FreezeQuote(
            request with { GiftSelections = [row, row with { BenefitId = Guid.NewGuid() }] }, 1));
    }
}
