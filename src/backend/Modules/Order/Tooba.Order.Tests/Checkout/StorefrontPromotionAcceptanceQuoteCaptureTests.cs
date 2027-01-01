using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Domain.Enums;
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

    [Fact]
    public void H0_codec_restores_exact_original_shipping_owner_carrier_and_dispatch_without_a_fresh_quote()
    {
        var f = Fixture(extendedEvidence: true);
        var capture = CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable)!;
        var envelope = new OrderPromotionCheckoutCaptureEnvelope(OrderPromotionCheckoutCaptureCodec.SchemaVersion, Binding(capture), capture,
            capture.Identity.ValidFrom.AddSeconds(1));
        var encoded = OrderPromotionCheckoutCaptureCodec.Encode(envelope, 64 * 1024);
        Assert.NotNull(encoded);
        var read = OrderPromotionCheckoutCaptureCodec.Decode(encoded!.Payload, encoded.Fingerprint, 64 * 1024);
        Assert.NotNull(read);
        Assert.Equal(capture.Payable, read!.Capture.Payable);
        Assert.Equal(capture.Delivery, read.Capture.Delivery);
        Assert.Equal(envelope.Binding.Key, read.Binding.Key);
        Assert.Equal(envelope.CapturedAt, read.CapturedAt);
        var original = capture.ShippingGroups[0].Plan.AcceptedEvidence!;
        var restored = read.Capture.ShippingGroups[0].Plan.AcceptedEvidence!;
        Assert.Equal(original.SnapshotId, restored.SnapshotId);
        Assert.Equal(original.SourceRevision, restored.SourceRevision);
        Assert.Equal(original.Owner.Kind, restored.Owner.Kind);
        Assert.Equal(original.CarrierQuote!.ProviderReference, restored.CarrierQuote!.ProviderReference);
        Assert.Equal(original.CarrierQuote.FreshUntilUtc, restored.CarrierQuote.FreshUntilUtc);
        Assert.Equal(original.PlannedDispatch!.ScheduleSourceRevision, restored.PlannedDispatch!.ScheduleSourceRevision);
        Assert.Equal(original.PlannedDispatch.HandoffOpenTicks, restored.PlannedDispatch.HandoffOpenTicks);
        Assert.Equal(encoded.Fingerprint, OrderPromotionCheckoutCaptureCodec.Encode(read, 64 * 1024)!.Fingerprint);
    }

    [Fact]
    public void H0_codec_rejects_changed_original_payload_wrong_amount_and_expired_fresh_capture()
    {
        var f = Fixture();
        var capture = CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable)!;
        var envelope = new OrderPromotionCheckoutCaptureEnvelope(OrderPromotionCheckoutCaptureCodec.SchemaVersion, Binding(capture), capture,
            capture.Identity.ValidFrom.AddSeconds(1));
        var encoded = OrderPromotionCheckoutCaptureCodec.Encode(envelope, 64 * 1024)!;
        var tampered = encoded.Payload.Replace("\"RecipientName\":\"fixture\"", "\"RecipientName\":\"changed\"");
        Assert.NotEqual(encoded.Payload, tampered);
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Decode(tampered, encoded.Fingerprint, 64 * 1024));
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Decode(encoded.Payload, encoded.Fingerprint, 1));
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Encode(envelope with { CapturedAt = capture.Identity.ValidUntil }, 64 * 1024));
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Encode(envelope with
        { Capture = capture with { AcceptedPayableMinor = capture.AcceptedPayableMinor + 1 } }, 64 * 1024));
        var fake = new string('f', 64);
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Encode(envelope with
        {
            Binding = envelope.Binding with { PayableFingerprint = fake },
            Capture = capture with { Payable = capture.Payable with { Fingerprint = fake } }
        }, 64 * 1024));
    }

    [Fact]
    public void H0_original_store_replays_exact_material_but_rejects_changed_binding_or_delivery()
    {
        var f = Fixture();
        var capture = CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable)!;
        var binding = Binding(capture);
        var envelope = new OrderPromotionCheckoutCaptureEnvelope(OrderPromotionCheckoutCaptureCodec.SchemaVersion, binding, capture,
            capture.Identity.ValidFrom.AddSeconds(1));
        var encoded = OrderPromotionCheckoutCaptureCodec.Encode(envelope, 64 * 1024)!;
        var original = new OriginalOrderPromotionCheckoutCapture(envelope, encoded.Fingerprint);
        var replay = OrderPromotionCheckoutCaptureStore.CompareOriginal(original, binding, capture, 64 * 1024);
        Assert.Equal(OrderPromotionCheckoutCaptureOutcome.Replayed, replay.Outcome);
        Assert.Same(original, replay.Original);
        var changedBinding = OrderPromotionCheckoutCaptureStore.CompareOriginal(original,
            binding with { IdempotencyKey = "changed" }, capture, 64 * 1024);
        Assert.Equal(OrderPromotionCheckoutCaptureOutcome.Conflict, changedBinding.Outcome);
        Assert.Null(changedBinding.Original);
        var changedDelivery = OrderPromotionCheckoutCaptureStore.CompareOriginal(original, binding,
            capture with { Delivery = capture.Delivery with { RecipientName = "changed" } }, 64 * 1024);
        Assert.Equal(OrderPromotionCheckoutCaptureOutcome.Conflict, changedDelivery.Outcome);
        Assert.Null(changedDelivery.Original);
    }

    [Fact]
    public void H0_v2_retains_original_benefit_and_gift_proposal_not_just_net_amount()
    {
        var f = Fixture();
        var original = f.Basis.OriginalProposal!;
        var gift = new PromotionQuoteGift(new(original.CampaignId, original.RevisionId, original.TermsFingerprint,
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid(), null, null, 2m, 0);
        // Automatic gift is not present in the explicit selections. It must still survive H0.
        var basis = CheckoutDirectory.PromotionPayableBasis.FromQuoted(original with { Gifts = [gift] });
        var capture = CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable)!;
        var proposal = capture.OriginalProposal!;
        Assert.NotNull(proposal);
        var envelope = new OrderPromotionCheckoutCaptureEnvelope(OrderPromotionCheckoutCaptureCodec.SchemaVersion,
            Binding(capture), capture, capture.Identity.ValidFrom.AddSeconds(1));
        var encoded = OrderPromotionCheckoutCaptureCodec.Encode(envelope, 64 * 1024)!;
        var recovered = OrderPromotionCheckoutCaptureCodec.Decode(encoded.Payload, encoded.Fingerprint, 64 * 1024)!;
        Assert.Equal(proposal.CampaignId, recovered.Capture.OriginalProposal!.CampaignId);
        Assert.Equal(proposal.Lines[0].Awards[0], recovered.Capture.OriginalProposal.Lines[0].Awards[0]);
        Assert.Empty(recovered.Capture.GiftSelections);
        Assert.Equal(gift, Assert.Single(recovered.Capture.OriginalProposal.Gifts));
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Encode(envelope with
        { Capture = capture with { OriginalProposal = null } }, 64 * 1024));
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Encode(envelope with
        {
            Capture = capture with { OriginalProposal = proposal with
            { Lines = [proposal.Lines[0] with { RemainingMinor = proposal.Lines[0].RemainingMinor + 1 }] } }
        }, 64 * 1024));
        Assert.Null(OrderPromotionCheckoutCaptureCodec.Encode(envelope with { SchemaVersion = 1 }, 64 * 1024));
    }

    [Fact]
    public void H0_H1_materialization_identifies_same_real_destinations_and_denies_changed_original_award()
    {
        var f = Fixture();
        var capture = CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, f.Basis,
            f.Taxes, f.Selection, f.Delivery, f.Payable)!;
        var binding = Binding(capture);
        var at = capture.Identity.ValidFrom.AddSeconds(1);
        var envelope = new OrderPromotionCheckoutCaptureEnvelope(OrderPromotionCheckoutCaptureCodec.SchemaVersion,
            binding, capture, at);
        var original = new OriginalOrderPromotionCheckoutCapture(envelope,
            OrderPromotionCheckoutCaptureCodec.Encode(envelope, 64 * 1024)!.Fingerprint);
        var proposal = capture.OriginalProposal!;
        var key = binding.Key;
        var planHash = new string('e', 64);
        var material = new OrderPromotionAcceptedMaterial(1, binding.Scope, proposal.Identity.PolicyFingerprint,
            planHash, proposal.Identity.Generation, binding.Currency, binding.CurrencyScale, proposal.Identity.ValidFrom,
            binding.QuoteValidUntil, binding.AcceptanceReference, binding.Selections);
        var authority = new OrderPromotionReserveAuthority(key.OperationId, key.IntentId, key.ClaimId,
            key.CheckoutId, key.CartId, binding.CartVersion, 1, Guid.NewGuid(), binding.ActorUserId,
            planHash, proposal.Identity.PolicyVersion, material, false);
        var claim = new PromotionClaimSnapshot(key.ClaimId, key.CheckoutId, PromotionClaimStatus.Reserved, 1, binding.QuoteValidUntil);
        var eventId = Guid.NewGuid();
        var reserve = new OrderPromotionReserveReceipt(key.OperationId, key.ClaimId, key.CheckoutId, 1, claim.ExpiresAt, eventId, null);
        var paid = proposal.Lines[0];
        var a = paid.Awards[0];
        var g = proposal.ShippingGroups[0];
        var b = g.Awards[0];
        var merchandise = new PromotionClaimAwardAllocation(0, a.BenefitId, PromotionClaimAllocationDimension.Merchandise,
            a.DiscountMinor, planHash, [], [new(paid.LineId, paid.SellerId, paid.PriceId, null, null, null,
                paid.QuantityPrecision, a.MatchedQuantityScaled, a.ConsumedQuantityScaled, paid.OriginalMinor,
                a.PreBenefitMinor, a.DiscountMinor, a.RemainingMinor)], [], null, null, [], [], [], []);
        var shipping = new PromotionClaimAwardAllocation(1, b.BenefitId, PromotionClaimAllocationDimension.Shipping,
            b.DiscountMinor, planHash, [], [], [new(g.GroupId, g.SellerId, g.SelectionRevision,
                capture.ShippingGroups[0].Plan.MethodCode, Guid.NewGuid(), "platform", "capture", 1, "quote",
                proposal.Identity.ValidFrom, proposal.Identity.ValidUntil, g.OriginalMinor, b.DiscountMinor, g.PaidLineIds)],
            null, null, [], [], [], []);
        // Fixtures are only typed inputs to the pure join; no actual manifest, signed facts or owner I/O.
        var h1 = new PromotionClaimAllocationsSnapshot(1, claim,
            new(key.OperationId, key.ClaimId, claim, eventId), key.CartId, binding.CartVersion, key.IntentId,
            planHash, planHash, proposal.Identity.PolicyFingerprint, proposal.Identity.PolicyVersion,
            proposal.Identity.Generation, binding.Currency, binding.CurrencyScale,
            new(proposal.CampaignId, proposal.RevisionId, proposal.CommercialRevision, 1, 1, proposal.TermsFingerprint, planHash, planHash),
            planHash, [merchandise, shipping]);
        var first = OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, at, 100)!;
        Assert.NotNull(first);
        var replay = OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, at, 100)!;
        Assert.Equal(key.CheckoutId, first.CheckoutId);
        Assert.Equal(first.PaidLines[0], replay.PaidLines[0]);
        Assert.Equal(first.SellerOrderIds[paid.SellerId], first.PaidLines[0].SellerOrderId);
        Assert.Equal(g.GroupId, first.ShippingGroups[0].OrderShippingGroupId);
        Assert.Equal(first.PaidLines[0].OrderLineId, Assert.Single(first.ShippingGroups[0].OrderLineIds));
        Assert.Null(OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve,
            h1 with { Awards = [merchandise with { BenefitId = Guid.NewGuid() }, shipping] }, at, 100));
        Assert.Null(OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve,
            h1 with { CurrentClaim = claim with { Status = PromotionClaimStatus.Consumed } }, at, 100));
        Assert.Null(OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, at, 1));
    }

    [Fact]
    public void Verified_negative_H0_H2_builds_actual_checkout_without_legacy_price_or_claim()
    {
        var f = Fixture();
        var basis = CheckoutDirectory.PromotionPayableBasis.FromVerifiedNegative(f.Basis.Identity, f.Owner, QuantityRoundingMode.Nearest);
        var payable = CheckoutDirectory.CreatePromotionPayableView(basis, f.Taxes, f.Selection);
        var capture = CheckoutDirectory.CreateAcceptanceQuoteCapture(f.Cart, f.Actor, f.Owner, basis,
            f.Taxes, f.Selection, f.Delivery, payable)!;
        var binding = Binding(capture);
        var at = capture.Identity.ValidFrom.AddSeconds(1);
        var envelope = new OrderPromotionCheckoutCaptureEnvelope(OrderPromotionCheckoutCaptureCodec.SchemaVersion, binding, capture, at);
        var original = new OriginalOrderPromotionCheckoutCapture(envelope,
            OrderPromotionCheckoutCaptureCodec.Encode(envelope, 64 * 1024)!.Fingerprint);
        var map = OrderPromotionCheckoutMaterializationIdentity.Create(original, null, null, null, at, 100)!;
        var paid = Assert.Single(capture.PaidLines);
        var destination = Assert.Single(map.PaidLines);
        var group = Assert.Single(map.ShippingGroups);
        var ship = Assert.Single(capture.ShippingGroups);
        var quantity = new OrderHistoricalQuantity(Guid.NewGuid(), 0, 1, 1);
        var tax = new OrderHistoricalTaxSlice(Guid.NewGuid(), paid.TaxRuleId, "fixture-revision",
            "fixture-policy", paid.TaxOutcome, paid.NetMinor, paid.TaxMinor);
        var shippingTax = new OrderHistoricalTaxSlice(Guid.NewGuid(), Guid.NewGuid(), "fixture-revision",
            "fixture-policy", "Exempt", ship.NetMinor, 0);
        var hold = Guid.NewGuid();
        var line = new OrderHistoricalFinancialLine(destination.OrderLineId, paid.CartLineId, paid.OfferId,
            paid.PriceId, OrderHistoricalLineKind.PaidItem, quantity, paid.OriginalMinor, 0, paid.NetMinor,
            [tax], null, null, hold, "fixture-hold");
        var shipping = new OrderHistoricalShippingCharge(group.OrderShippingGroupId, group.SourceGroupId,
            ship.Plan.MethodCode, "fixture-quote", ship.OriginalMinor, 0, ship.NetMinor, group.OrderLineIds, [shippingTax]);
        var seller = new OrderHistoricalSellerFinancialSnapshot(destination.SellerOrderId, paid.SellerPartyId,
            "", capture.AcceptedPayableMinor, [line], [shipping], [], [], []);
        var history = new OrderHistoricalFinancialSnapshot(1, binding.Key.CheckoutId, binding.Key.CartId, binding.CartVersion,
            binding.Scope, binding.AcceptanceReference, binding.PayableFingerprint, "", binding.Currency, binding.CurrencyScale,
            capture.Identity.PolicyVersion, capture.Identity.PolicyFingerprint, capture.Identity.PaymentMethodId!.Value,
            at, true, null, [seller], []);
        // Synthetic isolated owner facts: no DB, approved tax policy, actual hold or authority is asserted.
        var owners = new OrderPromotionCheckoutOwnerFacts(Guid.NewGuid(), "fixture-buyer", OrderMode.OnlinePurchase,
            new Dictionary<Guid, string> { [destination.SellerOrderId] = "fixture-number" },
            [new(destination.OrderLineId, paid.OfferId, paid.CatalogVariantId, paid.PriceId, quantity,
                "piece", "piece", null, true, 7, "fixture-return", "fixture-label",
                tax, paid.TaxRate, 0, "fixture-tax-result", hold, "fixture-hold", null, "fixture-physical")],
            [new(group.OrderShippingGroupId, ship.Plan, group.OrderLineIds, "fixture-quote",
                [shippingTax], "fixture-shipping", null)], [], "");
        var created = OrderPromotionCheckoutAggregateFactory.Create(original, null, null, null, history, owners, at, 100);
        Assert.NotNull(created);
        Assert.Equal(binding.Key.CheckoutId, created!.Checkout.CheckoutId);
        Assert.Equal(destination.OrderLineId, created.Checkout.SellerOrders.Single().Lines.Single().LineId);
        Assert.Equal(129m, created.Checkout.SellerOrders.Single().GrandTotalSnapshot + created.Checkout.ShippingAmount);
        Assert.Null(created.History.Claim);
        Assert.NotEmpty(created.History.SnapshotFingerprint);
        Assert.True(OrderHistoricalFinancialSnapshotStore.MatchesCheckout(original, created.Checkout, created.History));
        var sellerIds = created.Checkout.SellerOrders.Select(s => s.SellerOrderId).ToArray();
        var encodedHistory = OrderHistoricalFinancialSnapshotCodec.Encode(created.History, sellerIds,
            capture.AcceptedPayableMinor, 64 * 1024, 100)!;
        Assert.NotNull(encodedHistory);
        Assert.NotNull(OrderHistoricalFinancialSnapshotCodec.Decode(encodedHistory.Payload, encodedHistory.PayloadFingerprint,
            created.History.SnapshotFingerprint, sellerIds, capture.AcceptedPayableMinor, 64 * 1024, 100));
        Assert.Null(OrderHistoricalFinancialSnapshotCodec.Decode(encodedHistory.Payload, encodedHistory.PayloadFingerprint,
            created.History.SnapshotFingerprint, [Guid.NewGuid()], capture.AcceptedPayableMinor, 64 * 1024, 100));
        Assert.Null(OrderHistoricalFinancialSnapshotCodec.Decode(encodedHistory.Payload + " ", encodedHistory.PayloadFingerprint,
            created.History.SnapshotFingerprint, sellerIds, capture.AcceptedPayableMinor, 64 * 1024, 100));
        Assert.Null(OrderPromotionCheckoutAggregateFactory.Create(original, null, null, null,
            history with { Sellers = [seller with { Lines = [line with { OfferId = Guid.NewGuid() }] }] }, owners, at, 100));
        Assert.Null(OrderPromotionCheckoutAggregateFactory.Create(original, null, null, null,
            history, owners with { Lines = [] }, at, 100));
    }

    private static OrderPromotionCheckoutAcceptanceBinding Binding(StorefrontPromotionAcceptanceQuoteCapture c) =>
        new(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), c.Identity.CartId),
            new("deployment", "Marketplace", null, Guid.NewGuid(), c.Market), c.ActorUserId, c.Identity.CartVersion,
            "fixture-idempotency", c.Identity.ProposalId, c.Identity.MaterialFingerprint, c.Payable.Fingerprint,
            "s15:" + new string('a', 64), c.Identity.Currency, c.Identity.CurrencyScale, c.Identity.ValidUntil,
            c.IsNoEligible, new(new(c.Identity.Currency, c.Identity.PaymentMethodId!.Value),
                c.Identity.ShippingSelectionRevision, [], c.ProtectedCouponReference));

    private static (Guid Actor, CartSnapshot Cart, OrderQuoteOwnerCapture Owner,
        CheckoutDirectory.PromotionPayableBasis Basis, CheckoutDirectory.PromotionPayableTaxRow[] Taxes,
        CheckoutDirectory.PromotionPayableSelection Selection, StorefrontPromotionCapturedDelivery Delivery,
        StorefrontPromotionPayableView Payable) Fixture(bool extendedEvidence = false)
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
        var carrier = extendedEvidence ? ShippingGroupAcceptedCarrierQuote.Create("fixture", Guid.NewGuid(), 1,
            "7", new string('e', 64), "IRR", 20m, 20m, 0m, 0m, 0m, 0m, now, now.AddMinutes(15),
            "101", "202", 100m, 100m, 1m, 1m, 1m, "fixture-reference") : null;
        var dispatch = extendedEvidence ? ShippingGroupPlannedDispatch.Create(date.AddDays(-1),
            new TimeOnly(9, 0).Ticks, new TimeOnly(17, 0).Ticks, "Asia/Tehran", 1, 1, Guid.NewGuid(), 3_000_000_001L)
            : null;
        var evidence = ShippingGroupAcceptedEvidenceTests.Evidence(Guid.NewGuid(), Guid.NewGuid(), 20m, 0m,
            formatVersion: extendedEvidence ? ShippingGroupAcceptedEvidence.CarrierScheduleFormatVersion
                : ShippingGroupAcceptedEvidence.SupportedFormatVersion,
            owner: ShippingGroupOwner.Marketplace(), carrierQuote: carrier, plannedDispatch: dispatch);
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
