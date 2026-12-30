using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderPromotionPayableV2Tests
{
    [Fact]
    public void Payable_identity_binds_tax_and_allocation_material_not_row_order()
    {
        var cart = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        var identity = new PromotionQuoteIdentity(cart, 3, "IRR", 0, 1, new string('a', 64), 2,
            new string('b', 64), new string('c', 64), now, now.AddMinutes(2), 1, Guid.NewGuid());
        var proposal = new PromotionQuoteProposal(identity, Guid.NewGuid(), Guid.NewGuid(), 1,
            new string('d', 64), [], [], [], [], [], 120, 100, 20, 10);
        var a = new CheckoutDirectory.PromotionPayableTaxRow(Guid.NewGuid(), Guid.NewGuid(), "Taxable", 9m, 9);
        var b = new CheckoutDirectory.PromotionPayableTaxRow(Guid.NewGuid(), Guid.NewGuid(), "Exempt", 0m, 0);
        var first = CheckoutDirectory.CreatePromotionPayableView(proposal, [a, b]);
        var same = CheckoutDirectory.CreatePromotionPayableView(proposal, [b, a]);
        Assert.Equal("119", first.FinalPayableMinor);
        Assert.Equal(first.Fingerprint, same.Fingerprint);
        var changed = CheckoutDirectory.CreatePromotionPayableView(proposal, [a with { RuleId = Guid.NewGuid() }, b]);
        Assert.NotEqual(first.Fingerprint, changed.Fingerprint);
        var updated = CheckoutDirectory.CreatePromotionPayableView(proposal with
        {
            Identity = identity with { CartVersion = 4 }
        }, [a, b]);
        Assert.NotEqual(first.Fingerprint, updated.Fingerprint);
        var selection = new CheckoutDirectory.PromotionPayableSelection(Guid.NewGuid(), [], Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), null, null, []);
        var selected = CheckoutDirectory.CreatePromotionPayableView(proposal, [a, b], selection);
        var changedCoupon = CheckoutDirectory.CreatePromotionPayableView(proposal, [a, b],
            selection with { ProtectedCouponReference = Guid.NewGuid() });
        var changedDestination = CheckoutDirectory.CreatePromotionPayableView(proposal, [a, b],
            selection with { CityId = Guid.NewGuid() });
        Assert.NotEqual(selected.Fingerprint, changedCoupon.Fingerprint);
        Assert.NotEqual(selected.Fingerprint, changedDestination.Fingerprint);
    }
}
