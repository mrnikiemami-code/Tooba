using System.Text.Json;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderPromotionCheckoutPreparedMaterialReaderTests
{
    [Fact]
    public void Locator_binds_exact_owner_checkout_proposal_and_payable_but_is_not_approval()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var actor = Guid.NewGuid();
        var scope = new OrderPromotionIntentScope("deployment", "Marketplace", null, Guid.NewGuid(), "IR");
        var key = StorefrontPromotionAcceptanceHandoff.StableKey(scope, actor, Guid.NewGuid());
        var selection = new OrderPromotionIntentSelections(new("IRR", Guid.NewGuid()), 2, []);
        var reference = "s15:" + new string('a', 64);
        var binding = new OrderPromotionCheckoutAcceptanceBinding(key, scope, actor, 12, "click",
            new string('b', 64), new string('c', 64), new string('d', 64), reference, "IRR", 0,
            now.AddMinutes(2), false, selection);
        var material = new OrderPromotionAcceptedMaterial(2, scope, new string('e', 64), new string('f', 64),
            1, "IRR", 0, now.AddSeconds(-10), now.AddMinutes(1), reference, selection);
        var prepared = new OrderPromotionCheckoutPreparedMaterial(key, 12, 2, 1, new string('1', 64), material);
        var locator = new OrderPromotionCheckoutPreparedMaterialReader.Locator(
            OrderPromotionCheckoutPreparedMaterialReader.Purpose, reference, binding.ProposalId,
            binding.ProposalMaterialFingerprint, binding.PayableFingerprint, prepared);
        byte[] Bytes(OrderPromotionCheckoutPreparedMaterialReader.Locator value) => JsonSerializer.SerializeToUtf8Bytes(value);
        var decoded = OrderPromotionCheckoutPreparedMaterialReader.Decode(Bytes(locator), binding, now);
        Assert.NotNull(decoded);
        Assert.Equal(key, decoded.Key);
        Assert.Equal(prepared.AcceptedPlanFingerprint, decoded.AcceptedPlanFingerprint);
        Assert.Null(OrderPromotionCheckoutPreparedMaterialReader.Decode(
            Bytes(locator with { PayableFingerprint = new string('2', 64) }), binding, now));
        Assert.Null(OrderPromotionCheckoutPreparedMaterialReader.Decode(
            Bytes(locator with { Prepared = prepared with { Key = key with { ClaimId = Guid.NewGuid() } } }), binding, now));
        Assert.Null(OrderPromotionCheckoutPreparedMaterialReader.Decode(Bytes(locator), binding with { IsNoEligible = true }, now));
        Assert.Null(OrderPromotionCheckoutPreparedMaterialReader.Decode(Bytes(locator), binding, now.AddMinutes(2)));
    }
}
