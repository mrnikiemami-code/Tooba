using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Localization.Contracts.Ports;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// Durable S11 contract store behavior against the real Promotion EF model: draft save/reload,
/// in-place draft rewrite, revision conflict, lifecycle transitions, supersession and the
/// frozen publish/activation gates with authoritative partner/offer facts.
/// </summary>
public sealed partial class CampaignContractStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Seller = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995701");
    private static readonly Guid Partner = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995702");
    private static readonly Guid OtherParty = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995703");
    private static readonly Guid Offer = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995704");
    private static readonly Guid OfferSeller = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995705");

    [Fact]
    public async Task Draft_save_roundtrip_rewrites_in_place_and_reloads_authoritatively()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var store = Store(db, new Facts());
        var scope = new PromotionCampaignScope(campaignId, Seller);

        var first = await store.SaveDraftAsync(scope, 1, "S11 Campaign", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        Assert.Equal(1, first.RevisionNumber);
        Assert.NotNull(first.RevisionId);
        Assert.Equal("draft", first.Lifecycle);
        Assert.Equal("IRR", first.Currency);
        Assert.Equal("S11 Campaign", first.Name);
        Assert.Matches("^[0-9a-f]{64}$", first.TermsFingerprint);
        Assert.Equal(1000, first.Document!.Benefits.Single().PercentageBps);
        Assert.Equal("platform", first.Document.FundingPlans.Single().Mode);
        Assert.Equal("limited", first.Document.Limits!.BudgetMode);
        Assert.Empty(first.PublishBlockers);
        Assert.Empty(first.ActivationBlockers);
        Assert.Equal(2, first.CampaignRevision);

        var firstRevisionId = first.RevisionId!.Value;
        var reloaded = await store.GetAsync(scope, default);
        Assert.Equal(firstRevisionId, reloaded.RevisionId);
        Assert.Equal(1000, reloaded.Document!.Benefits.Single().PercentageBps);
        Assert.Equal(first.TermsFingerprint, reloaded.TermsFingerprint);

        var rewritten = await store.SaveDraftAsync(scope, 2, "S11 Campaign v2", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1500)), default);
        Assert.Equal(firstRevisionId, rewritten.RevisionId);
        Assert.Equal(1, rewritten.RevisionNumber);
        Assert.Equal("S11 Campaign v2", rewritten.Name);
        Assert.Equal(1500, rewritten.Document!.Benefits.Single().PercentageBps);
        Assert.Single(await db.Set<CampaignBenefit>().AsNoTracking().ToListAsync());
        Assert.Single(await db.Set<CampaignFundingPlan>().AsNoTracking().ToListAsync());

        var stale = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(scope, 1,
            "Stale", Now.AddMinutes(-1), null, "IR", Document(PercentageBenefit(Guid.NewGuid(), 2000)), default));
        Assert.Equal(PromotionErrorCodes.AuthoringRevisionConflict, stale.Code);

        var foreign = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.GetAsync(new PromotionCampaignScope(campaignId, Guid.NewGuid()), default));
        Assert.Equal(PromotionErrorCodes.Missing, foreign.Code);
    }

    [Fact]
    public async Task Omitted_profile_preserves_prior_translation_and_explicit_profile_clears_it()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var store = Store(db, new Facts());
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var profile = new CampaignContractProfile(
            new Dictionary<string, string> { ["fa-IR"] = "کمپین", ["en-US"] = "Campaign" }, "Public copy", true);

        var first = await store.SaveDraftAsync(scope, 1, "Profile", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default, profile);
        Assert.Equal("کمپین", first.LocalizedNames!["fa-IR"]);
        Assert.Equal("Campaign", first.LocalizedNames["en-US"]);
        Assert.Equal("Public copy", first.Description);
        Assert.True(first.CombinableWithCampaigns);

        // A legacy document-only save omits the profile and must never wipe the persisted translation.
        var omitted = await store.SaveDraftAsync(scope, 2, "Profile v2", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1500)), default);
        Assert.Equal("کمپین", omitted.LocalizedNames!["fa-IR"]);
        Assert.Equal("Campaign", omitted.LocalizedNames["en-US"]);
        Assert.Equal("Public copy", omitted.Description);
        Assert.True(omitted.CombinableWithCampaigns);
        var reloaded = await store.GetAsync(scope, default);
        Assert.Equal("کمپین", reloaded.LocalizedNames!["fa-IR"]);
        Assert.True(reloaded.CombinableWithCampaigns);

        // An explicit empty profile is a deliberate clear, not another omission.
        var cleared = await store.SaveDraftAsync(scope, 3, "Profile v3", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 2000)), default,
            new CampaignContractProfile(null, null, false));
        Assert.Null(cleared.LocalizedNames);
        Assert.Null(cleared.Description);
        Assert.False(cleared.CombinableWithCampaigns);
        var afterClear = await store.GetAsync(scope, default);
        Assert.Null(afterClear.LocalizedNames);
        Assert.Null(afterClear.Description);
    }

    [Fact]
    public async Task Lifecycle_transitions_freeze_revision_and_new_save_supersedes_it()
    {
        var options = Db();
        await using var db = new PromotionDbContext(options);
        var campaignId = Guid.NewGuid();
        var version = await SeedRecoveryRuleAsync(db, campaignId);
        var store = Store(db, new Facts());
        var scope = new PromotionCampaignScope(campaignId, Seller);

        var draft = await store.SaveDraftAsync(scope, 1, "Lifecycle", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        var revisionId = draft.RevisionId!.Value;
        var confirmed = await store.TransitionAsync(scope, 2, revisionId, "confirmed", "ok", null, default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        Assert.NotNull(confirmed.Snapshot.ConfirmedAt);
        Assert.Equal(3, confirmed.Snapshot.CampaignRevision);
        var frozen = await db.Set<EligibilityHeader>().AsNoTracking().SingleAsync(x => x.RevisionId == revisionId);
        Assert.Equal(1, frozen.RuleCount);
        Assert.Equal((await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId)).TermsFingerprint, frozen.TermsFingerprint);
        var published = await store.TransitionAsync(scope, 3, revisionId, "published", null, null, default);
        Assert.Equal("published", published.Snapshot.Lifecycle);
        Assert.NotNull(published.Snapshot.PublishedAt);
        var active = await store.TransitionAsync(scope, 4, revisionId, "active", null, null, default);
        Assert.Equal("active", active.Snapshot.Lifecycle);
        Assert.NotNull(active.Snapshot.ActivatedAt);
        Assert.Equal(5, active.Snapshot.CampaignRevision);

        var line = new EligibilityPurchase(Guid.NewGuid(), Offer, Seller, Guid.NewGuid(), Guid.NewGuid(),
            1, 100, 100, null);
        var facts = new EligibilityFacts("IR", "IRR", null, true, [line],
            new Dictionary<Guid, IReadOnlySet<Guid>>(), new Dictionary<Guid, PromotionProductQuantityOperands>(),
            new Dictionary<Guid, EligibilityHistory>(), new Dictionary<Guid, IReadOnlySet<string>>(), null);
        async Task<IReadOnlyList<EligibilityDecision>> ReadFreshAsync()
        {
            await using var independent = new PromotionDbContext(options);
            var reader = new CampaignEligibilitySnapshotReader(independent, new RecoveryCommerce(), new FixedClock(),
                new LifecycleNoAudience());
            return await reader.DiscoverAndReadAsync(facts, "Marketplace", null, default);
        }
        var eligibility = Assert.Single(await ReadFreshAsync());
        Assert.True(eligibility.Eligible);
        Assert.Equal(version, eligibility.VersionId);
        Assert.Equal(line.LineId, Assert.Single(eligibility.Lines));

        // Reopen the actual persisted document, retaining its benefit, plan and allocation IDs.
        // The successor must allocate physical IDs internally, not rely on clients inventing new IDs.
        var reopened = await store.GetAsync(scope, default);
        var priorDocument = reopened.Document!;
        var edited = priorDocument with
        {
            Benefits = [priorDocument.Benefits.Single() with { PercentageBps = 2000 }],
        };
        var next = await store.SaveDraftAsync(scope, 5, "Lifecycle v2", Now.AddMinutes(-1), null, "IR",
            edited, default);
        Assert.NotEqual(revisionId, next.RevisionId);
        Assert.Equal(2, next.RevisionNumber);
        Assert.Equal("draft", next.Lifecycle);
        Assert.Equal(2000, next.Document!.Benefits.Single().PercentageBps);
        Assert.NotEqual(priorDocument.Benefits.Single().BenefitId, next.Document.Benefits.Single().BenefitId);
        Assert.NotEqual(priorDocument.FundingPlans.Single().PlanId, next.Document.FundingPlans.Single().PlanId);
        Assert.NotEqual(priorDocument.FundingPlans.Single().Allocations.Single().AllocationId,
            next.Document.FundingPlans.Single().Allocations.Single().AllocationId);
        Assert.Equal(1000, (await db.Set<CampaignBenefit>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId)).PercentageBps);

        var previous = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId);
        Assert.Equal("superseded", previous.Lifecycle);
        Assert.NotNull(previous.SupersededAt);
        var transition = await db.Set<CampaignContractTransition>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == revisionId && x.ToStatus == "superseded");
        Assert.Equal("active", transition.FromStatus);
        Assert.Equal("superseded_by_revision_2", transition.Reason);
        Assert.Equal(previous.TermsFingerprint, transition.TermsFingerprint);
        Assert.Empty(await ReadFreshAsync());
    }

    private sealed class LifecycleNoAudience : IAudienceMembershipBatch
    {
        public Task<IReadOnlyDictionary<AudienceProbe, bool?>> ProbeBatchAsync(
            IReadOnlyCollection<AudienceProbe> probes, Guid customerUserId, CancellationToken token) =>
            throw new InvalidOperationException("Untargeted lifecycle fixture does not require audience probes.");
    }

    [Fact]
    public async Task Eligible_partner_funding_saves_but_publish_stays_gated_and_ineligible_partner_is_rejected()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Partners[Partner] = new CommercialPartnerReference(Partner, "Partner A", "organization", "active", true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);

        var draft = await store.SaveDraftAsync(scope, 1, "Partner", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000), SharedPartnerPlan(Partner, 6000)), default);
        Assert.Contains("GATE-PARTNER-MASTER-REGISTRY", draft.PublishBlockers);
        await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default);
        var blocked = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.TransitionAsync(scope, 3, draft.RevisionId!.Value, "published", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignPublish, blocked.Code);
        var stillConfirmed = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == draft.RevisionId);
        Assert.Equal("confirmed", stillConfirmed.Lifecycle);

        var ineligibleCampaign = Guid.NewGuid();
        await Seed(db, ineligibleCampaign);
        var rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(
            new PromotionCampaignScope(ineligibleCampaign, Seller), 1, "Ineligible", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000), SharedPartnerPlan(OtherParty, 6000)), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
    }

    [Fact]
    public async Task Gift_offer_uses_authoritative_supplier_and_activation_stays_gated()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, OfferSeller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 100000m,
            "IRR", true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, null);
        var giftRowId = Guid.NewGuid();
        var draft = await store.SaveDraftAsync(scope, 1, "Gift", Now.AddMinutes(-1), null, "IR",
            Document(GiftBenefit(Guid.NewGuid(), giftRowId, Offer, 1m)), default);
        Assert.Contains("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", draft.ActivationBlockers);
        Assert.DoesNotContain("GATE-GIFT-SUPPLY-VALUATION-CONTRACT", draft.PublishBlockers);
        var storedGift = await db.Set<CampaignBenefitGiftItem>().AsNoTracking().SingleAsync();
        Assert.Equal(OfferSeller, storedGift.SupplierPartyId);
        Assert.Equal(Offer, storedGift.OfferId);

        // A changed supplier must not silently become the authority for the previously saved gift.
        facts.Offers[Offer] = OfferReference(Offer, OtherParty);
        var changedSupplier = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, changedSupplier.Code);
        Assert.Equal("draft", (await store.GetAsync(scope, default)).Lifecycle);
        facts.Offers[Offer] = OfferReference(Offer, OfferSeller);

        await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default);
        var commitment = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(Offer, commitment.ReferenceOfferId);
        Assert.Equal(100000L, commitment.UnitPriceMinor);
        Assert.Equal(100000L, commitment.TotalMinor);
        Assert.Equal(0L, commitment.CustomerChargeMinor);
        Assert.Equal("marketplace", commitment.Authority);
        Assert.Equal(OfferSeller, commitment.SupplierPartyId);
        var published = await store.TransitionAsync(scope, 3, draft.RevisionId!.Value, "published", null, null,
            default);
        Assert.Equal("published", published.Snapshot.Lifecycle);
        var gated = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.TransitionAsync(scope, 4, draft.RevisionId!.Value, "active", null, null, default));
        Assert.Equal(PromotionErrorCodes.ActivateRejected, gated.Code);
        var stillPublished = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == draft.RevisionId);
        Assert.Equal("published", stillPublished.Lifecycle);

        var ineligibleCampaign = Guid.NewGuid();
        await Seed(db, ineligibleCampaign);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, true, false, false, "GIFT_NOT_CAPABLE");
        var rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(
            new PromotionCampaignScope(ineligibleCampaign, Seller), 1, "Gift blocked", Now.AddMinutes(-1), null,
            "IR", Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 1m)), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);

        var inactiveOffer = Guid.NewGuid();
        facts.Offers[inactiveOffer] = OfferReference(inactiveOffer, OfferSeller) with { Status = OfferStatus.Suspended };
        facts.GiftFacts[inactiveOffer] = new OfferGiftEligibilityFact(inactiveOffer, true, true, true, true);
        var inactiveCampaign = Guid.NewGuid();
        await Seed(db, inactiveCampaign);
        var inactive = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(
            new PromotionCampaignScope(inactiveCampaign, Seller), 1, "Inactive offer", Now.AddMinutes(-1), null,
            "IR", Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), inactiveOffer, 1m)), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, inactive.Code);
    }

    [Fact]
    public async Task Confirmed_gift_freezes_offer_price_and_partner_shares_with_zero_customer_charge()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Partners[Partner] = new CommercialPartnerReference(Partner, "Partner A", "organization", "active", true);
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        var priceId = Guid.NewGuid();
        facts.Prices[Offer] = new PriceQuote(priceId, Offer, "IR", SalesChannel.Marketplace, 100000m, "IRR",
            true, true);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, null);
        var plan = SharedPartnerPlan(Partner, 6000);

        var draft = await store.SaveDraftAsync(scope, 1, "Gift basis", Now.AddMinutes(-1), null, "IR",
            Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 2m), plan), default);
        await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default);

        var commitment = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(draft.RevisionId, commitment.RevisionId);
        Assert.Equal("offer", commitment.RowKind);
        Assert.Equal(Offer, commitment.ReferenceOfferId);
        Assert.Equal(2m, commitment.Quantity);
        Assert.Equal(Seller, commitment.SupplierPartyId);
        Assert.Equal("marketplace", commitment.Authority);
        Assert.Equal(draft.Document!.FundingPlans.Single().PlanId, commitment.PlanId);
        Assert.Equal("IR", commitment.Market);
        Assert.Equal("IRR", commitment.Currency);
        Assert.Equal((int)SalesChannel.Marketplace, commitment.SalesChannel);
        Assert.Equal(priceId, commitment.PriceId);
        Assert.Equal(100000L, commitment.UnitPriceMinor);
        Assert.Equal(200000L, commitment.TotalMinor);
        Assert.Equal(0L, commitment.CustomerChargeMinor);
        Assert.Equal(Now, commitment.CommittedAt);

        var shares = await db.Set<CampaignGiftCommitmentShare>().AsNoTracking()
            .OrderBy(x => x.AllocationOrder).ToArrayAsync();
        Assert.Equal(2, shares.Length);
        Assert.Equal("platform", shares[0].PartyType);
        Assert.Equal(4000, shares[0].ShareBps);
        Assert.Equal(80000L, shares[0].ShareAmountMinor);
        Assert.Equal("partner", shares[1].PartyType);
        Assert.Equal(Partner, shares[1].PartyId);
        Assert.Equal(6000, shares[1].ShareBps);
        Assert.Equal(120000L, shares[1].ShareAmountMinor);
        Assert.All(shares, x => Assert.Equal(commitment.CommitmentId, x.CommitmentId));

        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 250000m, "IRR",
            true, true);
        await store.TransitionAsync(scope, 3, draft.RevisionId!.Value, "withdrawn", "price changed", null, default);
        var unchanged = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(100000L, unchanged.UnitPriceMinor);
        Assert.Equal(200000L, unchanged.TotalMinor);
        Assert.Equal(priceId, unchanged.PriceId);
    }

    [Fact]
    public async Task Confirmation_rejects_missing_or_mismatched_reference_offer_price()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, null);

        var draft = await store.SaveDraftAsync(scope, 1, "Gift price gate", Now.AddMinutes(-1), null, "IR",
            Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 1m)), default);
        var missing = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignConfirmRejected, missing.Code);
        Assert.Empty(await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync());
        Assert.Equal("draft", (await store.GetAsync(scope, default)).Lifecycle);

        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 100000m, "USD",
            true, true);
        var wrongCurrency = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignConfirmRejected, wrongCurrency.Code);
        Assert.Empty(await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync());

        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 100000m, "IRR",
            true, true);
        var confirmed = await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null,
            default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        Assert.Single(await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync());
    }

    [Fact]
    public async Task Gift_offer_authority_matches_funder_and_records_joint_marketplace_supplier_shares()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 100000m,
            "IRR", true, true);
        var store = Store(db, facts);

        var sellerPlanDocument = Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 1m),
            new FundingPlanInput(Guid.NewGuid(), "campaign_default", null, "seller",
                [new FundingAllocationInput(Guid.NewGuid(), "seller", null, null)]));

        await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(
            new PromotionCampaignScope(campaignId, null), 1, "Admin cannot pick supplier offer",
            Now.AddMinutes(-1), null, "IR", sellerPlanDocument, default));

        facts.Offers[Offer] = OfferReference(Offer, OfferSeller);
        await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(
            new PromotionCampaignScope(campaignId, Seller), 1, "Unrelated supplier",
            Now.AddMinutes(-1), null, "IR", sellerPlanDocument, default));

        facts.Offers[Offer] = OfferReference(Offer, Seller);
        var supplierDraft = await store.SaveDraftAsync(new PromotionCampaignScope(campaignId, Seller), 1,
            "Authorized supplier", Now.AddMinutes(-1), null, "IR", sellerPlanDocument, default);
        await store.TransitionAsync(new PromotionCampaignScope(campaignId, Seller), 2, supplierDraft.RevisionId!.Value,
            "confirmed", null, null, default);
        var supplierCommitment = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal("supplier", supplierCommitment.Authority);
        Assert.Equal(0L, supplierCommitment.CustomerChargeMinor);
        db.ChangeTracker.Clear();

        var jointCampaignId = Guid.NewGuid();
        await Seed(db, jointCampaignId);
        var jointStore = Store(db, facts);
        var jointScope = new PromotionCampaignScope(jointCampaignId, null);
        var jointDraft = await jointStore.SaveDraftAsync(jointScope, 1, "Joint funding", Now.AddMinutes(-1), null,
            "IR", Document(GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), Offer, 2m), SharedSellerPlan(6000)),
            default);
        await jointStore.TransitionAsync(jointScope, 2, jointDraft.RevisionId!.Value, "confirmed", null, null,
            default);

        var joint = await db.Set<CampaignGiftCommitment>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == jointDraft.RevisionId);
        Assert.Equal("marketplace", joint.Authority);
        Assert.Equal(200000L, joint.TotalMinor);
        Assert.Equal(0L, joint.CustomerChargeMinor);
        var shares = await db.Set<CampaignGiftCommitmentShare>().AsNoTracking()
            .Where(x => x.CommitmentId == joint.CommitmentId).OrderBy(x => x.AllocationOrder).ToArrayAsync();
        Assert.Equal(2, shares.Length);
        Assert.Equal("platform", shares[0].PartyType);
        Assert.Equal(4000, shares[0].ShareBps);
        Assert.Equal(80000L, shares[0].ShareAmountMinor);
        Assert.Equal("seller", shares[1].PartyType);
        Assert.Equal(6000, shares[1].ShareBps);
        Assert.Equal(120000L, shares[1].ShareAmountMinor);
    }

    [Fact]
    public async Task Mixed_funding_authority_is_per_benefit_preserves_selections_and_validates_provenance()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var supplierOffer = Guid.NewGuid();
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, OfferSeller);
        facts.Offers[supplierOffer] = OfferReference(supplierOffer, Seller);
        foreach (var offerId in new[] { Offer, supplierOffer })
        {
            facts.GiftFacts[offerId] = new OfferGiftEligibilityFact(offerId, true, false, true, true);
            facts.GiftAvailability[offerId] = new OfferGiftAvailabilityFact(offerId, true, true, true, 5m);
            facts.Prices[offerId] = new PriceQuote(Guid.NewGuid(), offerId, "IR", SalesChannel.Marketplace,
                100000m, "IRR", true, true);
        }
        var store = Store(db, facts);
        var marketBenefitId = Guid.NewGuid();
        var sellerBenefitId = Guid.NewGuid();
        var marketRowId = Guid.NewGuid();
        var adminSellerScope = new PromotionCampaignScope(campaignId, null, Seller);
        var sellerScope = new PromotionCampaignScope(campaignId, Seller, Seller);

        var v1 = await store.SaveDraftAsync(adminSellerScope, 1, "Mixed funding", Now.AddMinutes(-1), null, "IR",
            MixedDocument(
                [GiftBenefit(marketBenefitId, marketRowId, Offer, 1m), PercentageBenefit(sellerBenefitId, 500)],
                [PlatformPlan(), SellerPlan(sellerBenefitId)]), default);
        marketBenefitId = v1.Document!.Benefits[0].BenefitId;
        marketRowId = v1.Document.Benefits[0].GiftItems.Single().RowId;
        sellerBenefitId = v1.Document.Benefits[1].BenefitId;
        var supplierRowId = Guid.NewGuid();
        var marketPlan = PlatformPlan();
        var sellerPlan = SellerPlan(sellerBenefitId);

        var modifiedSelection = MixedDocument(
            [GiftBenefit(marketBenefitId, marketRowId, Offer, 2m), PercentageBenefit(sellerBenefitId, 500)],
            [marketPlan, sellerPlan]);
        var rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(sellerScope, 2,
            "Seller cannot alter marketplace selection", Now.AddMinutes(-1), null, "IR", modifiedSelection, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);

        var changedFunding = MixedDocument(
            [GiftBenefit(marketBenefitId, marketRowId, Offer, 1m), PercentageBenefit(sellerBenefitId, 500)],
            [SharedSellerPlan(6000), sellerPlan]);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(sellerScope, 2,
            "Changed funding invalidates preservation", Now.AddMinutes(-1), null, "IR", changedFunding, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);

        facts.Offers[Offer] = OfferReference(Offer, OtherParty);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(sellerScope, 2,
            "Changed reference invalidates preservation", Now.AddMinutes(-1), null, "IR",
            MixedDocument(
                [GiftBenefit(marketBenefitId, marketRowId, Offer, 1m), PercentageBenefit(sellerBenefitId, 500)],
                [marketPlan, sellerPlan]), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        facts.Offers[Offer] = OfferReference(Offer, OfferSeller);

        var v2 = await store.SaveDraftAsync(sellerScope, 2, "Mixed funding", Now.AddMinutes(-1), null, "IR",
            MixedDocument(
            [
                GiftBenefit(marketBenefitId, marketRowId, Offer, 1m),
                GiftBenefit(sellerBenefitId, supplierRowId, supplierOffer, 1m),
            ], [marketPlan, sellerPlan]), default);
        Assert.Equal(2, v2.Document!.Benefits.Count);
        Assert.Equal(2, v2.Document.Benefits.SelectMany(x => x.GiftItems).Count());

        var removeSupplierSelection = MixedDocument(
            [GiftBenefit(marketBenefitId, marketRowId, Offer, 1m), PercentageBenefit(sellerBenefitId, 500)],
            [marketPlan, sellerPlan]);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(adminSellerScope, 3,
            "Admin cannot remove supplier selection", Now.AddMinutes(-1), null, "IR", removeSupplierSelection, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);

        // Omitting the parent benefit must obey the same authority as removing its individual gift.
        var removeSupplierBenefit = MixedDocument(
            [GiftBenefit(marketBenefitId, marketRowId, Offer, 1m)], [marketPlan]);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(adminSellerScope, 3,
            "Admin cannot remove an entire supplier-funded benefit", Now.AddMinutes(-1), null, "IR",
            removeSupplierBenefit, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);

        var removeMarketplaceBenefit = MixedDocument(
            [GiftBenefit(sellerBenefitId, supplierRowId, supplierOffer, 1m)], [marketPlan, sellerPlan]);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(sellerScope, 3,
            "Seller cannot remove an entire Marketplace-funded benefit", Now.AddMinutes(-1), null, "IR",
            removeMarketplaceBenefit, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        var afterRejectedRemoval = await store.GetAsync(sellerScope, default);
        Assert.Equal(3, afterRejectedRemoval.CampaignRevision);
        Assert.Equal(2, afterRejectedRemoval.Document!.Benefits.SelectMany(x => x.GiftItems).Count());

        var storedGift = await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
            .SingleAsync(x => x.GiftItemId == marketRowId);
        var supplierProperty = typeof(CampaignBenefitGiftItem).GetProperty(
            nameof(CampaignBenefitGiftItem.SupplierPartyId))!;
        supplierProperty.SetValue(storedGift, OtherParty);
        db.Update(storedGift);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.TransitionAsync(sellerScope, 3,
            v2.RevisionId!.Value, "confirmed", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        var restoredGift = await db.Set<CampaignBenefitGiftItem>().SingleAsync(x => x.GiftItemId == marketRowId);
        supplierProperty.SetValue(restoredGift, OfferSeller);
        db.Update(restoredGift);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        facts.Offers[supplierOffer] = OfferReference(supplierOffer, OtherParty);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.TransitionAsync(sellerScope, 3,
            v2.RevisionId!.Value, "confirmed", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        facts.Offers[supplierOffer] = OfferReference(supplierOffer, Seller);

        var confirmed = await store.TransitionAsync(sellerScope, 3, v2.RevisionId!.Value, "confirmed", null, null,
            default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        var commitments = await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync();
        Assert.Equal(2, commitments.Length);
        var marketplace = commitments.Single(x => x.ReferenceOfferId == Offer);
        Assert.Equal("marketplace", marketplace.Authority);
        Assert.Equal(OfferSeller, marketplace.SupplierPartyId);
        var supplier = commitments.Single(x => x.ReferenceOfferId == supplierOffer);
        Assert.Equal("supplier", supplier.Authority);
        Assert.Equal(Seller, supplier.SupplierPartyId);
    }

    [Fact]
    public async Task Admin_seller_scope_does_not_impersonate_supplier_and_enforces_target_owner()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, Seller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, false, true, true);
        facts.GiftAvailability[Offer] = new OfferGiftAvailabilityFact(Offer, true, true, true, 5m);
        facts.Prices[Offer] = new PriceQuote(Guid.NewGuid(), Offer, "IR", SalesChannel.Marketplace, 100000m,
            "IRR", true, true);
        var store = Store(db, facts);
        var benefitId = Guid.NewGuid();
        var adminSellerScope = new PromotionCampaignScope(campaignId, null, Seller);
        var supplierBenefit = GiftBenefit(benefitId, Guid.NewGuid(), Offer, 1m);

        var rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(
            adminSellerScope, 1, "Admin seller cannot pick supplier offer", Now.AddMinutes(-1), null, "IR",
            Document(supplierBenefit, SellerPlan(benefitId)), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);

        var wrongOwner = new PromotionCampaignScope(campaignId, null, OtherParty);
        var missing = await Assert.ThrowsAsync<ContractOperationException>(() => store.GetAsync(wrongOwner, default));
        Assert.Equal(PromotionErrorCodes.Missing, missing.Code);
        missing = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(wrongOwner, 1,
            "Wrong target owner", Now.AddMinutes(-1), null, "IR",
            Document(GiftBenefit(benefitId, Guid.NewGuid(), Offer, 1m)), default));
        Assert.Equal(PromotionErrorCodes.Missing, missing.Code);

        var draft = await store.SaveDraftAsync(adminSellerScope, 1, "Admin seller marketplace selection",
            Now.AddMinutes(-1), null, "IR", Document(GiftBenefit(benefitId, Guid.NewGuid(), Offer, 1m)), default);
        Assert.Equal("draft", draft.Lifecycle);
        Assert.Equal(Offer, draft.Document!.Benefits.Single().GiftItems.Single().OfferId);
    }

    [Fact]
    public async Task Tier_gift_supplier_binds_to_parent_and_survives_confirmed_successor()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        AddGiftOffer(facts, Offer, OfferSeller);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, null);
        var benefitId = Guid.NewGuid();
        var tierId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var benefit = TieredGiftBenefit(benefitId,
            [Tier(tierId, 1, 4, [new GiftRowInput(rowId, "offer", Offer, null, null, 1m)])]);

        var draft = await store.SaveDraftAsync(scope, 1, "Tier gift", Now.AddMinutes(-1), null, "IR",
            Document(benefit), default);
        var stored = await db.Set<CampaignBenefitTierGift>().AsNoTracking().SingleAsync();
        var savedTier = draft.Document!.Benefits.Single().Tiers.Single();
        Assert.Equal(savedTier.Gifts.Single().RowId, stored.TierGiftId);
        Assert.Equal(savedTier.TierId, stored.TierId);
        Assert.Equal(OfferSeller, stored.SupplierPartyId);

        facts.Offers[Offer] = OfferReference(Offer, OtherParty);
        var rejected = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        Assert.Equal("draft", (await store.GetAsync(scope, default)).Lifecycle);
        Assert.Empty(await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync());

        facts.Offers[Offer] = OfferReference(Offer, OfferSeller);
        var confirmed = await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null,
            default);
        var commitment = await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync();
        Assert.Equal(savedTier.Gifts.Single().RowId, commitment.TierGiftId);
        Assert.Equal(OfferSeller, commitment.SupplierPartyId);

        var reopened = await store.GetAsync(scope, default);
        var successor = await store.SaveDraftAsync(scope, confirmed.Snapshot.CampaignRevision, "Tier gift",
            Now.AddMinutes(-1), null, "IR", reopened.Document!, default);
        Assert.Equal(2, successor.RevisionNumber);
        var nextGift = await db.Set<CampaignBenefitTierGift>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == successor.RevisionId);
        var nextTier = successor.Document!.Benefits.Single().Tiers.Single();
        Assert.NotEqual(savedTier.Gifts.Single().RowId, nextGift.TierGiftId);
        Assert.Equal(nextTier.Gifts.Single().RowId, nextGift.TierGiftId);
        Assert.Equal(nextTier.TierId, nextGift.TierId);
        Assert.Equal(OfferSeller, nextGift.SupplierPartyId);
    }

    [Fact]
    public async Task Supplier_funded_tier_gift_remains_authorized_for_owning_seller()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        AddGiftOffer(facts, Offer, Seller);
        var store = Store(db, facts);
        var scope = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var benefit = TieredGiftBenefit(benefitId,
            [Tier(Guid.NewGuid(), 1, 4, [new GiftRowInput(Guid.NewGuid(), "offer", Offer, null, null, 1m)])]);

        var draft = await store.SaveDraftAsync(scope, 1, "Supplier tier gift", Now.AddMinutes(-1), null, "IR",
            Document(benefit, new FundingPlanInput(Guid.NewGuid(), "campaign_default", null, "seller",
                [new FundingAllocationInput(Guid.NewGuid(), "seller", null, null)])), default);
        var stored = await db.Set<CampaignBenefitTierGift>().AsNoTracking().SingleAsync();
        Assert.Equal(Seller, stored.SupplierPartyId);
        var confirmed = await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null,
            default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        Assert.Equal("supplier", (await db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync()).Authority);
    }

    [Fact]
    public async Task Tier_gift_identity_cannot_authorize_relocation_or_ordinary_tier_move()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await Seed(db, campaignId);
        var facts = new Facts();
        AddGiftOffer(facts, Offer, OfferSeller);
        var store = Store(db, facts);
        var admin = new PromotionCampaignScope(campaignId, null);
        var seller = new PromotionCampaignScope(campaignId, Seller);
        var benefitId = Guid.NewGuid();
        var tier1 = Guid.NewGuid();
        var tier2 = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var gift = new GiftRowInput(rowId, "offer", Offer, null, null, 1m);
        var component1 = new TierComponentInput(Guid.NewGuid(), "percentage", 500, null);
        var component2 = new TierComponentInput(Guid.NewGuid(), "percentage", 700, null);
        var initial = TieredGiftBenefit(benefitId,
            [Tier(tier1, 1, 4, [gift], component1), Tier(tier2, 5, 9, [], component2)]);
        var firstDraft = await store.SaveDraftAsync(admin, 1, "Tier relocation", Now.AddMinutes(-1), null, "IR",
            Document(initial), default);
        var saved = firstDraft.Document!.Benefits.Single();
        benefitId = saved.BenefitId;
        tier1 = saved.Tiers[0].TierId;
        tier2 = saved.Tiers[1].TierId;
        rowId = saved.Tiers[0].Gifts.Single().RowId;
        component1 = new TierComponentInput(saved.Tiers[0].Components.Single().ComponentId, "percentage", 500,
            null);
        component2 = new TierComponentInput(saved.Tiers[1].Components.Single().ComponentId, "percentage", 700,
            null);
        gift = new GiftRowInput(rowId, "offer", Offer, null, null, 1m);

        var relocated = TieredGiftBenefit(benefitId,
            [Tier(tier1, 1, 4, [], component1), Tier(tier2, 5, 9, [gift], component2)]);
        var rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(seller, 2,
            "Seller cannot relocate tier gift", Now.AddMinutes(-1), null, "IR", Document(relocated), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        var stored = await db.Set<CampaignBenefitTierGift>().AsNoTracking().SingleAsync();
        Assert.Equal(tier1, stored.TierId);
        Assert.Equal(2, (await store.GetAsync(seller, default)).CampaignRevision);

        var asOrdinary = GiftBenefit(benefitId, rowId, Offer, 1m);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => store.SaveDraftAsync(seller, 2,
            "Seller cannot move tier gift to ordinary row", Now.AddMinutes(-1), null, "IR", Document(asOrdinary),
            default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        Assert.Equal(tier1, (await db.Set<CampaignBenefitTierGift>().AsNoTracking().SingleAsync()).TierId);

        await store.SaveDraftAsync(admin, 2, "Admin relocates tier gift", Now.AddMinutes(-1), null, "IR",
            Document(relocated), default);
        Assert.Equal(tier2, (await db.Set<CampaignBenefitTierGift>().AsNoTracking().SingleAsync()).TierId);

        var ordinaryCampaign = Guid.NewGuid();
        await Seed(db, ordinaryCampaign);
        var ordinaryStore = Store(db, facts);
        var ordinaryAdmin = new PromotionCampaignScope(ordinaryCampaign, null);
        var ordinarySeller = new PromotionCampaignScope(ordinaryCampaign, Seller);
        var ordinaryBenefitId = Guid.NewGuid();
        var ordinaryRow = Guid.NewGuid();
        var ordinarySaved = await ordinaryStore.SaveDraftAsync(ordinaryAdmin, 1, "Ordinary gift",
            Now.AddMinutes(-1), null, "IR", Document(GiftBenefit(ordinaryBenefitId, ordinaryRow, Offer, 1m)),
            default);
        var savedOrdinaryBenefit = ordinarySaved.Document!.Benefits.Single();
        ordinaryBenefitId = savedOrdinaryBenefit.BenefitId;
        ordinaryRow = savedOrdinaryBenefit.GiftItems.Single().RowId;
        var promoted = TieredGiftBenefit(ordinaryBenefitId,
            [Tier(Guid.NewGuid(), 1, 4, [new GiftRowInput(ordinaryRow, "offer", Offer, null, null, 1m)])]);
        rejected = await Assert.ThrowsAsync<ContractOperationException>(() => ordinaryStore.SaveDraftAsync(
            ordinarySeller, 2, "Seller cannot promote ordinary gift into tier", Now.AddMinutes(-1), null, "IR",
            Document(promoted), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, rejected.Code);
        Assert.Equal(ordinaryRow, (await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == ordinarySaved.RevisionId)).GiftItemId);
        await ordinaryStore.SaveDraftAsync(ordinaryAdmin, 2, "Admin promotes ordinary gift", Now.AddMinutes(-1),
            null, "IR", Document(promoted), default);
        var promotedRevision = (await ordinaryStore.GetAsync(ordinaryAdmin, default)).RevisionId!.Value;
        Assert.Empty(await db.Set<CampaignBenefitGiftItem>().AsNoTracking()
            .Where(x => x.RevisionId == promotedRevision).ToArrayAsync());
        Assert.Equal(OfferSeller, (await db.Set<CampaignBenefitTierGift>().AsNoTracking()
            .SingleAsync(x => x.RevisionId == promotedRevision)).SupplierPartyId);
    }

    [Fact]
    public async Task Offer_only_items_matrix_derives_exact_recipients_and_rejects_stale_binding_before_writes()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        var effectiveFrom = Now.AddDays(10);
        var effectiveTo = Now.AddDays(20);
        var deadline = Now.AddDays(2);
        await SeedApprovedOfferScope(db, campaignId, Offer, effectiveFrom, effectiveTo);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, OfferSeller);
        facts.GiftFacts[Offer] = new OfferGiftEligibilityFact(Offer, true, true, false, false);
        var resolver = new ScopeResolver
        {
            Proof = new PromotionScopedPriceProof(true,
                [new ScopedPriceOfferFact(Offer, OfferSeller, 1000, "IRR")], []),
        };
        var store = Store(db, facts, resolver);
        var scope = new PromotionCampaignScope(campaignId, null);
        var benefitId = Guid.NewGuid();
        var document = Document(MatrixBenefit(benefitId, Offer, 500)) with { ParticipationDeadline = deadline };

        var draft = await store.SaveDraftAsync(scope, 1, "Matrix recipients", effectiveFrom, effectiveTo, "IR",
            document, default);
        Assert.Equal(1, resolver.ProofCalls);
        Assert.Null(resolver.LastProofSeller);
        Assert.Matches("^[0-9a-f]{64}$", draft.Document!.Benefits.Single().SetPriceScopeBinding);

        resolver.Proof = new PromotionScopedPriceProof(true,
            [new ScopedPriceOfferFact(Offer, OtherParty, 1000, "IRR")], []);
        var stale = await Assert.ThrowsAsync<ContractOperationException>(() =>
            store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null, default));
        Assert.Equal(PromotionErrorCodes.CampaignConfirmRejected, stale.Code);
        Assert.Equal("draft", (await store.GetAsync(scope, default)).Lifecycle);
        Assert.Empty(await db.Set<CampaignParticipationRequest>().AsNoTracking().ToArrayAsync());
        Assert.Empty(await db.Set<CampaignConsentScopeSnapshot>().AsNoTracking().ToArrayAsync());
        Assert.Empty(await db.Set<CampaignGiftCommitment>().AsNoTracking().ToArrayAsync());
        Assert.Equal(0, resolver.Calls);

        resolver.Proof = new PromotionScopedPriceProof(true,
            [new ScopedPriceOfferFact(Offer, OfferSeller, 1000, "IRR")], []);
        var confirmed = await store.TransitionAsync(scope, 2, draft.RevisionId!.Value, "confirmed", null, null,
            default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        var request = await db.Set<CampaignParticipationRequest>().AsNoTracking().SingleAsync();
        Assert.Equal(OfferSeller, request.SellerPartyId);
        Assert.Contains(PromotionParticipationRoles.Selling, request.Roles);
        Assert.Equal(0, resolver.Calls);
    }

    private static async Task Seed(PromotionDbContext db, Guid campaignId)
    {
        db.Add(CommercialCampaign.CreateDraft(campaignId, Seller, "S11 Campaign", Now.AddMinutes(-1), null, Now, "IR"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    // Reuse these controlled authoritative facts in the DEV PostgreSQL workspace rollback test.
    internal static ICampaignContractStore WorkspaceContractStore(PromotionDbContext db) => Store(db, new Facts());
    internal static CampaignContractDocument WorkspaceDocument() => Document(PercentageBenefit(Guid.NewGuid(), 1000));

    private static CampaignContractStore Store(PromotionDbContext db, Facts facts, ScopeResolver? resolver = null) =>
        new(db, new FixedClock(), new SeqIds(), new AllowGuard(), facts.PartnersRegistry, facts.GiftLookup,
            facts.OfferGateway, facts.BundleLookup, facts.PriceGateway, resolver ?? new ScopeResolver(),
            new LanguageRegistry(), giftQuantityPolicies: facts, currencyReferences: facts);

    private static CampaignContractDocument Document(BenefitInput benefit, FundingPlanInput? plan = null) =>
        new("IRR", null, [benefit], [plan ?? PlatformPlan()], new LimitsInput("limited", 1_000_000, 100, 2,
            "campaign", 500_000, "auto", null, []));

    private static CampaignContractDocument MixedDocument(BenefitInput[] benefits, FundingPlanInput[] plans) =>
        new("IRR", null, benefits, plans, new LimitsInput("limited", 1_000_000, 100, 2,
            "campaign", 500_000, "auto", null, []));

    private static FundingPlanInput SellerPlan(Guid benefitId) =>
        new(Guid.NewGuid(), "benefit_override", benefitId, "seller",
            [new FundingAllocationInput(Guid.NewGuid(), "seller", null, null)]);

    private static BenefitInput PercentageBenefit(Guid benefitId, int bps) =>
        new(benefitId, "single", "percentage_off", null, null, null, "once", null, null, bps, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, [], [], [], [], [], []);

    private static BenefitInput GiftBenefit(Guid benefitId, Guid giftRowId, Guid offerId, decimal quantity) =>
        new(benefitId, "single", "gift_product", null, null, null, "once", null, null, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null,
            [new GiftRowInput(giftRowId, "offer", offerId, null, null, quantity)],
            [], [], [], [], []);

    private static BenefitInput TieredGiftBenefit(Guid benefitId, IReadOnlyList<TierInput> tiers) =>
        PercentageBenefit(benefitId, 0) with
        {
            Form = "tiered", Family = null, PercentageBps = null, ReceiptMode = null, TierBasis = "quantity",
            TierMode = "final", QuantityPrecision = 0, Tiers = tiers,
        };

    private static TierInput Tier(Guid tierId, decimal from, decimal to, IReadOnlyList<GiftRowInput> gifts,
        TierComponentInput? component = null) =>
        new(tierId, "quantity", from, to, null, null, component is null ? [] : [component], gifts, []);

    private static BenefitInput MatrixBenefit(Guid benefitId, Guid offerId, long specialPriceMinor) =>
        PercentageBenefit(benefitId, 0) with
        {
            Family = "set_price", PercentageBps = null, SetPriceVariant = "unit",
            SetPriceTargets = [new SetPriceTargetInput(Guid.NewGuid(), offerId, specialPriceMinor, "IRR")],
            SetPriceScopeMode = "items",
        };

    private static void AddGiftOffer(Facts facts, Guid offerId, Guid sellerId)
    {
        facts.Offers[offerId] = OfferReference(offerId, sellerId);
        facts.GiftFacts[offerId] = new OfferGiftEligibilityFact(offerId, true, false, true, true);
        facts.GiftAvailability[offerId] = new OfferGiftAvailabilityFact(offerId, true, true, true, 5m);
        facts.Prices[offerId] = new PriceQuote(Guid.NewGuid(), offerId, "IR", SalesChannel.Marketplace, 100000m,
            "IRR", true, true);
    }

    private static async Task SeedApprovedOfferScope(PromotionDbContext db, Guid campaignId, Guid offerId,
        DateTimeOffset effectiveFrom, DateTimeOffset effectiveTo)
    {
        var campaign = CommercialCampaign.CreateDraft(campaignId, null, "Matrix", effectiveFrom, effectiveTo, Now,
            "IR");
        db.Add(campaign);
        var rule = campaign.CreateRuleDraft(Guid.NewGuid(), "Rule", Now);
        db.Add(rule);
        var versionId = Guid.NewGuid();
        db.Add(PromotionVersion.CreateDraft(versionId, rule.PromotionId, 1, Now));
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, null, 0, "all", Now);
        var itemScope = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, root, 0, "any", Now);
        var conditions = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, root, 1, "all", Now);
        db.AddRange(root, itemScope, conditions);
        var node = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), versionId, itemScope, 0, "offer_id",
            "in", false, Now);
        node.ApplyMembershipDelta(1, 0);
        var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, Now);
        db.AddRange(node, set, PromotionConditionMember.Create(set, offerId));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static FundingPlanInput PlatformPlan() =>
        new(Guid.NewGuid(), "campaign_default", null, "platform",
            [new FundingAllocationInput(Guid.NewGuid(), "platform", null, null)]);

    private static FundingPlanInput SharedPartnerPlan(Guid partnerId, int partnerBps) =>
        new(Guid.NewGuid(), "campaign_default", null, "shared",
        [
            new FundingAllocationInput(Guid.NewGuid(), "platform", null, 10000 - partnerBps),
            new FundingAllocationInput(Guid.NewGuid(), "partner", partnerId, partnerBps),
        ]);

    private static FundingPlanInput SharedSellerPlan(int sellerBps) =>
        new(Guid.NewGuid(), "campaign_default", null, "shared",
        [
            new FundingAllocationInput(Guid.NewGuid(), "platform", null, 10000 - sellerBps),
            new FundingAllocationInput(Guid.NewGuid(), "seller", null, sellerBps),
        ]);

    private static OfferReference OfferReference(Guid offerId, Guid sellerPartyId) =>
        new(offerId, Guid.NewGuid(), sellerPartyId, SalesChannel.Marketplace, OfferStatus.Active, "SKU-1");

    private static DbContextOptions<PromotionDbContext> Db() =>
        new DbContextOptionsBuilder<PromotionDbContext>().UseInMemoryDatabase("contract-" + Guid.NewGuid().ToString("N"))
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

    private sealed class AllowGuard : IPromotionUseCaseGuard
    {
        public Task EnsureCanMutateAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // Canonical language authority for locale-key validation in the profile save path.
    private sealed class LanguageRegistry : ILanguageLookup
    {
        public Task<IReadOnlyList<LanguageLookupSnapshot>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<LanguageLookupSnapshot>>(
            [
                new LanguageLookupSnapshot(Guid.Parse("01a030d1-40cb-7000-8abe-6d31739957a1"), "fa-IR", "fa-IR",
                    "fa", true) { IsActive = true, Direction = "rtl" },
                new LanguageLookupSnapshot(Guid.Parse("01a030d1-40cb-7000-8abe-6d31739957a2"), "en-US", "en-US",
                    "en", false) { IsActive = true, Direction = "ltr" },
            ]);
    }

    private sealed class Facts : ICommercialPartnerRegistry, IOfferGiftEligibilityLookup, IOfferLookupGateway,
        IOfferBundleLookup, IPriceLookupGateway, ICurrencyReferenceReader, ICatalogCartQuantityPolicyGateway
    {
        public Dictionary<Guid, CommercialPartnerReference> Partners { get; } = [];
        public Dictionary<Guid, OfferGiftEligibilityFact> GiftFacts { get; } = [];
        public Dictionary<Guid, OfferGiftAvailabilityFact> GiftAvailability { get; } = [];
        public Dictionary<Guid, OfferReference> Offers { get; } = [];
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


        public ICommercialPartnerRegistry PartnersRegistry => this;
        public IOfferGiftEligibilityLookup GiftLookup => this;
        public IOfferLookupGateway OfferGateway => this;
        public IOfferBundleLookup BundleLookup => this;
        public IPriceLookupGateway PriceGateway => this;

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
            CancellationToken cancellationToken) => Task.FromResult<BundleDefinitionReference?>(null);

        public Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> FindBundlesBatchAsync(
            IReadOnlyCollection<BundleRevisionKey> keys, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>>(
                new Dictionary<BundleRevisionKey, BundleDefinitionReference>());

        public Task<BundleAvailabilityFact?> GetBundleAvailabilityAsync(Guid bundleId, long bundleRevision,
            CancellationToken cancellationToken) => Task.FromResult<BundleAvailabilityFact?>(null);

        public Task<PriceQuote?> ResolvePriceAsync(PriceResolutionQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(Prices.TryGetValue(query.OfferId, out var quote) ? quote : null);

        public Task<IReadOnlyDictionary<Guid, PriceQuote>> ResolvePricesBatchAsync(
            IReadOnlyCollection<Guid> offerIds, string market, SalesChannel channel, string currency,
            DateTimeOffset at, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PriceQuote>>(offerIds.Distinct()
                .Where(Prices.ContainsKey).ToDictionary(id => id, id => Prices[id]));

        public Task<IReadOnlyDictionary<Guid, PriceQuote>> ResolveCampaignPricesBatchAsync(
            IReadOnlyCollection<Guid> offerIds, Guid campaignId, string market, SalesChannel channel,
            string currency, DateTimeOffset at, CancellationToken cancellationToken) =>
            ResolvePricesBatchAsync(offerIds, market, channel, currency, at, cancellationToken);
    }

    internal sealed class ScopeResolver : IPromotionItemScopeResolver
    {
        public List<Guid> Sellers { get; } = [];
        public int Calls { get; private set; }
        public PromotionItemScopeSpec? LastScope { get; private set; }
        public PromotionScopedPriceProof? Proof { get; set; }
        public int ProofCalls { get; private set; }
        public Guid? LastProofSeller { get; private set; }

        public Task<PromotionScopedPriceProof> ReadScopedPriceOffersAsync(Guid? ownerSellerId, string? market,
            string currency, PromotionQualificationScope scope, CancellationToken token)
        {
            ProofCalls++;
            LastProofSeller = ownerSellerId;
            return Task.FromResult(Proof ?? new PromotionScopedPriceProof(false, []));
        }

        public Task<IReadOnlyList<Guid>> ListAllEligibleSellerIdsAsync(Guid? ownerSellerId, string currency,
            PromotionItemScopeSpec scope, CancellationToken token)
        {
            Calls++;
            LastScope = scope;
            return Task.FromResult<IReadOnlyList<Guid>>(Sellers.ToArray());
        }

        public Task<PromotionItemScopeResult> ResolveAsync(PromotionItemScopeResolveRequest request,
            CancellationToken token) => throw new NotSupportedException();

        public Task<PromotionItemScopeMatchedResult> QueryMatchedAsync(PromotionItemScopeMatchedRequest request,
            CancellationToken token) => throw new NotSupportedException();

        public Task<PromotionItemScopeSellerRosterResult> QuerySellerRosterAsync(
            PromotionItemScopeSellerRosterRequest request, CancellationToken token) => throw new NotSupportedException();

        public Task<PromotionItemScopeResult> ResolvePriceEligibilityAsync(
            PromotionItemScopeEligibilityRequest request, CancellationToken token) => throw new NotSupportedException();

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
