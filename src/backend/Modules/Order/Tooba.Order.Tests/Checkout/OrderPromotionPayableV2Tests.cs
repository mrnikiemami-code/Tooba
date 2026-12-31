using Tooba.BuildingBlocks;
using Tooba.Order.Application.Checkout.Process;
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
        var lineA = Guid.NewGuid();
        var lineB = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var benefit = Guid.NewGuid();
        var proposal = new PromotionQuoteProposal(identity, Guid.NewGuid(), Guid.NewGuid(), 1,
            new string('d', 64),
            [new(lineA, seller, Guid.NewGuid(), 1, 0, 100, 80, [new(benefit, 1, 1, 100, 20, 80)]),
             new(lineB, seller, Guid.NewGuid(), 1, 0, 20, 20, [])],
            [new(Guid.NewGuid(), seller, 1, [lineA, lineB], 20, 10, [new(benefit, 10)])],
            [], [], [], 120, 100, 20, 10);
        var a = new CheckoutDirectory.PromotionPayableTaxRow(lineA, Guid.NewGuid(), "Taxable", 9m, 9);
        var b = new CheckoutDirectory.PromotionPayableTaxRow(lineB, Guid.NewGuid(), "Exempt", 0m, 0);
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
    [Fact]
    public void Verified_negative_price_rounds_base_once_without_a_campaign_or_discount()
    {
        var now = DateTimeOffset.UnixEpoch;
        var cart = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var price = Guid.NewGuid();
        var method = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var identity = new PromotionQuoteIdentity(cart, 3, "IRR", 0, 1, "policy", 2, "proposal", "material",
            now, now.AddMinutes(2), 1, method);
        var capture = new OrderQuoteOwnerCapture(cart, 3, "IRR", 0, 1, method,
            [new(a, seller, price, 1, 0, 3, 2.4m), new(b, seller, price, 1, 0, 2, 1.7m)],
            [new(Guid.NewGuid(), seller, 1, [a, b], 10)], [], QuantityRoundingMode.Nearest);
        var result = CheckoutDirectory.PromotionPayableBasis.FromVerifiedNegative(identity, capture, QuantityRoundingMode.Nearest);
        Assert.True(result.IsNoEligible);
        Assert.Equal(4, result.MerchandiseNetMinor);
        Assert.Equal(10, result.ShippingNetMinor);
        Assert.All(result.Lines, line => Assert.Equal(line.OriginalMinor, line.RemainingMinor));
        Assert.Equal(2, result.Lines.Single(l => l.LineId == b).RemainingMinor);
    }
}
