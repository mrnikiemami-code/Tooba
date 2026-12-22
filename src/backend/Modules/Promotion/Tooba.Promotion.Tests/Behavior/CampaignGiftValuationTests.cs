using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// Lane D authorized gift/bundle valuation behavior: real Party actors, authority matrix,
/// forged/stale evidence refusal, independent reread and authoritative inventory checks.
/// </summary>
public sealed class CampaignGiftValuationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Seller = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996701");
    private static readonly Guid Partner = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996702");
    private static readonly Guid OtherParty = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996703");
    private static readonly Guid AdminParty = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996704");
    private static readonly Guid Offer = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996705");
    private static readonly Guid ComponentOne = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996706");
    private static readonly Guid ComponentTwo = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996707");

    [Fact]
    public async Task Supplier_channel_approval_binds_actor_clock_value_and_rereads_independently()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = SellerGiftFacts();
        var clock = new MutableClock();
        var store = Store(db, facts, clock, new PartyMap(), MarketplaceEdition());
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var valuationId = Guid.NewGuid();
        var document = Document(GiftBenefit(benefitId, rowId, Offer, 1m, PendingValuation(valuationId, benefitId, rowId)),
            SellerPlan());

        var draft = await store.SaveDraftAsync(scope, 1, "Valuation", Now.AddMinutes(-1), null, "IR",
            document, default);
        var saved = draft.Document!.Benefits.Single();
        var savedValue = saved.GiftValuations.Single();
        var savedBenefitId = saved.BenefitId;
        var savedValuationId = savedValue.ValuationId;
        Assert.NotEqual(Guid.Empty, savedBenefitId);
        Assert.NotEqual(benefitId, savedBenefitId);
        Assert.Equal(savedBenefitId, savedValue.BenefitId);
        Assert.Equal(saved.BenefitId,
            (await db.Set<CampaignBenefit>().AsNoTracking().SingleAsync()).BenefitId);
        Assert.Equal("pending_supplier", savedValue.Status);
        Assert.Contains("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", draft.ActivationBlockers);
        var beforeApproval = await store.GetAsync(scope, default);
        var beforeValue = beforeApproval.Document!.Benefits.Single().GiftValuations.Single();
        Assert.Equal(savedBenefitId, beforeValue.BenefitId);
        Assert.Equal(savedValuationId, beforeValue.ValuationId);
        Assert.Equal("pending_supplier", beforeValue.Status);

        var approved = await store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(draft, savedValuationId, savedBenefitId), default);
        Assert.Equal(draft.CampaignRevision + 1, approved.CampaignRevision);
        Assert.NotEqual(draft.TermsFingerprint, approved.TermsFingerprint);
        var valued = approved.Document!.Benefits.Single().GiftValuations.Single();
        Assert.Equal("valued", valued.Status);
        Assert.Equal("supplier", valued.Authority);
        Assert.Equal(Seller, valued.AuthorityPartyId);
        Assert.Equal(Seller, valued.ApprovedByPartyId);
        Assert.Equal("per_unit", valued.ValuationBasis);
        Assert.Equal(45000, valued.AmountMinor);
        Assert.Equal("IRR", valued.Currency);
        Assert.Equal(30, valued.ValidityDays);
        Assert.Equal("AGR-42", valued.AgreementRef);
        Assert.Equal(Now, valued.ApprovedAt);

        var reread = await store.GetAsync(scope, default);
        Assert.Equal(approved.TermsFingerprint, reread.TermsFingerprint);
        Assert.Equal(approved.RevisionId, reread.RevisionId);
        var rereadValue = reread.Document!.Benefits.Single().GiftValuations.Single();
        Assert.Equal("valued", rereadValue.Status);
        Assert.Equal(Seller, rereadValue.AuthorityPartyId);
        Assert.Equal(45000, rereadValue.AmountMinor);
        Assert.Equal(Now, rereadValue.ApprovedAt);
        Assert.Contains("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", reread.ActivationBlockers);
        var stored = await db.Set<CampaignGiftValuation>().AsNoTracking().SingleAsync();
        Assert.Equal("valued", stored.Status);
        Assert.Equal(Seller, stored.AuthorityPartyId);
        Assert.Equal(Now, stored.ApprovedAt);
    }

    [Fact]
    public async Task Approval_refuses_forged_foreign_and_malformed_requests_without_mutating_state()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = SellerGiftFacts();
        var parties = new PartyMap();
        var adminUserId = Guid.NewGuid();
        parties.Links[adminUserId] = AdminParty;
        var store = Store(db, facts, new MutableClock(), parties, MarketplaceEdition());
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var valuationId = Guid.NewGuid();
        var otherBenefitId = Guid.NewGuid();
        var document = Document(GiftBenefit(benefitId, rowId, Offer, 1m, PendingValuation(valuationId, benefitId, rowId)),
            SellerPlan());
        var draft = await store.SaveDraftAsync(scope, 1, "Valuation", Now.AddMinutes(-1), null, "IR",
            document, default);
        var savedBenefit = draft.Document!.Benefits.Single();
        var savedValue = savedBenefit.GiftValuations.Single();
        var savedBenefitId = savedBenefit.BenefitId;
        var savedValuationId = savedValue.ValuationId;
        var sellerActor = new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller);

        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(draft, savedValuationId, savedBenefitId, amount: 0), default),
            PromotionErrorCodes.CampaignValidation);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(draft, savedValuationId, savedBenefitId, basis: "lump"), default),
            PromotionErrorCodes.CampaignValidation);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(draft, savedValuationId, savedBenefitId, validity: 0), default),
            PromotionErrorCodes.CampaignValidation);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(draft, savedValuationId, savedBenefitId, authority: "marketplace"), default),
            PromotionErrorCodes.ContractTransitionRejected);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(draft, savedValuationId, savedBenefitId, currency: "USD"), default),
            PromotionErrorCodes.ContractTransitionRejected);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, OtherParty),
            ApproveRequest(draft, savedValuationId, savedBenefitId), default),
            PromotionErrorCodes.ContractTransitionRejected);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(adminUserId, false, null),
            ApproveRequest(draft, savedValuationId, savedBenefitId, authority: "supplier"), default),
            PromotionErrorCodes.ContractTransitionRejected);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(draft, savedValuationId, otherBenefitId), default),
            PromotionErrorCodes.ContractTransitionRejected);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            new GiftValuationApprovalRequest(draft.CampaignRevision - 1, draft.RevisionId!.Value,
                savedValuationId, savedBenefitId, "supplier", "per_unit", 45000, "IRR", 30, null), default),
            PromotionErrorCodes.AuthoringRevisionConflict);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            new GiftValuationApprovalRequest(draft.CampaignRevision, Guid.NewGuid(), savedValuationId,
                savedBenefitId, "supplier", "per_unit", 45000, "IRR", 30, null), default),
            PromotionErrorCodes.AuthoringRevisionConflict);

        var pending = await store.GetAsync(scope, default);
        Assert.Equal(draft.CampaignRevision, pending.CampaignRevision);
        Assert.Equal(draft.TermsFingerprint, pending.TermsFingerprint);
        Assert.Equal("pending_supplier", pending.Document!.Benefits.Single().GiftValuations.Single().Status);

        var approved = await store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(draft, savedValuationId, savedBenefitId), default);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope, sellerActor,
            ApproveRequest(approved, savedValuationId, savedBenefitId), default),
            PromotionErrorCodes.ContractTransitionRejected);
        Assert.Equal("valued", (await store.GetAsync(scope, default)).Document!.Benefits.Single()
            .GiftValuations.Single().Status);
    }

    [Fact]
    public async Task Marketplace_authority_requires_marketplace_edition_and_same_benefit_funding()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = SellerGiftFacts();
        var parties = new PartyMap();
        var adminUserId = Guid.NewGuid();
        parties.Links[adminUserId] = AdminParty;
        var edition = MarketplaceEdition();
        var store = Store(db, facts, new MutableClock(), parties, edition);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var valuationId = Guid.NewGuid();
        var document = Document(GiftBenefit(benefitId, rowId, Offer, 1m, PendingValuation(valuationId, benefitId, rowId)),
            PlatformPlan());
        var draft = await store.SaveDraftAsync(scope, 1, "Market", Now.AddMinutes(-1), null, "IR",
            document, default);
        var savedBenefit = draft.Document!.Benefits.Single();
        var savedValue = savedBenefit.GiftValuations.Single();
        var savedBenefitId = savedBenefit.BenefitId;
        var savedValuationId = savedValue.ValuationId;

        edition.Current = new EditionContext(ToobaEdition.SingleStore, "test");
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(adminUserId, false, null),
            ApproveRequest(draft, savedValuationId, savedBenefitId, authority: "marketplace"), default),
            PromotionErrorCodes.ContractTransitionRejected);
        edition.Current = new EditionContext(ToobaEdition.Marketplace, "test");
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(Guid.NewGuid(), false, null),
            ApproveRequest(draft, savedValuationId, savedBenefitId, authority: "marketplace"), default),
            PromotionErrorCodes.ContractTransitionRejected);
        var approved = await store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(adminUserId, false, null),
            ApproveRequest(draft, savedValuationId, savedBenefitId, authority: "marketplace"), default);
        var valued = approved.Document!.Benefits.Single().GiftValuations.Single();
        Assert.Equal("marketplace", valued.Authority);
        Assert.Equal(AdminParty, valued.AuthorityPartyId);
        Assert.Equal(AdminParty, valued.ApprovedByPartyId);

        // A platform-funded campaign default does not grant marketplace authority to a seller-funded
        // benefit override, and a marketplace-only admin cannot override the supplier.
        var overrideCampaign = Guid.NewGuid();
        await Seed(db, overrideCampaign);
        var overrideScope = new PromotionCampaignScope(overrideCampaign, Seller);
        var overrideBenefit = Guid.NewGuid();
        var overrideRow = Guid.NewGuid();
        var overrideValuation = Guid.NewGuid();
        var overrideDocument = DocumentWith(
            [
                GiftBenefit(overrideBenefit, overrideRow, Offer, 1m,
                    PendingValuation(overrideValuation, overrideBenefit, overrideRow)),
                PercentageBenefit(Guid.NewGuid(), 1000),
            ],
            [PlatformPlan(), SellerPlan("benefit_override", overrideBenefit)]);
        var overrideDraft = await store.SaveDraftAsync(overrideScope, 1, "Override", Now.AddMinutes(-1), null,
            "IR", overrideDocument, default);
        var savedOverrideBenefit = overrideDraft.Document!.Benefits.Single(x => x.Family == "gift_product");
        var savedOverrideValue = savedOverrideBenefit.GiftValuations.Single();
        var savedOverrideBenefitId = savedOverrideBenefit.BenefitId;
        var savedOverrideValuationId = savedOverrideValue.ValuationId;
        await ExpectCode(() => store.ApproveGiftValuationAsync(overrideScope,
            new GiftValuationApprovalActor(adminUserId, false, null),
            ApproveRequest(overrideDraft, savedOverrideValuationId, savedOverrideBenefitId,
                authority: "marketplace"), default),
            PromotionErrorCodes.ContractTransitionRejected);
        await ExpectCode(() => store.ApproveGiftValuationAsync(overrideScope,
            new GiftValuationApprovalActor(adminUserId, false, null),
            ApproveRequest(overrideDraft, savedOverrideValuationId, savedOverrideBenefitId,
                authority: "supplier"), default),
            PromotionErrorCodes.ContractTransitionRejected);
        var supplierApproved = await store.ApproveGiftValuationAsync(overrideScope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(overrideDraft, savedOverrideValuationId, savedOverrideBenefitId,
                authority: "supplier"), default);
        Assert.Equal("supplier", supplierApproved.Document!.Benefits
            .Single(x => x.BenefitId == savedOverrideBenefitId).GiftValuations.Single().Authority);
    }

    [Fact]
    public async Task Forged_edited_and_stale_echoes_are_refused_or_downgraded_to_pending()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = SellerGiftFacts();
        var clock = new MutableClock();
        var store = Store(db, facts, clock, new PartyMap(), MarketplaceEdition());
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var valuationId = Guid.NewGuid();
        var pending = PendingValuation(valuationId, benefitId, rowId);
        var document = Document(GiftBenefit(benefitId, rowId, Offer, 1m, pending), SellerPlan());
        var draft = await store.SaveDraftAsync(scope, 1, "Echo", Now.AddMinutes(-1), null, "IR", document, default);
        var savedBenefit = draft.Document!.Benefits.Single();
        var savedValue = savedBenefit.GiftValuations.Single();
        var savedBenefitId = savedBenefit.BenefitId;
        var savedValuationId = savedValue.ValuationId;

        var forged = savedValue with
        {
            Status = "valued", Authority = "supplier", AuthorityPartyId = Seller, ValuationBasis = "per_unit",
            AmountMinor = 1000, Currency = "IRR", ValidityDays = 30, ApprovedAt = Now, ApprovedByPartyId = Seller,
        };
        var forgedDocument = draft.Document with
        {
            Benefits = [savedBenefit with { GiftValuations = [forged] }],
        };
        await ExpectCode(() => store.SaveDraftAsync(scope, draft.CampaignRevision, "Forged", Now.AddMinutes(-1),
            null, "IR", forgedDocument, default), PromotionErrorCodes.CampaignValidation);
        var unchanged = await store.GetAsync(scope, default);
        Assert.Equal("pending_supplier", unchanged.Document!.Benefits.Single().GiftValuations.Single().Status);

        var approved = await store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(draft, savedValuationId, savedBenefitId), default);
        var approvedValue = approved.Document!.Benefits.Single().GiftValuations.Single();
        var edited = approved.Document with
        {
            Benefits =
            [
                approved.Document.Benefits.Single() with
                {
                    GiftValuations = [approvedValue with { AmountMinor = 99999 }],
                },
            ],
        };
        await ExpectCode(() => store.SaveDraftAsync(scope, approved.CampaignRevision, "Edited", Now.AddMinutes(-1),
            null, "IR", edited, default), PromotionErrorCodes.CampaignValidation);
        var stillApproved = await store.GetAsync(scope, default);
        Assert.Equal("valued", stillApproved.Document!.Benefits.Single().GiftValuations.Single().Status);
        Assert.Equal(approved.TermsFingerprint, stillApproved.TermsFingerprint);

        var echoed = await store.SaveDraftAsync(scope, approved.CampaignRevision, "Echo", Now.AddMinutes(-1),
            null, "IR", approved.Document, default);
        Assert.Equal("valued", echoed.Document!.Benefits.Single().GiftValuations.Single().Status);
        Assert.Equal(approved.TermsFingerprint, echoed.TermsFingerprint);

        // Funding change (seller -> platform) invalidates the stale supplier approval.
        var changedFunding = approved.Document with { FundingPlans = [PlatformPlan()] };
        var downgraded = await store.SaveDraftAsync(scope, echoed.CampaignRevision, "Funding", Now.AddMinutes(-1),
            null, "IR", changedFunding, default);
        var afterFunding = downgraded.Document!.Benefits.Single().GiftValuations.Single();
        Assert.Equal("pending_supplier", afterFunding.Status);
        Assert.Null(afterFunding.Authority);
        Assert.Null(afterFunding.AmountMinor);
        Assert.Null(afterFunding.ApprovedAt);
        Assert.Null(afterFunding.ApprovedByPartyId);
        Assert.Equal("pending_supplier",
            (await store.GetAsync(scope, default)).Document!.Benefits.Single().GiftValuations.Single().Status);

        // Changed awarded quantity also invalidates the target-bound approval.
        var quantityCampaign = Guid.NewGuid();
        await Seed(db, quantityCampaign);
        var quantityScope = new PromotionCampaignScope(quantityCampaign, Seller);
        var quantityBenefit = Guid.NewGuid();
        var quantityRow = Guid.NewGuid();
        var quantityValuation = Guid.NewGuid();
        var quantityDoc = Document(
            GiftBenefit(quantityBenefit, quantityRow, Offer, 1m,
                PendingValuation(quantityValuation, quantityBenefit, quantityRow)), SellerPlan());
        var quantityDraft = await store.SaveDraftAsync(quantityScope, 1, "Quantity", Now.AddMinutes(-1), null, "IR",
            quantityDoc, default);
        var quantitySaved = quantityDraft.Document!.Benefits.Single();
        var quantitySavedValue = quantitySaved.GiftValuations.Single();
        var quantityApproved = await store.ApproveGiftValuationAsync(quantityScope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(quantityDraft, quantitySavedValue.ValuationId, quantitySaved.BenefitId), default);
        var quantityApprovedBenefit = quantityApproved.Document!.Benefits.Single();
        var changedQuantity = quantityApproved.Document with
        {
            Benefits =
            [
                quantityApprovedBenefit with
                {
                    GiftItems = [quantityApprovedBenefit.GiftItems.Single() with { Quantity = 2m }],
                },
            ],
        };
        var quantityDowngraded = await store.SaveDraftAsync(quantityScope, quantityApproved.CampaignRevision,
            "Quantity 2", Now.AddMinutes(-1), null, "IR", changedQuantity, default);
        Assert.Equal("pending_supplier",
            quantityDowngraded.Document!.Benefits.Single().GiftValuations.Single().Status);

        // Currency change invalidates and stays pending; expiry invalidates via the clock.
        var currencyCampaign = Guid.NewGuid();
        await Seed(db, currencyCampaign);
        var currencyScope = new PromotionCampaignScope(currencyCampaign, Seller);
        var currencyBenefit = Guid.NewGuid();
        var currencyRow = Guid.NewGuid();
        var currencyValuation = Guid.NewGuid();
        var currencyDoc = Document(
            GiftBenefit(currencyBenefit, currencyRow, Offer, 1m,
                PendingValuation(currencyValuation, currencyBenefit, currencyRow)), SellerPlan());
        var currencyDraft = await store.SaveDraftAsync(currencyScope, 1, "Currency", Now.AddMinutes(-1), null,
            "IR", currencyDoc, default);
        var currencySaved = currencyDraft.Document!.Benefits.Single();
        var currencySavedValue = currencySaved.GiftValuations.Single();
        var currencyApproved = await store.ApproveGiftValuationAsync(currencyScope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(currencyDraft, currencySavedValue.ValuationId, currencySaved.BenefitId), default);
        var currencyEcho = currencyApproved.Document! with { Currency = "USD" };
        var currencyDowngraded = await store.SaveDraftAsync(currencyScope, currencyApproved.CampaignRevision,
            "Currency USD", Now.AddMinutes(-1), null, "IR", currencyEcho, default);
        Assert.Equal("USD", currencyDowngraded.Currency);
        Assert.Equal("pending_supplier",
            currencyDowngraded.Document!.Benefits.Single().GiftValuations.Single().Status);

        var expiryCampaign = Guid.NewGuid();
        await Seed(db, expiryCampaign);
        var expiryScope = new PromotionCampaignScope(expiryCampaign, Seller);
        var expiryBenefit = Guid.NewGuid();
        var expiryRow = Guid.NewGuid();
        var expiryValuation = Guid.NewGuid();
        var expiryDocument = Document(
            GiftBenefit(expiryBenefit, expiryRow, Offer, 1m,
                PendingValuation(expiryValuation, expiryBenefit, expiryRow)), SellerPlan());
        var expiryDraft = await store.SaveDraftAsync(expiryScope, 1, "Expiry", Now.AddMinutes(-1), null, "IR",
            expiryDocument, default);
        var expirySaved = expiryDraft.Document!.Benefits.Single();
        var expirySavedValue = expirySaved.GiftValuations.Single();
        var expiryApproved = await store.ApproveGiftValuationAsync(expiryScope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(expiryDraft, expirySavedValue.ValuationId, expirySaved.BenefitId, validity: 5),
            default);
        clock.UtcNow = Now.AddDays(6);
        var expiryEchoed = await store.SaveDraftAsync(expiryScope, expiryApproved.CampaignRevision, "Expired",
            Now.AddMinutes(-1), null, "IR", expiryApproved.Document, default);
        Assert.Equal("pending_supplier",
            expiryEchoed.Document!.Benefits.Single().GiftValuations.Single().Status);
    }

    [Fact]
    public async Task Supplier_change_and_non_draft_echo_preserve_history_while_downgrading_new_evidence()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = SellerGiftFacts();
        var store = Store(db, facts, new MutableClock(), new PartyMap(), MarketplaceEdition());
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var valuationId = Guid.NewGuid();
        var document = Document(GiftBenefit(benefitId, rowId, Offer, 1m, PendingValuation(valuationId, benefitId, rowId)),
            SellerPlan());
        var draft = await store.SaveDraftAsync(scope, 1, "History", Now.AddMinutes(-1), null, "IR", document, default);
        var savedBenefit = draft.Document!.Benefits.Single();
        var savedValue = savedBenefit.GiftValuations.Single();
        var savedBenefitId = savedBenefit.BenefitId;
        var savedValuationId = savedValue.ValuationId;

        facts.Offers[Offer] = OfferReference(Offer, OtherParty);
        await ExpectCode(() => store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, OtherParty),
            ApproveRequest(draft, savedValuationId, savedBenefitId), default),
            PromotionErrorCodes.CampaignValidation);
        facts.Offers[Offer] = OfferReference(Offer, Seller);

        var approved = await store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(draft, savedValuationId, savedBenefitId), default);
        var confirmed = await store.TransitionAsync(scope, approved.CampaignRevision, approved.RevisionId!.Value,
            "confirmed", null, null, default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        var successor = await store.SaveDraftAsync(scope, confirmed.Snapshot.CampaignRevision, "Successor",
            Now.AddMinutes(-1), null, "IR", approved.Document, default);
        Assert.Equal(2, successor.RevisionNumber);
        Assert.Equal("draft", successor.Lifecycle);
        Assert.Equal("pending_supplier",
            successor.Document!.Benefits.Single().GiftValuations.Single().Status);
        Assert.Null(successor.Document.Benefits.Single().GiftValuations.Single().ApprovedAt);
        Assert.NotEqual(approved.RevisionId, successor.RevisionId);
        var historical = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == approved.RevisionId.Value);
        Assert.Equal("superseded", historical.Lifecycle);
        var historicalValuation = await db.Set<CampaignGiftValuation>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == approved.RevisionId.Value);
        Assert.Equal("valued", historicalValuation.Status);
        Assert.Equal(45000, historicalValuation.AmountMinor);

        var supplierCampaign = Guid.NewGuid();
        await Seed(db, supplierCampaign);
        var supplierScope = new PromotionCampaignScope(supplierCampaign, Seller);
        var supplierBenefit = Guid.NewGuid();
        var supplierRow = Guid.NewGuid();
        var supplierValuation = Guid.NewGuid();
        var supplierDocument = Document(
            GiftBenefit(supplierBenefit, supplierRow, Offer, 1m,
                PendingValuation(supplierValuation, supplierBenefit, supplierRow)), SellerPlan());
        var supplierDraft = await store.SaveDraftAsync(supplierScope, 1, "Supplier", Now.AddMinutes(-1), null, "IR",
            supplierDocument, default);
        var supplierSaved = supplierDraft.Document!.Benefits.Single();
        var supplierSavedValue = supplierSaved.GiftValuations.Single();
        var supplierApproved = await store.ApproveGiftValuationAsync(supplierScope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(supplierDraft, supplierSavedValue.ValuationId, supplierSaved.BenefitId), default);
        facts.Offers[Offer] = OfferReference(Offer, OtherParty);
        var supplierEchoed = await store.SaveDraftAsync(supplierScope, supplierApproved.CampaignRevision,
            "Supplier moved", Now.AddMinutes(-1), null, "IR", supplierApproved.Document, default);
        Assert.Equal("pending_supplier",
            supplierEchoed.Document!.Benefits.Single().GiftValuations.Single().Status);
        var storedGift = await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == supplierEchoed.RevisionId);
        Assert.Equal(OtherParty, storedGift.SupplierPartyId);
    }

    [Fact]
    public async Task Bundle_valuation_uses_bundle_supplier_and_external_facts_check_awarded_inventory()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        var bundleId = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996710");
        var key = new BundleRevisionKey(bundleId, 1);
        facts.Bundles[key] = new BundleDefinitionReference(bundleId, 1, BundleCompositionMode.FixedAllOf, Seller,
            "IRR", new string('a', 64),
            [new BundleComponent(ComponentOne, 2m, Seller), new BundleComponent(ComponentTwo, 1m, Seller)],
            true);
        facts.BundleAvailability[key] = new BundleAvailabilityFact(bundleId, 1, true, true, 2m,
            [
                new BundleAvailabilityComponent(ComponentOne, 2m, 8m, true),
                new BundleAvailabilityComponent(ComponentTwo, 1m, 4m, true),
            ]);
        facts.Offers[ComponentOne] = OfferReference(ComponentOne, Seller);
        facts.Offers[ComponentTwo] = OfferReference(ComponentTwo, Seller);
        facts.GiftFacts[ComponentOne] = new OfferGiftEligibilityFact(ComponentOne, true, false, true, true);
        facts.GiftFacts[ComponentTwo] = new OfferGiftEligibilityFact(ComponentTwo, true, false, true, true);
        facts.GiftAvailability[ComponentOne] = new OfferGiftAvailabilityFact(ComponentOne, true, true, true, 8m);
        facts.GiftAvailability[ComponentTwo] = new OfferGiftAvailabilityFact(ComponentTwo, true, true, true, 4m);
        var store = Store(db, facts, new MutableClock(), new PartyMap(), MarketplaceEdition());
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var bundleRowId = Guid.NewGuid();
        var valuationId = Guid.NewGuid();
        var bundleBenefit = GiftBundleBenefit(benefitId, bundleRowId, bundleId, 1, 2m,
            PendingValuation(valuationId, benefitId, bundleRowId));
        var directBenefit = GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), ComponentOne, 3m);
        var document = DocumentWith([bundleBenefit, directBenefit], [SellerPlan()]);
        var draft = await store.SaveDraftAsync(scope, 1, "Bundle", Now.AddMinutes(-1), null, "IR", document, default);
        Assert.Contains("GATE-BUNDLE-CATALOG-CONTRACT", draft.PublishBlockers);
        Assert.Contains("GATE-BUNDLE-CATALOG-CONTRACT", draft.ActivationBlockers);
        var savedBundleBenefit = draft.Document!.Benefits.Single(x => x.Family == "gift_bundle");
        var savedBundleValue = savedBundleBenefit.GiftValuations.Single();
        var savedBundleBenefitId = savedBundleBenefit.BenefitId;
        var savedBundleValuationId = savedBundleValue.ValuationId;

        var approved = await store.ApproveGiftValuationAsync(scope,
            new GiftValuationApprovalActor(Guid.NewGuid(), true, Seller),
            ApproveRequest(draft, savedBundleValuationId, savedBundleBenefitId), default);
        var valued = approved.Document!.Benefits.Single(x => x.BenefitId == savedBundleBenefitId)
            .GiftValuations.Single();
        Assert.Equal("valued", valued.Status);
        Assert.Equal("supplier", valued.Authority);
        Assert.Equal(Seller, valued.AuthorityPartyId);

        // 2 bundle units need 4 of ComponentOne; the overlapping direct benefit needs 3 more = 7 total.
        facts.GiftAvailability[ComponentOne] = new OfferGiftAvailabilityFact(ComponentOne, true, true, true, 6m);
        await ExpectCode(() => store.ValidateExternalFactsAsync(approved.Document, default),
            PromotionErrorCodes.CampaignValidation);
        facts.GiftAvailability[ComponentOne] = new OfferGiftAvailabilityFact(ComponentOne, true, true, true, 7m);
        await store.ValidateExternalFactsAsync(approved.Document, default);

        facts.BundleAvailability[key] = new BundleAvailabilityFact(bundleId, 1, true, true, 1m,
            [
                new BundleAvailabilityComponent(ComponentOne, 2m, 8m, true),
                new BundleAvailabilityComponent(ComponentTwo, 1m, 8m, true),
            ]);
        await ExpectCode(() => store.ValidateExternalFactsAsync(approved.Document, default),
            PromotionErrorCodes.CampaignValidation);

        var chooseCampaign = Guid.NewGuid();
        await Seed(db, chooseCampaign);
        var chooseBundleId = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173996711");
        var chooseKey = new BundleRevisionKey(chooseBundleId, 1);
        facts.Bundles[chooseKey] = new BundleDefinitionReference(chooseBundleId, 1,
            BundleCompositionMode.ChooseN, Seller, "IRR", new string('b', 64),
            [new BundleComponent(ComponentOne, 1m, Seller), new BundleComponent(ComponentTwo, 1m, Seller)],
            false, BundleCompositionPolicy.ChooseNGateCode);
        var chooseBenefit = GiftBundleBenefit(Guid.NewGuid(), Guid.NewGuid(), chooseBundleId, 1, 1m);
        var chooseDocument = Document(chooseBenefit, SellerPlan());
        var chooseStore = Store(db, facts, new MutableClock(), new PartyMap(), MarketplaceEdition());
        var chooseDraft = await chooseStore.SaveDraftAsync(new PromotionCampaignScope(chooseCampaign, Seller), 1,
            "Choose", Now.AddMinutes(-1), null, "IR", chooseDocument, default);
        Assert.Contains("GATE-BUNDLE-CATALOG-CONTRACT", chooseDraft.PublishBlockers);
        Assert.DoesNotContain("GATE-CHOOSE-N", chooseDraft.PublishBlockers);
        await ExpectCode(() => chooseStore.ValidateExternalFactsAsync(chooseDraft.Document!, default),
            PromotionErrorCodes.CampaignValidation);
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

    private static Facts SellerGiftFacts()
    {
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        return facts;
    }

    private static CampaignContractStore Store(PromotionDbContext db, Facts facts, MutableClock clock,
        PartyMap parties, EditionStub edition) =>
        new(db, clock, new SeqIds(), new AllowGuard(), facts, facts, facts, facts, new ScopeResolver(), edition, parties);

    private static GiftValuationApprovalRequest ApproveRequest(CampaignContractSnapshot snapshot, Guid valuationId,
        Guid benefitId, string authority = "supplier", string basis = "per_unit", long amount = 45000,
        string currency = "IRR", int? validity = 30, string? agreement = "AGR-42") =>
        new(snapshot.CampaignRevision, snapshot.RevisionId!.Value, valuationId, benefitId, authority, basis, amount,
            currency, validity, agreement);

    private static GiftValuationInput PendingValuation(Guid valuationId, Guid benefitId, Guid rowId) =>
        new(valuationId, benefitId, rowId, null, "pending_supplier", null, null, null, null, null, null, null, null, null);

    private static CampaignContractDocument Document(BenefitInput benefit, FundingPlanInput? plan = null) =>
        DocumentWith([benefit], [plan ?? SellerPlan()]);

    private static CampaignContractDocument DocumentWith(IReadOnlyList<BenefitInput> benefits,
        IReadOnlyList<FundingPlanInput> plans) =>
        new("IRR", null, benefits, plans, new LimitsInput("limited", 1_000_000, 100, 2, "campaign", 500_000,
            "auto", null, []));

    private static BenefitInput PercentageBenefit(Guid benefitId, int bps) =>
        new(benefitId, "single", "percentage_off", null, null, null, "once", null, null, bps, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, [], [], [], [], [], [], []);

    private static BenefitInput GiftBenefit(Guid benefitId, Guid giftRowId, Guid offerId, decimal quantity,
        params GiftValuationInput[] valuations) =>
        new(benefitId, "single", "gift_product", null, null, null, "once", null, null, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null,
            [new GiftRowInput(giftRowId, "offer", offerId, null, null, quantity)],
            [], [], [], [], [], valuations);

    private static BenefitInput GiftBundleBenefit(Guid benefitId, Guid rowId, Guid bundleId, long bundleRevision,
        decimal quantity, params GiftValuationInput[] valuations) =>
        GiftBenefit(benefitId, rowId, Guid.Empty, quantity, valuations) with
        {
            Family = "gift_bundle",
            GiftItems = [new GiftRowInput(rowId, "bundle", null, bundleId, bundleRevision, quantity)],
            GiftValuations = valuations,
        };

    private static FundingPlanInput SellerPlan(string scope = "campaign_default", Guid? benefitId = null) =>
        new(Guid.NewGuid(), scope, benefitId, "seller",
            [new FundingAllocationInput(Guid.NewGuid(), "seller", null, null)]);

    private static FundingPlanInput PlatformPlan() =>
        new(Guid.NewGuid(), "campaign_default", null, "platform",
            [new FundingAllocationInput(Guid.NewGuid(), "platform", null, null)]);

    private static OfferReference OfferReference(Guid offerId, Guid sellerPartyId) =>
        new(offerId, Guid.NewGuid(), sellerPartyId, SalesChannel.Marketplace, OfferStatus.Active, "SKU-1");

    private static DbContextOptions<PromotionDbContext> Db() =>
        new DbContextOptionsBuilder<PromotionDbContext>()
            .UseInMemoryDatabase("valuation-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static EditionStub MarketplaceEdition() => new(ToobaEdition.Marketplace);

    private sealed class MutableClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = Now;
    }

    private sealed class SeqIds : IIdGenerator
    {
        public Guid NewId() => Guid.NewGuid();
    }

    private sealed class AllowGuard : IPromotionUseCaseGuard
    {
        public Task EnsureCanMutateAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class EditionStub(ToobaEdition edition) : ICurrentEdition
    {
        public EditionContext? Current { get; set; } = new(edition, "test");
    }

    private sealed class PartyMap : IPartyActorLookup
    {
        public Dictionary<Guid, Guid> Links { get; } = [];

        public Task<Guid?> FindPartyIdByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Links.TryGetValue(userId, out var partyId) ? (Guid?)partyId : null);
    }

    private sealed class Facts : ICommercialPartnerRegistry, IOfferGiftEligibilityLookup, IOfferLookupGateway,
        IOfferBundleLookup
    {
        public Dictionary<Guid, CommercialPartnerReference> Partners { get; } = [];
        public Dictionary<Guid, OfferGiftEligibilityFact> GiftFacts { get; } = [];
        public Dictionary<Guid, OfferGiftAvailabilityFact> GiftAvailability { get; } = [];
        public Dictionary<Guid, OfferReference> Offers { get; } = [];
        public Dictionary<BundleRevisionKey, BundleDefinitionReference> Bundles { get; } = [];
        public Dictionary<BundleRevisionKey, BundleAvailabilityFact> BundleAvailability { get; } = [];

        public ICommercialPartnerRegistry PartnersRegistry => this;
        public IOfferGiftEligibilityLookup GiftLookup => this;
        public IOfferLookupGateway OfferGateway => this;
        public IOfferBundleLookup BundleLookup => this;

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
