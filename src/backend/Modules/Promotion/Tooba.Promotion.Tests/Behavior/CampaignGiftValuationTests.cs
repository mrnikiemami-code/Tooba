using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts;
using Tooba.Localization.Contracts.Ports;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// S11 reference-Offer gift/bundle rules: valid authorized reference Offers, immutable commitment
/// basis at confirmation, zero customer charge and preserved external bundle inventory checks.
/// </summary>
public sealed class CampaignGiftReferenceOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Seller = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996701");
    private static readonly Guid OtherParty = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996703");
    private static readonly Guid Offer = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996705");
    private static readonly Guid ComponentOne = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996706");
    private static readonly Guid ComponentTwo = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996707");
    private static readonly Guid BundleId = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996710");

    [Fact]
    public async Task Bundle_gift_uses_valid_reference_offer_and_records_commitment()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        SeedBundleFacts(facts);
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        var priceId = Guid.NewGuid();
        facts.Prices[Offer] = new PriceQuote(priceId, Offer, "IR", SalesChannel.Marketplace, 45000m, "IRR", true,
            true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var plan = SellerPlan();
        var benefit = GiftBundleBenefit(benefitId, rowId, Offer, BundleId, 1, 2m);

        var draft = await store.SaveDraftAsync(scope, 1, "Bundle gift", Now.AddMinutes(-1), null, "IR",
            Document(benefit, plan), default);
        Assert.Contains("GATE-BUNDLE-CATALOG-CONTRACT", draft.PublishBlockers);
        Assert.Contains("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", draft.ActivationBlockers);
        await store.ValidateExternalFactsAsync(draft.Document!, default);

        await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default);

        var savedBenefit = draft.Document!.Benefits.Single();
        var commitment = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(draft.RevisionId, commitment.RevisionId);
        Assert.Equal(savedBenefit.BenefitId, commitment.BenefitId);
        Assert.Equal(savedBenefit.GiftItems.Single().RowId, commitment.GiftItemId);
        Assert.Null(commitment.TierGiftId);
        Assert.Equal("bundle", commitment.RowKind);
        Assert.Equal(Offer, commitment.ReferenceOfferId);
        Assert.Equal(BundleId, commitment.BundleId);
        Assert.Equal(1L, commitment.BundleRevision);
        Assert.Equal(2m, commitment.Quantity);
        Assert.Equal(Seller, commitment.SupplierPartyId);
        Assert.Equal("supplier", commitment.Authority);
        Assert.Equal(draft.Document.FundingPlans.Single().PlanId, commitment.PlanId);
        Assert.Equal("IR", commitment.Market);
        Assert.Equal("IRR", commitment.Currency);
        Assert.Equal((int)SalesChannel.Marketplace, commitment.SalesChannel);
        Assert.Equal(priceId, commitment.PriceId);
        Assert.Equal(45000L, commitment.UnitPriceMinor);
        Assert.Equal(90000L, commitment.TotalMinor);
        Assert.Equal(0L, commitment.CustomerChargeMinor);
        Assert.Equal(Now, commitment.CommittedAt);

        var share = await db.Set<CampaignGiftCommitmentShare>().AsNoTracking().SingleAsync();
        Assert.Equal(commitment.CommitmentId, share.CommitmentId);
        Assert.Equal("seller", share.PartyType);
        Assert.Null(share.PartyId);
        Assert.Equal(10000, share.ShareBps);
        Assert.Equal(90000L, share.ShareAmountMinor);

        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 90000m, "IRR", true, true);
        var exact = await store.GetAsync(scope, default, draft.RevisionId);
        var frozen = Assert.Single(exact.GiftCommitments!);
        Assert.Equal(priceId, frozen.PriceId);
        Assert.Equal("45000", frozen.UnitPriceMinor);
        Assert.Equal("90000", frozen.TotalMinor);
        Assert.Equal("0", frozen.CustomerChargeMinor);
        Assert.Equal("90000", Assert.Single(frozen.Shares).ShareAmountMinor);
        var successor = await store.SaveDraftAsync(scope, 3, "New revision", Now.AddMinutes(-1), null, "IR",
            draft.Document!, default);
        Assert.NotEqual(draft.RevisionId, successor.RevisionId);
        var prior = await store.GetAsync(scope, default, draft.RevisionId);
        Assert.Equal("90000", Assert.Single(prior.GiftCommitments!).TotalMinor);
        Assert.Empty((await store.GetAsync(scope, default)).GiftCommitments!);
        var foreign = Guid.NewGuid();
        await Seed(db, foreign);
        await ExpectCode(() => store.GetAsync(new PromotionCampaignScope(foreign, Seller), default, draft.RevisionId),
            PromotionErrorCodes.Missing);
    }

    [Fact]
    public async Task Bundle_gift_rejects_missing_unauthorized_or_mismatched_reference_offer()
    {
        await using var db = new PromotionDbContext(Db());
        var facts = new Facts();
        SeedBundleFacts(facts);
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        var store = Store(db, facts);

        var missingCampaign = Guid.NewGuid();
        await Seed(db, missingCampaign);
        var rowId = Guid.NewGuid();
        var missing = GiftBundleBenefit(Guid.NewGuid(), rowId, Offer, BundleId, 1, 1m) with
        {
            GiftItems = [new GiftRowInput(rowId, "bundle", null, BundleId, 1, 1m)],
        };
        await ExpectCode(() => store.SaveDraftAsync(new PromotionCampaignScope(missingCampaign, Seller), 1,
            "Missing reference", Now.AddMinutes(-1), null, "IR", Document(missing), default),
            PromotionErrorCodes.CampaignValidation);

        var mismatchCampaign = Guid.NewGuid();
        await Seed(db, mismatchCampaign);
        facts.Offers[Offer] = OfferReference(Offer, OtherParty);
        await ExpectCode(() => store.SaveDraftAsync(new PromotionCampaignScope(mismatchCampaign, Seller), 1,
            "Mismatch", Now.AddMinutes(-1), null, "IR",
            Document(GiftBundleBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, BundleId, 1, 1m)), default),
            PromotionErrorCodes.CampaignValidation);

        var ineligibleCampaign = Guid.NewGuid();
        await Seed(db, ineligibleCampaign);
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, true, false, false, "NOT_GIFT");
        await ExpectCode(() => store.SaveDraftAsync(new PromotionCampaignScope(ineligibleCampaign, Seller), 1,
            "Ineligible", Now.AddMinutes(-1), null, "IR",
            Document(GiftBundleBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, BundleId, 1, 1m)), default),
            PromotionErrorCodes.CampaignValidation);

        var outsiderOffer = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996708");
        facts.Offers[outsiderOffer] = OfferReference(outsiderOffer, Seller);
        facts.GiftFacts[outsiderOffer] = new OfferGiftEligibilityFact(outsiderOffer, true, false, true, true);
        facts.GiftAvailability[outsiderOffer] = new OfferGiftAvailabilityFact(outsiderOffer, true, true, true, 5m);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        var nonMemberCampaign = Guid.NewGuid();
        await Seed(db, nonMemberCampaign);
        await ExpectCode(() => store.SaveDraftAsync(new PromotionCampaignScope(nonMemberCampaign, Seller), 1,
            "Same-seller non-member", Now.AddMinutes(-1), null, "IR",
            Document(GiftBundleBenefit(Guid.NewGuid(), Guid.NewGuid(), outsiderOffer, BundleId, 1, 1m)), default),
            PromotionErrorCodes.CampaignValidation);
    }

    [Fact]
    public async Task Bundle_gift_external_inventory_and_choose_n_gates_are_preserved()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        SeedBundleFacts(facts);
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var bundleBenefit = GiftBundleBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, BundleId, 1, 2m);
        var directBenefit = GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), ComponentOne, 3m);
        var draft = await store.SaveDraftAsync(scope, 1, "Bundle inventory", Now.AddMinutes(-1), null, "IR",
            DocumentWith([bundleBenefit, directBenefit], [SellerPlan()]), default);
        Assert.Contains("GATE-BUNDLE-CATALOG-CONTRACT", draft.PublishBlockers);

        // 2 bundle units need 4 of ComponentOne; the overlapping direct benefit needs 3 more = 7 total.
        facts.GiftAvailability[ComponentOne] = new OfferGiftAvailabilityFact(ComponentOne, true, true, true, 6m);
        await ExpectCode(() => store.ValidateExternalFactsAsync(draft.Document!, default),
            PromotionErrorCodes.CampaignValidation);
        facts.GiftAvailability[ComponentOne] = new OfferGiftAvailabilityFact(ComponentOne, true, true, true, 7m);
        await store.ValidateExternalFactsAsync(draft.Document!, default);

        facts.BundleAvailability[new BundleRevisionKey(BundleId, 1)] = new BundleAvailabilityFact(BundleId, 1, true,
            true, 1m,
            [
                new BundleAvailabilityComponent(ComponentOne, 2m, 8m, true),
                new BundleAvailabilityComponent(ComponentTwo, 1m, 8m, true),
            ]);
        await ExpectCode(() => store.ValidateExternalFactsAsync(draft.Document!, default),
            PromotionErrorCodes.CampaignValidation);

        var chooseCampaign = Guid.NewGuid();
        await Seed(db, chooseCampaign);
        var chooseBundleId = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996711");
        var chooseKey = new BundleRevisionKey(chooseBundleId, 1);
        facts.Bundles[chooseKey] = new BundleDefinitionReference(chooseBundleId, 1,
            BundleCompositionMode.ChooseN, Seller, "IRR", new string('b', 64),
            [
                new BundleComponent(ComponentOne, 1m, Seller), new BundleComponent(ComponentTwo, 1m, Seller),
                new BundleComponent(Offer, 1m, Seller),
            ],
            false, BundleCompositionPolicy.ChooseNGateCode);
        // Unsupported composition may exist historically in Catalog, but cannot be newly
        // admitted as a complete gift bundle in a Promotion draft.
        await ExpectCode(() => store.SaveDraftAsync(new PromotionCampaignScope(chooseCampaign, Seller), 1,
            "Choose", Now.AddMinutes(-1), null, "IR",
            Document(GiftBundleBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, chooseBundleId, 1, 1m)), default),
            PromotionErrorCodes.CampaignValidation);
    }

    [Fact]
    public async Task Bundle_gift_rechecks_non_reference_component_on_save_and_confirm()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        SeedBundleFacts(facts);
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace,
            45000m, "IRR", true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var document = Document(GiftBundleBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, BundleId, 1, 1m));

        facts.GiftFacts[ComponentTwo] = new OfferGiftEligibilityFact(ComponentTwo, true, true, false, false);
        await ExpectCode(() => store.SaveDraftAsync(scope, 1, "Bundle", Now.AddMinutes(-1), null,
            "IR", document, default), PromotionErrorCodes.CampaignValidation);
        Assert.Empty(await db.Set<CampaignContractRevision>().AsNoTracking().ToArrayAsync());

        facts.GiftFacts[ComponentTwo] = new OfferGiftEligibilityFact(ComponentTwo, true, false, true, true);
        facts.Offers[ComponentTwo] = OfferReference(ComponentTwo, OtherParty);
        await ExpectCode(() => store.SaveDraftAsync(scope, 1, "Bundle", Now.AddMinutes(-1), null,
            "IR", document, default), PromotionErrorCodes.CampaignValidation);
        facts.Offers[ComponentTwo] = OfferReference(ComponentTwo, Seller);

        var draft = await store.SaveDraftAsync(scope, 1, "Bundle", Now.AddMinutes(-1), null,
            "IR", document, default);
        facts.GiftFacts.Remove(ComponentTwo);
        await ExpectCode(() => store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed",
            null, null, default), PromotionErrorCodes.CampaignValidation);
        Assert.Empty(await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync());
        Assert.Empty(await db.Set<CampaignGiftCommitmentShare>().AsNoTracking().ToArrayAsync());
    }

    [Fact]
    public async Task Choice_stock_is_alternative_and_confirmation_does_not_reserve_or_require_stock()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        SeedBundleFacts(facts);
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, false, 0m);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 45000m, "IRR", true, true);
        facts.Prices[ComponentOne] = new PriceQuote(Guid.NewGuid(), ComponentOne, "IR", SalesChannel.Marketplace, 5000m, "IRR", true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefit = GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 1m) with
        {
            Family = "gift_choice", ChooseCount = 1,
            GiftItems = [new GiftRowInput(Guid.NewGuid(), "offer", Offer, null, null, 1m),
                new GiftRowInput(Guid.NewGuid(), "offer", ComponentOne, null, null, 1m)],
        };
        var draft = await store.SaveDraftAsync(scope, 1, "Choice", Now.AddMinutes(-1), null, "IR",
            Document(benefit), default);
        await store.ValidateExternalFactsAsync(draft.Document!, default);
        facts.GiftAvailability[ComponentOne] = new OfferGiftAvailabilityFact(ComponentOne, true, true, false, 0m);
        await ExpectCode(() => store.ValidateExternalFactsAsync(draft.Document!, default), PromotionErrorCodes.CampaignValidation);
        await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default);
        Assert.Equal(2, await db.Set<CampaignGiftCommitment>().AsNoTracking().CountAsync());
    }

    [Theory]
    [InlineData("IRR", 0, "123", 123L)]
    [InlineData("USD", 2, "1.23", 123L)]
    [InlineData("KWD", 3, "1.234", 1234L)]
    public async Task Confirmation_uses_active_registry_currency_precision(string currency, int scale,
        string amountText, long expectedMinor)
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Currencies.Clear();
        facts.Currencies.Add(new SystemCurrencyView(currency, currency, currency, scale, 0));
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace,
            decimal.Parse(amountText, System.Globalization.CultureInfo.InvariantCulture), currency, true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var document = Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 1m)) with { Currency = currency };
        var draft = await store.SaveDraftAsync(scope, 1, "Currency", Now.AddMinutes(-1), null, "IR", document, default);
        await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default);
        var commitment = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(expectedMinor, commitment.UnitPriceMinor);
        Assert.Equal(expectedMinor, commitment.TotalMinor);
        Assert.Equal(0L, commitment.CustomerChargeMinor);
        Assert.Equal(scale, commitment.CurrencyDecimalPlaces);
        facts.Currencies.Clear();
        db.ChangeTracker.Clear();
        var frozen = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(scale, frozen.CurrencyDecimalPlaces);
        Assert.Equal(expectedMinor, frozen.UnitPriceMinor);
        var exact = Assert.Single((await store.GetAsync(scope, default, draft.RevisionId)).GiftCommitments!);
        Assert.Equal(scale, exact.CurrencyDecimalPlaces);
        Assert.Equal(expectedMinor.ToString(System.Globalization.CultureInfo.InvariantCulture), exact.UnitPriceMinor);
    }

    [Fact]
    public async Task Confirmation_rejects_missing_currency_and_sub_minor_price_without_commitment()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Currencies.Clear();
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 1.234m, "USD", true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var document = Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 1m)) with { Currency = "USD" };
        var draft = await store.SaveDraftAsync(scope, 1, "Currency", Now.AddMinutes(-1), null, "IR", document, default);
        await ExpectCode(() => store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default),
            PromotionErrorCodes.CampaignConfirmRejected);
        facts.Currencies.Add(new SystemCurrencyView("USD", "US Dollar", "USD", 2, 0));
        await ExpectCode(() => store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default),
            PromotionErrorCodes.CampaignConfirmRejected);
        Assert.Empty(await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync());
        Assert.Empty(await db.Set<CampaignGiftCommitmentShare>().AsNoTracking().ToArrayAsync());
    }

    [Theory]
    [InlineData("0.000001", 1L)]
    [InlineData("2.500001", 2500001L)]
    public async Task Exact_six_digit_gift_quantity_survives_independent_document_and_commitment_read(
        string quantityText, long expectedTotal)
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var quantity = decimal.Parse(quantityText, System.Globalization.CultureInfo.InvariantCulture);
        var facts = new Facts { QuantityPrecision = 6, QuantityStep = 0.000001m };
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 1000000m, "IRR", true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var document = Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, quantity));
        var draft = await store.SaveDraftAsync(scope, 1, "Exact gift", Now.AddMinutes(-1), null, "IR", document, default);
        db.ChangeTracker.Clear();
        Assert.Equal(quantity, Assert.Single(Assert.Single((await store.GetAsync(scope, default)).Document!.Benefits).GiftItems).Quantity);
        await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default);
        db.ChangeTracker.Clear();
        var frozen = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(quantity, frozen.Quantity);
        Assert.Equal(expectedTotal, frozen.TotalMinor);
        Assert.Equal(0, frozen.CurrencyDecimalPlaces);
    }

    [Fact]
    public async Task Offer_quantity_respects_authoritative_product_precision_and_step()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts { QuantityPrecision = 2, QuantityStep = 0.25m };
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        foreach (var invalidQuantity in new[] { 0.1m, 0.251m })
            await ExpectCode(() => store.SaveDraftAsync(scope, 1, "Quantity", Now.AddMinutes(-1), null, "IR",
                Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, invalidQuantity)), default),
                PromotionErrorCodes.CampaignConfirmRejected);
        var draft = await store.SaveDraftAsync(scope, 1, "Quantity", Now.AddMinutes(-1), null, "IR",
            Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 0.25m)), default);
        Assert.Equal(0.25m, draft.Document!.Benefits.Single().GiftItems.Single().Quantity);
    }

    [Fact]
    public async Task Whole_gift_without_owner_policy_and_fraction_off_step_are_rejected()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts { QuantityPrecision = null };
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        await ExpectCode(() => store.SaveDraftAsync(scope, 1, "Unknown", Now.AddMinutes(-1), null, "IR",
            Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 1m)), default), PromotionErrorCodes.CampaignConfirmRejected);
        facts.QuantityPrecision = 2;
        facts.QuantityStep = 0.25m;
        await ExpectCode(() => store.SaveDraftAsync(scope, 1, "Off step", Now.AddMinutes(-1), null, "IR",
            Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 0.26m)), default), PromotionErrorCodes.CampaignConfirmRejected);
        Assert.Empty(await db.Set<CampaignContractRevision>().AsNoTracking().ToArrayAsync());
    }

    private static void SeedBundleFacts(Facts facts)
    {
        var key = new BundleRevisionKey(BundleId, 1);
        facts.Bundles[key] = new BundleDefinitionReference(BundleId, 1, BundleCompositionMode.FixedAllOf, Seller,
            "IRR", new string('a', 64),
            [
                new BundleComponent(ComponentOne, 2m, Seller), new BundleComponent(ComponentTwo, 1m, Seller),
                new BundleComponent(Offer, 1m, Seller),
            ],
            true);
        facts.BundleAvailability[key] = new BundleAvailabilityFact(BundleId, 1, true, true, 2m,
            [
                new BundleAvailabilityComponent(ComponentOne, 2m, 8m, true),
                new BundleAvailabilityComponent(ComponentTwo, 1m, 4m, true),
                new BundleAvailabilityComponent(Offer, 1m, 8m, true),
            ]);
        facts.Offers[ComponentOne] = OfferReference(ComponentOne, Seller);
        facts.Offers[ComponentTwo] = OfferReference(ComponentTwo, Seller);
        facts.GiftFacts[ComponentOne] = new OfferGiftEligibilityFact(ComponentOne, true, false, true, true);
        facts.GiftFacts[ComponentTwo] = new OfferGiftEligibilityFact(ComponentTwo, true, false, true, true);
        facts.GiftAvailability[ComponentOne] = new OfferGiftAvailabilityFact(ComponentOne, true, true, true, 8m);
        facts.GiftAvailability[ComponentTwo] = new OfferGiftAvailabilityFact(ComponentTwo, true, true, true, 4m);
    }

    private static async Task ExpectCode(Func<Task> action, string code)
    {
        var exception = await Assert.ThrowsAsync<ContractOperationException>(action);
        Assert.Equal(code, exception.Code);
    }

    private static async Task Seed(PromotionDbContext db, Guid campaignId)
    {
        db.Add(CommercialCampaign.CreateDraft(campaignId, Seller, "S11 Campaign", Now.AddMinutes(-1), null, Now, "IR"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static CampaignContractStore Store(PromotionDbContext db, Facts facts) =>
        new(db, new FixedClock(), new SeqIds(), new AllowGuard(), facts, facts, facts, facts, facts,
            new ScopeResolver(), new LanguageRegistry(), giftQuantityPolicies: facts, currencyReferences: facts);

    private static CampaignContractDocument Document(BenefitInput benefit, FundingPlanInput? plan = null) =>
        DocumentWith([benefit], [plan ?? SellerPlan()]);

    private static CampaignContractDocument DocumentWith(IReadOnlyList<BenefitInput> benefits,
        IReadOnlyList<FundingPlanInput> plans) =>
        new("IRR", null, benefits, plans, new LimitsInput("limited", 1_000_000, 100, 2, "campaign", 500_000,
            "auto", null, []));

    private static BenefitInput GiftBenefit(Guid benefitId, Guid giftRowId, Guid offerId, decimal quantity) =>
        new(benefitId, "single", "gift_product", null, null, null, "once", null, null, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null,
            [new GiftRowInput(giftRowId, "offer", offerId, null, null, quantity)],
            [], [], [], [], []);

    private static BenefitInput GiftBundleBenefit(Guid benefitId, Guid rowId, Guid referenceOfferId, Guid bundleId,
        long bundleRevision, decimal quantity) =>
        GiftBenefit(benefitId, rowId, referenceOfferId, quantity) with
        {
            Family = "gift_bundle",
            GiftItems = [new GiftRowInput(rowId, "bundle", referenceOfferId, bundleId, bundleRevision, quantity)],
        };

    private static FundingPlanInput SellerPlan() =>
        new(Guid.NewGuid(), "campaign_default", null, "seller",
            [new FundingAllocationInput(Guid.NewGuid(), "seller", null, null)]);

    private static OfferReference OfferReference(Guid offerId, Guid sellerPartyId) =>
        new(offerId, Guid.NewGuid(), sellerPartyId, SalesChannel.Marketplace, OfferStatus.Active, "SKU-1");

    private static DbContextOptions<PromotionDbContext> Db() =>
        new DbContextOptionsBuilder<PromotionDbContext>()
            .UseInMemoryDatabase("reference-offer-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class SeqIds : IIdGenerator
    {
        public Guid NewId() => Guid.NewGuid();
    }

    private sealed class LanguageRegistry : ILanguageLookup
    {
        public Task<IReadOnlyList<LanguageLookupSnapshot>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<LanguageLookupSnapshot>>(
            [
                new LanguageLookupSnapshot(Guid.Parse("01a030d1-40cb-7000-8abe-6d31739967c1"), "fa-IR", "fa-IR",
                    "fa", true) { IsActive = true, Direction = "rtl" },
                new LanguageLookupSnapshot(Guid.Parse("01a030d1-40cb-7000-8abe-6d31739967c2"), "en-US", "en-US",
                    "en", false) { IsActive = true, Direction = "ltr" },
            ]);
    }

    private sealed class AllowGuard : IPromotionUseCaseGuard
    {
        public Task EnsureCanMutateAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Facts : ICommercialPartnerRegistry, IOfferGiftEligibilityLookup, IOfferLookupGateway,
        IOfferBundleLookup, IPriceLookupGateway, ICurrencyReferenceReader, ICatalogCartQuantityPolicyGateway
    {
        public Dictionary<Guid, CommercialPartnerReference> Partners { get; } = [];
        public Dictionary<Guid, OfferGiftEligibilityFact> GiftFacts { get; } = [];
        public Dictionary<Guid, OfferGiftAvailabilityFact> GiftAvailability { get; } = [];
        public Dictionary<Guid, OfferReference> Offers { get; } = [];
        public Dictionary<BundleRevisionKey, BundleDefinitionReference> Bundles { get; } = [];
        public Dictionary<BundleRevisionKey, BundleAvailabilityFact> BundleAvailability { get; } = [];
        public Dictionary<Guid, PriceQuote> Prices { get; } = [];

        public int? QuantityPrecision { get; set; } = 0;
        public decimal? QuantityStep { get; set; } = 1m;

        public Task<EffectiveQuantityPolicy?> GetEffectiveQuantityPolicyForVariantAsync(Guid variantId, CancellationToken cancellationToken) =>
            Task.FromResult<EffectiveQuantityPolicy?>(QuantityPrecision is { } precision
                ? new EffectiveQuantityPolicy(variantId, variantId, "unit", "Unit", "unit", precision, QuantityStep, QuantityRoundingMode.Nearest)
                : null);

        public List<SystemCurrencyView> Currencies { get; } = [new("IRR", "Iranian Rial", "IRR", 0, 0)];

        public Task<IReadOnlyList<SystemCurrencyView>> ListActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SystemCurrencyView>>(Currencies);

        public Task<bool> IsActiveAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult(Currencies.Any(currency => currency.Code == code));


        public Task<CommercialPartnerReference?> FindEligibleAsync(Guid partyId, CancellationToken cancellationToken) =>
            Task.FromResult(Partners.TryGetValue(partyId, out var found) && found.IsEligible ? found : null);

        public Task<IReadOnlyDictionary<Guid, CommercialPartnerReference>> ResolveEligibleAsync(
            IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, CommercialPartnerReference>>(
                partyIds.Where(Partners.ContainsKey).Distinct().ToDictionary(id => id, id => Partners[id]));

        public Task<CommercialPartnerPage> SearchEligibleAsync(PartnerRegistrySearch search,
            CancellationToken cancellationToken) =>
            Task.FromResult(new CommercialPartnerPage([], search.Page, search.PageSize, 0));

        public Task<CommercialPartnerReference?> RegisterAsync(Guid partyId, CancellationToken cancellationToken) =>
            Task.FromResult<CommercialPartnerReference?>(null);

        public Task<bool> DeactivateAsync(Guid partyId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<OfferGiftEligibilityFact> GetOfferGiftEligibilityAsync(Guid offerId,
            CancellationToken cancellationToken) =>
            Task.FromResult(GiftFacts.TryGetValue(offerId, out var fact)
                ? fact
                : new OfferGiftEligibilityFact(offerId, false, false, false, false, "UNKNOWN"));

        public Task<IReadOnlyDictionary<Guid, OfferGiftEligibilityFact>> GetOfferGiftEligibilityBatchAsync(
            IReadOnlyCollection<Guid> offerIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, OfferGiftEligibilityFact>>(offerIds.Distinct()
                .ToDictionary(id => id, id => GiftFacts.TryGetValue(id, out var fact)
                    ? fact
                    : new OfferGiftEligibilityFact(id, false, false, false, false, "UNKNOWN")));

        public Task<OfferGiftAvailabilityFact> GetOfferGiftAvailabilityAsync(Guid offerId,
            CancellationToken cancellationToken) =>
            Task.FromResult(GiftAvailability.TryGetValue(offerId, out var fact)
                ? fact
                : new OfferGiftAvailabilityFact(offerId, false, false, false, 0m, "UNKNOWN"));

        public Task<OfferReference?> FindOfferAsync(Guid offerId, CancellationToken cancellationToken) =>
            Task.FromResult(Offers.TryGetValue(offerId, out var offer) ? offer : null);

        public Task<IReadOnlyDictionary<Guid, OfferReference>> FindOffersBatchAsync(
            IReadOnlyCollection<Guid> offerIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, OfferReference>>(offerIds.Distinct()
                .Where(Offers.ContainsKey).ToDictionary(id => id, id => Offers[id]));

        public Task<IReadOnlyDictionary<Guid, int>> CountOffersByCatalogVariantIdsAsync(
            IReadOnlyCollection<Guid> catalogVariantIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, int>>(catalogVariantIds.Distinct()
                .ToDictionary(id => id, _ => 0));

        public Task<BundleDefinitionReference?> FindBundleAsync(Guid bundleId, long bundleRevision,
            CancellationToken cancellationToken) =>
            Task.FromResult(Bundles.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision), out var found)
                ? found : null);

        public Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> FindBundlesBatchAsync(
            IReadOnlyCollection<BundleRevisionKey> keys, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>>(keys.Distinct()
                .Where(Bundles.ContainsKey).ToDictionary(key => key, key => Bundles[key]));

        public Task<BundleAvailabilityFact?> GetBundleAvailabilityAsync(Guid bundleId, long bundleRevision,
            CancellationToken cancellationToken) =>
            Task.FromResult(BundleAvailability.TryGetValue(new BundleRevisionKey(bundleId, bundleRevision),
                out var found) ? found : null);

        public Task<PriceQuote?> ResolvePriceAsync(PriceResolutionQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(Prices.TryGetValue(query.OfferId, out var quote) ? quote : null);

        public Task<IReadOnlyDictionary<Guid, PriceQuote>> ResolvePricesBatchAsync(
            IReadOnlyCollection<Guid> offerIds, string market, SalesChannel channel, string currency,
            DateTimeOffset at, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PriceQuote>>(offerIds.Distinct()
                .Where(Prices.ContainsKey).ToDictionary(id => id, id => Prices[id]));

        public Task<IReadOnlyDictionary<Guid, PriceQuote>> ResolveCampaignPricesBatchAsync(
            IReadOnlyCollection<Guid> offerIds, Guid campaignId, string market, SalesChannel channel, string currency,
            DateTimeOffset at, CancellationToken cancellationToken) =>
            ResolvePricesBatchAsync(offerIds, market, channel, currency, at, cancellationToken);
    }

    private sealed class ScopeResolver : IPromotionItemScopeResolver
    {
        public Task<IReadOnlyList<Guid>> ListAllEligibleSellerIdsAsync(Guid? ownerSellerId, string currency,
            PromotionItemScopeSpec scope, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<PromotionItemScopeResult> ResolveAsync(PromotionItemScopeResolveRequest request,
            CancellationToken token) => throw new NotSupportedException();

        public Task<PromotionItemScopeMatchedResult> QueryMatchedAsync(PromotionItemScopeMatchedRequest request,
            CancellationToken token) => throw new NotSupportedException();

        public Task<PromotionItemScopeSellerRosterResult> QuerySellerRosterAsync(
            PromotionItemScopeSellerRosterRequest request, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<PromotionItemScopeResult> ResolvePriceEligibilityAsync(
            PromotionItemScopeEligibilityRequest request, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<PromotionItemScopeSelectionCandidatePage> QuerySelectionCandidatesAsync(Guid? ownerSellerId,
            string currency, string kind, IReadOnlyList<string> searchTerms, int page, int pageSize, string locale,
            CancellationToken token) => throw new NotSupportedException();

        public Task<PromotionItemScopeSelectionMatching> PreviewSelectionMatchingAsync(Guid? ownerSellerId,
            string currency, string kind, IReadOnlyList<string> searchTerms, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> ListAllSelectionCandidateIdsAsync(Guid? ownerSellerId, string currency,
            string kind, IReadOnlyList<string> searchTerms, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> FilterExistingCandidateIdsAsync(Guid? ownerSellerId, string currency,
            string kind, IReadOnlyCollection<Guid> ids, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> SearchSelectedIdsAsync(Guid? ownerSellerId, string currency, string kind,
            IReadOnlyList<string> searchTerms, CancellationToken token) => throw new NotSupportedException();
    }
}
