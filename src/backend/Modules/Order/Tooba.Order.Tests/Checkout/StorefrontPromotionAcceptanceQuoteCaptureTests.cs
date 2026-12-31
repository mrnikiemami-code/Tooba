using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class StorefrontPromotionAcceptanceQuoteCaptureTests
{
    [Fact]
    public void H0_source_capture_keeps_actual_price_tax_shipping_and_owner_facts_from_one_quote()
    {
        var f = Fixture();
        var capture = CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable);
        Assert.NotNull(capture);
        Assert.Equal(f.Payable.Fingerprint, capture!.Payable.Fingerprint);
        Assert.Equal(99L, capture.AcceptedPayableMinor);
        Assert.Equal(f.Actor, capture.ActorUserId);
        var line = Assert.Single(capture.PaidLines);
        Assert.Equal(f.Cart.Lines[0].PriceId!.Value, line.PriceId);
        Assert.Equal(f.Cart.Lines[0].OfferId, line.OfferId);
        Assert.Equal(f.Cart.Lines[0].ReservationId, line.ExistingReservationId);
        Assert.Equal(100L, line.OriginalMinor);
        Assert.Equal(80L, line.NetMinor);
        Assert.Equal(9L, line.TaxMinor);
        Assert.Equal(f.Taxes[0].RuleId, line.TaxRuleId);
        var group = Assert.Single(capture.ShippingGroups);
        Assert.Equal(20L, group.OriginalMinor);
        Assert.Equal(10L, group.NetMinor);
        Assert.Equal(20m, group.Plan.ShippingCharge); // original Shipping owner fee is not rewritten
        Assert.Same(f.Selection.ShippingGroups[0].AcceptedEvidence, group.Plan.AcceptedEvidence);
        Assert.Equal(f.Delivery, capture.Delivery);
    }

    [Fact]
    public void H0_capture_denies_changed_actor_missing_tax_group_evidence_or_payable_mismatch()
    {
        var f = Fixture();
        Assert.Null(CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, Guid.NewGuid(), f.Owner, f.Basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable));
        Assert.Null(CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            [], f.Selection, f.Delivery, f.Payable));
        var missingShippingEvidence = f.Selection with
        { ShippingGroups = [f.Selection.ShippingGroups[0] with { AcceptedEvidence = null }] };
        Assert.Null(CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            f.Taxes, missingShippingEvidence, f.Delivery, f.Payable));
        Assert.Null(CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable with { FinalPayableMinor = "100" }));
        Assert.Null(CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner,
            f.Basis with { IsNoEligible = true }, f.Taxes, f.Selection, f.Delivery, f.Payable));
    }

    private static (Guid Actor, CartSnapshot Cart, OrderQuoteOwnerCapture Owner,
        CheckoutDirectory.PromotionPayableBasis Basis, CheckoutDirectory.PromotionPayableTaxRow[] Taxes,
        CheckoutDirectory.PromotionPayableSelection Selection, StorefrontPromotionCapturedDelivery Delivery,
        StorefrontPromotionPayableView Payable) Fixture()
    {
        // Isolated original owner facts; not an authenticated runtime, signed plan, hold, payment or authority.
        var actor = Guid.NewGuid();
        var cartId = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var price = Guid.NewGuid();
        var line = Guid.NewGuid();
        var group = Guid.NewGuid();
        var method = Guid.NewGuid();
        var benefit = Guid.NewGuid();
        var now = ShippingGroupAcceptedEvidenceTests.Now;
        var date = new DateOnly(2026, 10, 29);
        var identity = new PromotionQuoteIdentity(cartId, 3, "IRR", 0, 1, new string('a', 64), 2,
            new string('b', 64), new string('c', 64), now, now.AddMinutes(2), 1, method);
        var cart = new CartSnapshot(cartId, CartStatus.Active, CartAccessKind.Authenticated, actor, "IR", "IRR",
            default, now.AddHours(1), CartConversionIntent.None, 3,
            [new(line, Guid.NewGuid(), Guid.NewGuid(), seller, 1, Guid.NewGuid(), 100, "IRR", true, price, now)]);
        var owner = new OrderQuoteOwnerCapture(cartId, 3, "IRR", 0, 1, method,
            [new(line, seller, price, 1, 0, 100, 100m)], [new(group, seller, 1, [line], 20)], [],
            QuantityRoundingMode.Nearest);
        var proposal = new PromotionQuoteProposal(identity, Guid.NewGuid(), Guid.NewGuid(), 1, new string('d', 64),
            [new(line, seller, price, 1, 0, 100, 80, [new(benefit, 1, 1, 100, 20, 80)])],
            [new(group, seller, 1, [line], 20, 10, [new(benefit, 10)])], [], [], [], 100, 80, 20, 10);
        var tax = new CheckoutDirectory.PromotionPayableTaxRow(line, Guid.NewGuid(), "Taxable", 9m, 9);
        var evidence = ShippingGroupAcceptedEvidenceTests.Evidence(Guid.NewGuid(), Guid.NewGuid(), 20m, 0m,
            owner: ShippingGroupOwner.Marketplace());
        var plan = new OrderShippingGroupPlan(group, seller, "post:standard", null, null, "fixture", null,
            20m, "IRR", date, date, "09:00-17:00", 2, [line], evidence);
        var selection = new CheckoutDirectory.PromotionPayableSelection(null, [], Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), null, null, [plan]);
        var delivery = new StorefrontPromotionCapturedDelivery(null, selection.CountryId, selection.AreaId,
            selection.CityId, selection.ServiceAreaId, "fixture", "fixture", "", "", "", "", "", "", null);
        var payable = CheckoutDirectory.CreatePromotionPayableView(proposal, [tax], selection);
        return (actor, cart, owner, CheckoutDirectory.PromotionPayableBasis.FromQuoted(proposal), [tax], selection,
            delivery, payable);
    }
}
