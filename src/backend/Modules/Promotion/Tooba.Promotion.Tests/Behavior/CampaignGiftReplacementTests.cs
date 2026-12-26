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
/// F04 seller gift replacement: authoring opt-in, immutable baseline commitments, versioned seller
/// proposals with exact displayed economics, owner decisions, and seller-scoped effective terms.
/// </summary>
public sealed class CampaignGiftReplacementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EffectiveFrom = Now.AddDays(10);
    private static readonly DateTimeOffset EffectiveTo = Now.AddDays(20);
    private static readonly DateTimeOffset Deadline = Now.AddDays(2);
    private static readonly Guid SellerA = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995811");
    private static readonly Guid SellerB = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995812");
    private static readonly Guid SellerC = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995813");
    private static readonly Guid Admin = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995814");

    [Fact]
    public async Task Authoring_flag_defaults_off_is_fingerprinted_and_admin_nominates_seller_funded_gift_on_platform_campaign()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var benefitId = Guid.NewGuid();
        var giftRowId = Guid.NewGuid();
        var offerA = AddOffer(w, SellerA, 120000m);
        var scopeOffer = AddOffer(w, SellerC, 50000m);
        await SeedPlatformCampaign(w.Db, campaignId, [scopeOffer]);
        w.Resolver.Sellers = [SellerA];
        var document = PlatformDocument(GiftBenefit(benefitId, giftRowId, offerA, 1m), SellerPlan());
        var scope = AdminScope(campaignId);

        var legacy = await w.Contracts.SaveDraftAsync(scope, 1, "Gifts", EffectiveFrom, EffectiveTo, "IR",
            document, default);
        Assert.False(legacy.AllowSellerGiftReplacement);
        var offDraft = await w.Contracts.SaveDraftAsync(scope, legacy.CampaignRevision, "Gifts", EffectiveFrom,
            EffectiveTo, "IR", document, default, new CampaignContractProfile(null, null, false, false));
        Assert.False(offDraft.AllowSellerGiftReplacement);
        Assert.Equal(legacy.TermsFingerprint, offDraft.TermsFingerprint);

        var onDraft = await w.Contracts.SaveDraftAsync(scope, offDraft.CampaignRevision, "Gifts", EffectiveFrom,
            EffectiveTo, "IR", document, default, new CampaignContractProfile(null, null, false, true));
        Assert.True(onDraft.AllowSellerGiftReplacement);
        Assert.NotEqual(offDraft.TermsFingerprint, onDraft.TermsFingerprint);

        var offAgain = await w.Contracts.SaveDraftAsync(scope, onDraft.CampaignRevision, "Gifts", EffectiveFrom,
            EffectiveTo, "IR", document, default, new CampaignContractProfile(null, null, false, false));
        Assert.False(offAgain.AllowSellerGiftReplacement);
        Assert.Equal(offDraft.TermsFingerprint, offAgain.TermsFingerprint);

        var enabled = await w.Contracts.SaveDraftAsync(scope, offAgain.CampaignRevision, "Gifts", EffectiveFrom,
            EffectiveTo, "IR", document, default, new CampaignContractProfile(null, null, false, true));
        Assert.True((await w.Contracts.GetAsync(scope, default)).AllowSellerGiftReplacement);

        // Zero platform share is seller-funded; admin of a platform-owned campaign may nominate the
        // supplier from the server-resolved offer reference.
        var confirmed = await w.Contracts.TransitionAsync(scope, enabled.CampaignRevision,
            enabled.RevisionId!.Value, "confirmed", null, null, default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        var commitment = Assert.Single(confirmed.Snapshot.GiftCommitments!);
        Assert.Equal(SellerA, commitment.SupplierPartyId);
        Assert.Equal("supplier", commitment.Authority);
        Assert.Equal("120000", commitment.TotalMinor);
        Assert.Equal("seller", Assert.Single(commitment.Shares).PartyType);
        Assert.Equal("120000", Assert.Single(commitment.Shares).ShareAmountMinor);

        // Nomination is not seller consent: the letter is open with no proposal or agreement.
        var request = await RequestFor(w, campaignId, SellerA);
        Assert.Contains(PromotionParticipationRoles.GiftSupplier, RoleList(request.Roles));
        var letter = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
        Assert.True(letter.AllowSellerGiftReplacement);
        Assert.True(letter.CanAccept);
        Assert.True(letter.CanProposeGiftReplacement);
        Assert.Null(letter.PendingGiftReplacement);
        Assert.Null(letter.EffectiveGiftReplacement);
        var row = Assert.Single(letter.ReplaceableGiftRows!);
        giftRowId = row.GiftRowId;
        Assert.Equal(offerA, row.ReferenceOfferId);
        Assert.Equal(1m, row.Quantity);
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementProposal>().AsNoTracking().ToArrayAsync());
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementAgreement>().AsNoTracking().ToArrayAsync());
        Assert.Equal(CampaignParticipationStatuses.Pending, (await RequestFor(w, campaignId, SellerA)).Status);

        // Seller scope on a platform-owned campaign is not-found; admin cannot author a seller-funded
        // gift on a seller-owned campaign.
        await ExpectCode(() => w.Contracts.GetAsync(new PromotionCampaignScope(campaignId, SellerA), default),
            PromotionErrorCodes.Missing);
        var sellerCampaignId = Guid.NewGuid();
        w.Db.Add(CommercialCampaign.CreateDraft(sellerCampaignId, SellerA, "Owned", EffectiveFrom, EffectiveTo,
            Now, "IR"));
        await w.Db.SaveChangesAsync();
        w.Db.ChangeTracker.Clear();
        await ExpectCode(() => w.Contracts.SaveDraftAsync(AdminScope(sellerCampaignId), 1, "Owned", EffectiveFrom,
            EffectiveTo, "IR", document, default, new CampaignContractProfile(null, null, false, true)),
            PromotionErrorCodes.CampaignValidation);
    }

    [Fact]
    public async Task Flag_off_blocks_replacement_and_preserves_ordinary_accept_and_decline()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var giftRowId = Guid.NewGuid();
        var offerA = AddOffer(w, SellerA, 120000m);
        var offerAlt = AddOffer(w, SellerA, 150000m);
        var scopeOffer = AddOffer(w, SellerC, 50000m);
        var setup = await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
            [SellerPlan()], allowReplacement: false, [scopeOffer], [SellerA, SellerC]);
        giftRowId = await RowForOffer(w, offerA);

        var sellerARequest = await RequestFor(w, campaignId, SellerA);
        var letter = await w.Participation.GetLetterAsync(SellerA, sellerARequest.RequestId, default);
        Assert.False(letter.AllowSellerGiftReplacement);
        Assert.False(letter.CanProposeGiftReplacement);
        Assert.Empty(letter.ReplaceableGiftRows!);
        Assert.True(letter.CanAccept);

        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, sellerARequest.RequestId,
            giftRowId, "offer", offerAlt, null, null, default), PromotionErrorCodes.GiftReplacementNotAllowed);
        await ExpectCode(() => w.Contracts.QuoteGiftReplacementAsync(campaignId, setup.RevisionNumber, SellerA,
            giftRowId, "offer", offerAlt, null, null, default), PromotionErrorCodes.GiftReplacementNotAllowed);
        await ExpectCode(() => w.Participation.SubmitGiftReplacementAsync(SellerA, sellerARequest.RequestId,
            new GiftReplacementSubmission(giftRowId, "offer", offerAlt, null, null, new string('b', 64),
                new string('c', 64), new string('d', 64)), default), PromotionErrorCodes.GiftReplacementNotAllowed);

        var accepted = await w.Participation.RespondAsync(SellerA, sellerARequest.RequestId, true, default);
        Assert.Equal(CampaignParticipationStatuses.Accepted, accepted.Status);
        Assert.False(accepted.CanRespond);
        var sellerCRequest = await RequestFor(w, campaignId, SellerC);
        var declined = await w.Participation.RespondAsync(SellerC, sellerCRequest.RequestId, false, default);
        Assert.Equal(CampaignParticipationStatuses.Declined, declined.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(2)]
    public async Task Replacement_rejects_missing_or_mismatched_frozen_currency_scale(int? frozenScale)
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var row = Guid.NewGuid();
        var originalOffer = AddOffer(w, SellerA, 200000m);
        var replacementOffer = AddOffer(w, SellerA, 300000m);
        await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), row, originalOffer, 1m)],
            [SharedSellerPlan(6000)], allowReplacement: true, [originalOffer], [SellerA]);
        row = await RowForOffer(w, originalOffer);
        var request = await RequestFor(w, campaignId, SellerA);
        // InMemory-only historical fixture; the real confirmed baseline is never modified by a quote.
        w.Db.ChangeTracker.Clear();
        var commitment = await w.Db.Set<CampaignGiftCommitment>().SingleAsync();
        w.Db.Entry(commitment).Property(x => x.CurrencyDecimalPlaces).CurrentValue = frozenScale;
        await w.Db.SaveChangesAsync();
        w.Db.ChangeTracker.Clear();

        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, row,
            "offer", replacementOffer, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
        Assert.Equal(frozenScale, (await w.Db.Set<CampaignGiftCommitment>().AsNoTracking().SingleAsync()).CurrencyDecimalPlaces);
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementProposal>().AsNoTracking().ToArrayAsync());
    }

    [Fact]
    public async Task Enabled_shared_plan_proposal_blocks_competing_accept_and_recalculates_shares()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var giftRowId = Guid.NewGuid();
        var offerA = AddOffer(w, SellerA, 200000m);
        var offerAlt = AddOffer(w, SellerA, 300000m);
        var offerAlt2 = AddOffer(w, SellerA, 180000m);
        var setup = await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
            [SharedSellerPlan(6000)], allowReplacement: true, [offerA], [SellerA]);
        giftRowId = await RowForOffer(w, offerA);
        var request = await RequestFor(w, campaignId, SellerA);

        var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", offerAlt, null, null, default);
        Assert.Equal(request.RequestId, quote.RequestId);
        Assert.Equal(campaignId, quote.CampaignId);
        Assert.Equal(setup.RevisionNumber, quote.CampaignRevision);
        Assert.Equal(setup.RevisionId, quote.RevisionId);
        Assert.Equal(setup.TermsFingerprint, quote.RevisionTermsFingerprint);
        Assert.Equal(Deadline, quote.ResponseDeadline);
        Assert.Equal(SellerA, quote.SellerPartyId);
        Assert.Equal(giftRowId, quote.GiftRowId);
        Assert.Equal("marketplace", quote.Original.Authority);
        Assert.Equal("marketplace", quote.Proposed.Authority);
        Assert.Equal("IRR", quote.Original.Currency);
        Assert.Equal("IRR", quote.Proposed.Currency);
        Assert.Equal(0, quote.Original.CurrencyDecimalPlaces);
        Assert.Equal(0, quote.Proposed.CurrencyDecimalPlaces);
        Assert.Equal("IR", quote.Proposed.Market);
        Assert.Equal(200000, quote.Original.TotalMinor);
        Assert.Equal(300000, quote.Proposed.TotalMinor);
        Assert.Equal(300000, quote.Proposed.UnitPriceMinor);
        Assert.Equal(1m, quote.Proposed.Quantity);
        Assert.Equal(quote.Original.PlanId, quote.Proposed.PlanId);
        Assert.Equal(quote.Original.BenefitId, quote.Proposed.BenefitId);
        Assert.Equal(2, quote.Original.Shares.Count);
        var originalPlatform = quote.Original.Shares.Single(s => s.PartyType == "platform");
        var originalSeller = quote.Original.Shares.Single(s => s.PartyType == "seller");
        Assert.Equal(4000, originalPlatform.ShareBps);
        Assert.Equal(80000, originalPlatform.ShareAmountMinor);
        Assert.Equal(6000, originalSeller.ShareBps);
        Assert.Equal(120000, originalSeller.ShareAmountMinor);
        var proposedPlatform = quote.Proposed.Shares.Single(s => s.PartyType == "platform");
        var proposedSeller = quote.Proposed.Shares.Single(s => s.PartyType == "seller");
        Assert.Equal(4000, proposedPlatform.ShareBps);
        Assert.Equal(120000, proposedPlatform.ShareAmountMinor);
        Assert.Equal(6000, proposedSeller.ShareBps);
        Assert.Equal(180000, proposedSeller.ShareAmountMinor);
        Assert.Equal(64, quote.OriginalTermsFingerprint.Length);
        Assert.Equal(64, quote.ProposedTermsFingerprint.Length);
        Assert.Equal(GiftReplacementTerms.CombineFingerprint(request.RequestId, setup.RevisionId, SellerA,
            quote.OriginalTermsFingerprint, quote.ProposedTermsFingerprint), quote.TermsFingerprint);

        var submitted = await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(quote), default);
        var pending = Assert.IsType<SellerGiftReplacementProposalView>(submitted.PendingGiftReplacement);
        Assert.Equal(1, pending.ProposalVersion);
        Assert.Equal("pending", pending.Status);
        Assert.Equal(quote.TermsFingerprint, pending.TermsFingerprint);
        Assert.Equal(300000, pending.ProposedTotalMinor);
        Assert.Equal(120000, pending.Proposed!.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor);
        Assert.Equal(180000, pending.Proposed.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor);
        Assert.Equal(200000, pending.Original!.TotalMinor);
        Assert.Equal(Deadline, pending.ResponseDeadline);
        Assert.Null(pending.DecidedByActorId);
        Assert.Null(pending.DecidedAt);
        Assert.False(submitted.CanAccept);
        Assert.False(submitted.CanProposeGiftReplacement);
        Assert.True(submitted.CanRespond);

        // Idempotent retry of the same still-pending proposal returns the same version; any
        // competing proposal or tampered displayed fingerprint is rejected while pending.
        var retried = await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(quote), default);
        var retriedPending = Assert.IsType<SellerGiftReplacementProposalView>(retried.PendingGiftReplacement);
        Assert.Equal(pending.ProposalId, retriedPending.ProposalId);
        Assert.Equal(1, retriedPending.ProposalVersion);
        var competing = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", offerAlt2, null, null, default);
        await ExpectCode(() => w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(competing), default), PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(quote) with { ProposedTermsFingerprint = new string('0', 64) }, default),
            PromotionErrorCodes.GiftReplacementRejected);

        // A pending replacement blocks competing acceptance of the original terms.
        await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, true, default),
            PromotionErrorCodes.GiftReplacementRejected);
        Assert.Equal(CampaignParticipationStatuses.Pending, (await RequestFor(w, campaignId, SellerA)).Status);

        // Foreign seller and wrong-owner scopes cannot read or decide this request.
        await ExpectCode(() => w.Participation.GetLetterAsync(SellerB, request.RequestId, default),
            PromotionErrorCodes.ParticipationRequestMissing);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerB, request.RequestId, giftRowId,
            "offer", offerAlt, null, null, default), PromotionErrorCodes.ParticipationRequestMissing);
        await ExpectCode(() => w.Participation.WithdrawGiftReplacementAsync(SellerB, request.RequestId,
            pending.ProposalId, 1, default), PromotionErrorCodes.ParticipationRequestMissing);
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(
            new CampaignCustomerEditScope(new PromotionCampaignScope(campaignId, null, SellerB), Admin),
            request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
            PromotionErrorCodes.Missing);
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(Guid.NewGuid()),
            request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
            PromotionErrorCodes.Missing);
        await ExpectCode(() => w.Participation.RejectGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, Guid.NewGuid(), 1, pending.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementProposalMissing);
        await ExpectCode(() => w.Participation.WithdrawGiftReplacementAsync(SellerA, request.RequestId,
            Guid.NewGuid(), 1, default), PromotionErrorCodes.GiftReplacementProposalMissing);
        await ExpectCode(() => w.Participation.RejectGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, 2, pending.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.RejectGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, 1, new string('0', 64), default),
            PromotionErrorCodes.GiftReplacementRejected);

        // Rejection keeps the original letter unanswered on original terms and records actor/time.
        var rejected = await w.Participation.RejectGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default);
        Assert.Equal("rejected", rejected.ProposalStatus);
        Assert.Equal(CampaignParticipationStatuses.Pending, rejected.RequestStatus);
        Assert.Null(rejected.Agreement);
        var afterReject = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
        Assert.Null(afterReject.PendingGiftReplacement);
        Assert.Null(afterReject.EffectiveGiftReplacement);
        Assert.Equal(CampaignParticipationStatuses.Pending, afterReject.Status);
        Assert.True(afterReject.CanAccept);
        Assert.True(afterReject.CanRespond);
        Assert.True(afterReject.CanProposeGiftReplacement);
        var rejectedView = Assert.Single(afterReject.GiftReplacementHistory!);
        Assert.Equal("rejected", rejectedView.Status);
        Assert.Equal(Admin, rejectedView.DecidedByActorId);
        Assert.Equal(Now, rejectedView.DecidedAt);
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementAgreement>().AsNoTracking().ToArrayAsync());

        // A fresh proposal opens version 2; approval atomically finalizes participation with new shares.
        var freshQuote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", offerAlt2, null, null, default);
        var resubmitted = await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(freshQuote), default);
        var second = Assert.IsType<SellerGiftReplacementProposalView>(resubmitted.PendingGiftReplacement);
        Assert.Equal(2, second.ProposalVersion);
        var approved = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, second.ProposalId, 2, second.TermsFingerprint, default);
        Assert.Equal("approved", approved.ProposalStatus);
        Assert.Equal(CampaignParticipationStatuses.Accepted, approved.RequestStatus);
        var agreement = Assert.IsType<CampaignGiftReplacementAgreementView>(approved.Agreement);
        Assert.Equal(second.ProposalId, agreement.ProposalId);
        Assert.Equal(2, agreement.ProposalVersion);
        Assert.Equal(SellerA, agreement.SellerPartyId);
        Assert.Equal(Admin, agreement.ApprovedByActorId);
        Assert.Equal(Now, agreement.ApprovedAt);
        Assert.Equal(200000, agreement.Original!.TotalMinor);
        Assert.Equal(120000, agreement.Original.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor);
        Assert.Equal(72000, agreement.Proposed!.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor);
        Assert.Equal(108000, agreement.Proposed.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor);
        Assert.Equal(CampaignParticipationStatuses.Accepted, (await RequestFor(w, campaignId, SellerA)).Status);

        // Idempotent approval retry returns the same agreement; stale version/fingerprint is rejected.
        var replayed = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, second.ProposalId, 2, second.TermsFingerprint, default);
        Assert.Equal("approved", replayed.ProposalStatus);
        Assert.Equal(agreement.AgreementId, replayed.Agreement!.AgreementId);
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, second.ProposalId, 1, second.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, second.ProposalId, 2, new string('a', 64), default),
            PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.RejectGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, second.ProposalId, 2, second.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, true, default),
            PromotionErrorCodes.ParticipationResponseRejected);

        var afterApprove = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
        Assert.Equal(CampaignParticipationStatuses.Accepted, afterApprove.Status);
        Assert.False(afterApprove.CanRespond);
        Assert.False(afterApprove.CanProposeGiftReplacement);
        Assert.Null(afterApprove.PendingGiftReplacement);
        Assert.Equal(agreement.AgreementId, afterApprove.EffectiveGiftReplacement!.AgreementId);
        Assert.Equal(2, afterApprove.GiftReplacementHistory!.Count);
        Assert.DoesNotContain(afterApprove.GiftReplacementHistory, p => p.Status == "pending");
        Assert.Equal(["rejected", "approved"],
            afterApprove.GiftReplacementHistory.OrderBy(p => p.ProposalVersion).Select(p => p.Status).ToArray());
        await ExpectCode(() => w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(freshQuote), default), PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", offerAlt, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
    }

    [Fact]
    public async Task Withdraw_decline_exclusion_expiry_and_supersession_invalidate_pending_proposals()
    {
        // Withdraw then decline: decline stays allowed and invalidates any outstanding proposal.
        {
            var w = CreateWorld();
            await using var _ = w.Db;
            var campaignId = Guid.NewGuid();
            var giftRowId = Guid.NewGuid();
            var offerA = AddOffer(w, SellerA, 200000m);
            var offerAlt = AddOffer(w, SellerA, 260000m);
            var offerAlt2 = AddOffer(w, SellerA, 240000m);
            await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
                [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
            giftRowId = await RowForOffer(w, offerA);
            var request = await RequestFor(w, campaignId, SellerA);
            var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
                "offer", offerAlt, null, null, default);
            var pending = Assert.IsType<SellerGiftReplacementProposalView>(
                (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                    default)).PendingGiftReplacement);
            await ExpectCode(() => w.Participation.WithdrawGiftReplacementAsync(SellerA, request.RequestId,
                pending.ProposalId, 2, default), PromotionErrorCodes.GiftReplacementRejected);
            var withdrawn = await w.Participation.WithdrawGiftReplacementAsync(SellerA, request.RequestId,
                pending.ProposalId, 1, default);
            Assert.Null(withdrawn.PendingGiftReplacement);
            Assert.True(withdrawn.CanAccept);
            Assert.True(withdrawn.CanProposeGiftReplacement);
            Assert.Equal("withdrawn", Assert.Single(withdrawn.GiftReplacementHistory!).Status);
            var withdrawnAgain = await w.Participation.WithdrawGiftReplacementAsync(SellerA, request.RequestId,
                pending.ProposalId, 1, default);
            Assert.Equal("withdrawn", Assert.Single(withdrawnAgain.GiftReplacementHistory!).Status);
            await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
                PromotionErrorCodes.GiftReplacementRejected);

            var quote2 = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
                "offer", offerAlt2, null, null, default);
            var pending2 = Assert.IsType<SellerGiftReplacementProposalView>(
                (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote2),
                    default)).PendingGiftReplacement);
            Assert.Equal(2, pending2.ProposalVersion);
            var declined = await w.Participation.RespondAsync(SellerA, request.RequestId, false, default);
            Assert.Equal(CampaignParticipationStatuses.Declined, declined.Status);
            Assert.Null(declined.PendingGiftReplacement);
            Assert.Equal("invalidated", Assert.Single(declined.GiftReplacementHistory!,
                p => p.ProposalId == pending2.ProposalId).Status);
            Assert.DoesNotContain(declined.GiftReplacementHistory!, p => p.Status == "pending");
            await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending2.ProposalId, 2, pending2.TermsFingerprint, default),
                PromotionErrorCodes.GiftReplacementRejected);
            await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, true, default),
                PromotionErrorCodes.ParticipationResponseRejected);
        }

        // Exclusion by the owner invalidates the pending proposal of that seller only.
        {
            var w = CreateWorld();
            await using var _ = w.Db;
            var campaignId = Guid.NewGuid();
            var giftRowId = Guid.NewGuid();
            var offerA = AddOffer(w, SellerA, 200000m);
            var offerAlt = AddOffer(w, SellerA, 260000m);
            var setup = await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
                [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
            giftRowId = await RowForOffer(w, offerA);
            var request = await RequestFor(w, campaignId, SellerA);
            var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
                "offer", offerAlt, null, null, default);
            var pending = Assert.IsType<SellerGiftReplacementProposalView>(
                (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                    default)).PendingGiftReplacement);
            var receipt = await w.Participation.ExcludeAsync(AdminScope(campaignId), setup.RevisionNumber,
                SellerA, default);
            Assert.Equal(CampaignParticipationStatuses.Excluded, receipt.Status);
            var letter = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
            Assert.Equal(CampaignParticipationStatuses.Excluded, letter.Status);
            Assert.Null(letter.PendingGiftReplacement);
            Assert.Equal("invalidated", Assert.Single(letter.GiftReplacementHistory!).Status);
            Assert.False(letter.CanAccept);
            await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
                PromotionErrorCodes.GiftReplacementRejected);
        }

        // Deadline expiry invalidates the pending proposal and blocks every decision and response.
        {
            var w = CreateWorld();
            await using var _ = w.Db;
            var campaignId = Guid.NewGuid();
            var giftRowId = Guid.NewGuid();
            var offerA = AddOffer(w, SellerA, 200000m);
            var offerAlt = AddOffer(w, SellerA, 260000m);
            await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
                [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
            giftRowId = await RowForOffer(w, offerA);
            var request = await RequestFor(w, campaignId, SellerA);
            var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
                "offer", offerAlt, null, null, default);
            var pending = Assert.IsType<SellerGiftReplacementProposalView>(
                (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                    default)).PendingGiftReplacement);
            w.Clock.UtcNow = Deadline;
            var letter = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
            Assert.Equal(CampaignParticipationStatuses.Expired, letter.Status);
            Assert.Null(letter.PendingGiftReplacement);
            Assert.Equal("invalidated", Assert.Single(letter.GiftReplacementHistory!).Status);
            Assert.False(letter.CanProposeGiftReplacement);
            Assert.False(letter.CanAccept);
            await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
                PromotionErrorCodes.GiftReplacementRejected);
            await ExpectCode(() => w.Participation.RejectGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
                PromotionErrorCodes.GiftReplacementRejected);
            await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId,
                giftRowId, "offer", offerAlt, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
            await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, true, default),
                PromotionErrorCodes.ParticipationResponseRejected);
            await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, false, default),
                PromotionErrorCodes.ParticipationResponseRejected);
        }

        // A superseding contract draft invalidates pending proposals; the historical letter stays readable.
        {
            var w = CreateWorld();
            await using var _ = w.Db;
            var campaignId = Guid.NewGuid();
            var giftRowId = Guid.NewGuid();
            var benefitId = Guid.NewGuid();
            var offerA = AddOffer(w, SellerA, 200000m);
            var offerAlt = AddOffer(w, SellerA, 260000m);
            var setup = await SetupAsync(w, campaignId, [GiftBenefit(benefitId, giftRowId, offerA, 1m)],
                [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
            giftRowId = await RowForOffer(w, offerA);
            var request = await RequestFor(w, campaignId, SellerA);
            var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
                "offer", offerAlt, null, null, default);
            var pending = Assert.IsType<SellerGiftReplacementProposalView>(
                (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                    default)).PendingGiftReplacement);
            var nextDraft = await w.Contracts.SaveDraftAsync(AdminScope(campaignId), setup.CampaignRevision,
                "Gifts", EffectiveFrom, EffectiveTo, "IR",
                PlatformDocument(GiftBenefit(benefitId, giftRowId, offerA, 1m), SellerPlan()), default,
                new CampaignContractProfile(null, null, false, true));
            Assert.Equal(2, nextDraft.RevisionNumber);
            var letter = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
            Assert.Equal(CampaignParticipationStatuses.Superseded, letter.Status);
            Assert.True(letter.TermsStale);
            Assert.NotNull(letter.Terms);
            Assert.Equal(setup.RevisionNumber, letter.Terms!.RevisionNumber);
            Assert.Null(letter.PendingGiftReplacement);
            Assert.Equal("invalidated", Assert.Single(letter.GiftReplacementHistory!).Status);
            Assert.False(letter.CanRespond);
            Assert.False(letter.CanAccept);
            Assert.False(letter.CanProposeGiftReplacement);
            await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
                PromotionErrorCodes.GiftReplacementRejected);
            Assert.Empty(await w.Db.Set<CampaignGiftReplacementAgreement>().AsNoTracking().ToArrayAsync());
        }
    }

    [Fact]
    public async Task Replacement_rechecks_stock_on_submission_and_approval_without_reserving()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var original = AddOffer(w, SellerA, 100000m);
        var alternate = AddOffer(w, SellerA, 120000m);
        await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), original, 2m)],
            [SellerPlan()], allowReplacement: true, [original], [SellerA]);
        var request = await RequestFor(w, campaignId, SellerA);
        var row = await RowForOffer(w, original);
        var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, row,
            "offer", alternate, null, null, default);
        var shortStock = new OfferGiftAvailabilityFact(alternate, true, true, true, 1m);
        w.Facts.GiftAvailability[alternate] = shortStock;
        await ExpectCode(() => w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(quote), default), PromotionErrorCodes.GiftReplacementRejected);
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementProposal>().AsNoTracking().ToArrayAsync());

        w.Facts.GiftAvailability[alternate] = new OfferGiftAvailabilityFact(alternate, true, true, true, 2m);
        var pending = Assert.IsType<SellerGiftReplacementProposalView>(
            (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
                Submission(quote), default)).PendingGiftReplacement);
        w.Facts.GiftAvailability[alternate] = shortStock;
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, pending.ProposalVersion, pending.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementRejected);
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementAgreement>().AsNoTracking().ToArrayAsync());
        Assert.Equal(CampaignParticipationStatuses.Pending, (await RequestFor(w, campaignId, SellerA)).Status);
        Assert.Equal("pending", (await w.Participation.GetLetterAsync(SellerA, request.RequestId, default))
            .PendingGiftReplacement!.Status);
    }

    [Fact]
    public async Task Replacement_cannot_duplicate_another_offer_in_the_same_tier()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var first = AddOffer(w, SellerA, 100000m);
        var second = AddOffer(w, SellerA, 120000m);
        var benefit = TieredGiftBenefit(Guid.NewGuid(), [Tier(Guid.NewGuid(), 1m, 2m,
            [new GiftRowInput(Guid.NewGuid(), "offer", first, null, null, 1m),
             new GiftRowInput(Guid.NewGuid(), "offer", second, null, null, 1m)])]);
        await SetupAsync(w, campaignId, [benefit], [SellerPlan()], allowReplacement: true, [first], [SellerA]);
        var request = await RequestFor(w, campaignId, SellerA);
        var row = await w.Db.Set<CampaignBenefitTierGift>().AsNoTracking().SingleAsync(x => x.OfferId == first);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId,
            row.TierGiftId, "offer", second, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
    }

    [Fact]
    public async Task Bundle_only_benefit_cannot_be_replaced_by_a_plain_offer()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var bundle = Guid.NewGuid();
        var original = AddOffer(w, SellerA, 100000m);
        var component = AddOffer(w, SellerA, 50000m);
        var alternate = AddOffer(w, SellerA, 120000m);
        SeedBundle(w, bundle, 1, SellerA, [(original, 1m), (component, 1m)]);
        var benefit = GiftBenefit(Guid.NewGuid(), Guid.NewGuid(), original, 1m) with
        {
            Family = "gift_bundle",
            GiftItems = [new GiftRowInput(Guid.NewGuid(), "bundle", original, bundle, 1, 1m)],
        };
        await SetupAsync(w, campaignId, [benefit], [SellerPlan()], allowReplacement: true, [original], [SellerA]);
        var request = await RequestFor(w, campaignId, SellerA);
        var row = await RowForOffer(w, original);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId,
            row, "offer", alternate, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
    }

    [Fact]
    public async Task Changed_price_requires_fresh_quote_and_agreement_before_approval()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var giftRowId = Guid.NewGuid();
        var offerA = AddOffer(w, SellerA, 200000m);
        var offerAlt = AddOffer(w, SellerA, 300000m);
        await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
            [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
        giftRowId = await RowForOffer(w, offerA);
        var request = await RequestFor(w, campaignId, SellerA);
        var quoted = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", offerAlt, null, null, default);
        var pending = Assert.IsType<SellerGiftReplacementProposalView>(
            (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quoted),
                default)).PendingGiftReplacement);

        // Reference price changes after submission: approval must revalidate and refuse stale terms.
        w.Facts.Prices[offerAlt] = new PriceQuote(Guid.NewGuid(), offerAlt, "IR", SalesChannel.Marketplace,
            310000m, "IRR", true, true);
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementRejected);
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementAgreement>().AsNoTracking().ToArrayAsync());
        Assert.Equal(CampaignParticipationStatuses.Pending, (await RequestFor(w, campaignId, SellerA)).Status);
        var stillPending = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
        Assert.Equal("pending", stillPending.PendingGiftReplacement!.Status);
        Assert.Null(stillPending.EffectiveGiftReplacement);

        var withdrawn = await w.Participation.WithdrawGiftReplacementAsync(SellerA, request.RequestId,
            pending.ProposalId, 1, default);
        Assert.Null(withdrawn.PendingGiftReplacement);
        var requoted = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", offerAlt, null, null, default);
        Assert.Equal(quoted.OriginalTermsFingerprint, requoted.OriginalTermsFingerprint);
        Assert.NotEqual(quoted.ProposedTermsFingerprint, requoted.ProposedTermsFingerprint);
        Assert.NotEqual(quoted.TermsFingerprint, requoted.TermsFingerprint);
        Assert.Equal(310000, requoted.Proposed.TotalMinor);
        Assert.Equal(310000, requoted.Proposed.Shares.Single().ShareAmountMinor);
        await ExpectCode(() => w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId,
            Submission(quoted), default), PromotionErrorCodes.GiftReplacementRejected);

        var fresh = Assert.IsType<SellerGiftReplacementProposalView>(
            (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(requoted),
                default)).PendingGiftReplacement);
        Assert.Equal(2, fresh.ProposalVersion);
        Assert.Equal(310000, fresh.ProposedTotalMinor);
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, fresh.ProposalId, 2, pending.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementRejected);
        var approved = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, fresh.ProposalId, 2, fresh.TermsFingerprint, default);
        Assert.Equal("approved", approved.ProposalStatus);
        Assert.Equal(310000, approved.Agreement!.Proposed!.TotalMinor);
        Assert.Equal("310000", Assert.Single(approved.Agreement.Proposed.Shares).ShareAmountMinor.ToString());
    }

    [Fact]
    public async Task Tier_and_choice_replacements_keep_rules_and_unaffected_rows()
    {
        {
            var w = CreateWorld();
            await using var _ = w.Db;
            var campaignId = Guid.NewGuid();
            var benefitId = Guid.NewGuid();
            var tierId = Guid.NewGuid();
            var tierGiftRow = Guid.NewGuid();
            var offerA = AddOffer(w, SellerA, 100000m);
            var offerAlt = AddOffer(w, SellerA, 150000m);
            await SetupAsync(w, campaignId, [TieredGiftBenefit(benefitId, [Tier(tierId, 1m, 2m,
                    [new GiftRowInput(tierGiftRow, "offer", offerA, null, null, 1m)])])],
                [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
            var request = await RequestFor(w, campaignId, SellerA);
            var letter = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
            var replaceable = Assert.Single(letter.ReplaceableGiftRows!);
            tierGiftRow = replaceable.GiftRowId;
            benefitId = replaceable.BenefitId;
            tierId = replaceable.TierId!.Value;
            Assert.Equal(1m, replaceable.Quantity);

            var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId,
                tierGiftRow, "offer", offerAlt, null, null, default);
            Assert.Equal(tierId, quote.Original.TierId);
            Assert.Equal(tierId, quote.Proposed.TierId);
            Assert.Equal(quote.Original.BenefitId, quote.Proposed.BenefitId);
            Assert.Equal(1m, quote.Proposed.Quantity);
            Assert.Equal(quote.Original.PlanId, quote.Proposed.PlanId);
            Assert.Equal("supplier", quote.Proposed.Authority);
            Assert.Equal(100000, quote.Original.TotalMinor);
            Assert.Equal(150000, quote.Proposed.TotalMinor);
            var pending = Assert.IsType<SellerGiftReplacementProposalView>(
                (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                    default)).PendingGiftReplacement);
            Assert.Equal(tierId, pending.TierId);
            var approved = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default);
            Assert.Equal(tierId, approved.Agreement!.TierId);
            Assert.Equal(tierGiftRow, approved.Agreement.GiftRowId);
            var after = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
            Assert.Equal(tierId, after.EffectiveGiftReplacement!.TierId);
            Assert.Equal(1m, after.Terms!.Document.Benefits.Single(b => b.BenefitId == benefitId)
                .Tiers.Single(t => t.TierId == tierId).Gifts.Single().Quantity);
            var snapshot = await w.Contracts.GetAsync(AdminScope(campaignId), default);
            var effective = Assert.Single(snapshot.GiftCommitments!);
            Assert.Equal(tierGiftRow, effective.TierGiftId);
            Assert.Null(effective.GiftItemId);
            Assert.Equal("150000", effective.TotalMinor);
        }

        {
            var w = CreateWorld();
            await using var _ = w.Db;
            var campaignId = Guid.NewGuid();
            var benefitId = Guid.NewGuid();
            var rowOne = Guid.NewGuid();
            var rowTwo = Guid.NewGuid();
            var offerA = AddOffer(w, SellerA, 100000m);
            var offerOther = AddOffer(w, SellerA, 120000m);
            var offerAlt = AddOffer(w, SellerA, 180000m);
            var benefit = GiftBenefit(benefitId, rowOne, offerA, 1m) with
            {
                Family = "gift_choice", ChooseCount = 1,
                GiftItems = [new GiftRowInput(rowOne, "offer", offerA, null, null, 1m),
                    new GiftRowInput(rowTwo, "offer", offerOther, null, null, 1m)],
            };
            await SetupAsync(w, campaignId, [benefit], [SellerPlan()], allowReplacement: true,
                [offerA, offerOther], [SellerA]);
            rowOne = await RowForOffer(w, offerA);
            rowTwo = await RowForOffer(w, offerOther);
            var request = await RequestFor(w, campaignId, SellerA);
            var letter = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
            Assert.Equal(2, letter.ReplaceableGiftRows!.Count);
            benefitId = Assert.Single(letter.ReplaceableGiftRows, r => r.GiftRowId == rowOne).BenefitId;
            await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId,
                rowOne, "offer", offerOther, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
            // The other choice is in stock but cannot stand in for the proposed row.
            var available = w.Facts.GiftAvailability[offerAlt];
            w.Facts.GiftAvailability.Remove(offerAlt);
            await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId,
                rowOne, "offer", offerAlt, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
            w.Facts.GiftAvailability[offerAlt] = available;
            var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, rowOne,
                "offer", offerAlt, null, null, default);
            Assert.Equal(benefitId, quote.Proposed.BenefitId);
            Assert.Equal(rowOne, quote.Proposed.GiftRowId);
            Assert.Equal(1m, quote.Proposed.Quantity);
            Assert.Equal(180000, quote.Proposed.TotalMinor);
            var pending = Assert.IsType<SellerGiftReplacementProposalView>(
                (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                    default)).PendingGiftReplacement);
            var approved = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
                request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default);
            Assert.Equal(rowOne, approved.Agreement!.GiftRowId);
            var after = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
            var choice = after.Terms!.Document.Benefits.Single(b => b.BenefitId == benefitId);
            Assert.Equal("gift_choice", choice.Family);
            Assert.Equal(1, choice.ChooseCount);
            var unaffected = choice.GiftItems.Single(g => g.RowId == rowTwo);
            Assert.Equal(offerOther, unaffected.OfferId);
            var snapshot = await w.Contracts.GetAsync(AdminScope(campaignId), default);
            Assert.Equal(2, snapshot.GiftCommitments!.Count);
            Assert.Contains(snapshot.GiftCommitments, c => c.CommitmentId == approved.Agreement.AgreementId
                && c.GiftItemId == rowOne && c.TotalMinor == "180000");
            Assert.Contains(snapshot.GiftCommitments, c => c.GiftItemId == rowTwo && c.TotalMinor == "120000");
            Assert.DoesNotContain(snapshot.GiftCommitments, c => c.GiftItemId == rowOne
                && c.CommitmentId != approved.Agreement.AgreementId);
        }
    }

    [Fact]
    public async Task Bundle_replacement_uses_versioned_composition_and_seller_owned_offer_only()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var giftRowId = Guid.NewGuid();
        var offerA = AddOffer(w, SellerA, 200000m);
        var offerAlt = AddOffer(w, SellerA, 50000m);
        var componentOne = AddOffer(w, SellerA, 30000m);
        var componentTwo = AddOffer(w, SellerA, 40000m);
        var foreignOffer = AddOffer(w, SellerB, 90000m);
        var foreignComponent = AddOffer(w, SellerB, 20000m);
        var bundleA = Guid.NewGuid();
        var bundleB = Guid.NewGuid();
        SeedBundle(w, bundleA, 1, SellerA, [(offerAlt, 1m), (componentOne, 1m)]);
        SeedBundle(w, bundleA, 2, SellerA, [(offerAlt, 1m), (componentTwo, 1m)]);
        SeedBundle(w, bundleB, 1, SellerB, [(foreignOffer, 1m), (foreignComponent, 1m)]);
        // Bundle reference offer must appear in the bundle composition.
        var unreferencedAlt = AddOffer(w, SellerA, 70000m);
        await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
            [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
        giftRowId = await RowForOffer(w, offerA);
        var request = await RequestFor(w, campaignId, SellerA);
        var letter = await w.Participation.GetLetterAsync(SellerA, request.RequestId, default);
        Assert.Single(letter.ReplaceableGiftRows!);

        var key = new BundleRevisionKey(bundleA, 1);
        var capacity = w.Facts.BundleAvailability[key];
        w.Facts.BundleAvailability[key] = capacity with { MaximumCompleteBundleUnits = 0m };
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "bundle", offerAlt, bundleA, 1, default), PromotionErrorCodes.GiftReplacementRejected);
        w.Facts.BundleAvailability[key] = capacity;
        var stock = w.Facts.GiftAvailability[componentOne];
        w.Facts.GiftAvailability.Remove(componentOne);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "bundle", offerAlt, bundleA, 1, default), PromotionErrorCodes.GiftReplacementRejected);
        w.Facts.GiftAvailability[componentOne] = stock;

        var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "bundle", offerAlt, bundleA, 1, default);
        Assert.Equal("offer", quote.Original.RowKind);
        Assert.Equal("bundle", quote.Proposed.RowKind);
        Assert.Equal(offerAlt, quote.Proposed.ReferenceOfferId);
        Assert.Equal(bundleA, quote.Proposed.BundleId);
        Assert.Equal(1, quote.Proposed.BundleRevision);
        Assert.Equal(1m, quote.Proposed.Quantity);
        Assert.Equal(50000, quote.Proposed.UnitPriceMinor);
        Assert.Equal(50000, quote.Proposed.TotalMinor);
        Assert.Equal(quote.Original.PlanId, quote.Proposed.PlanId);
        Assert.Equal("supplier", quote.Proposed.Authority);

        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "bundle", offerAlt, bundleA, 3, default), PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "bundle", foreignOffer, bundleB, 1, default), PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "bundle", unreferencedAlt, bundleA, 1, default), PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", foreignOffer, null, null, default), PromotionErrorCodes.GiftReplacementRejected);
        await ExpectCode(() => w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "bundle", offerAlt, null, 1, default), PromotionErrorCodes.CampaignValidation);

        var pending = Assert.IsType<SellerGiftReplacementProposalView>(
            (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                default)).PendingGiftReplacement);
        var approved = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default);
        Assert.Equal("bundle", approved.Agreement!.Proposed!.RowKind);
        Assert.Equal(bundleA, approved.Agreement.Proposed.BundleId);
        Assert.Equal(1, approved.Agreement.Proposed.BundleRevision);
        var snapshot = await w.Contracts.GetAsync(AdminScope(campaignId), default);
        var effective = Assert.Single(snapshot.GiftCommitments!);
        Assert.Equal("bundle", effective.RowKind);
        Assert.Equal(bundleA, effective.BundleId);
        Assert.Equal(1, effective.BundleRevision);
        Assert.Equal(offerAlt, effective.ReferenceOfferId);
        Assert.Equal("50000", effective.TotalMinor);
    }

    [Fact]
    public async Task Approval_wins_against_competing_acceptance_and_stale_responses_are_rejected()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var giftRowId = Guid.NewGuid();
        var offerA = AddOffer(w, SellerA, 200000m);
        var offerAlt = AddOffer(w, SellerA, 240000m);
        await SetupAsync(w, campaignId, [GiftBenefit(Guid.NewGuid(), giftRowId, offerA, 1m)],
            [SellerPlan()], allowReplacement: true, [offerA], [SellerA]);
        giftRowId = await RowForOffer(w, offerA);
        var request = await RequestFor(w, campaignId, SellerA);
        var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, request.RequestId, giftRowId,
            "offer", offerAlt, null, null, default);
        var pending = Assert.IsType<SellerGiftReplacementProposalView>(
            (await w.Participation.SubmitGiftReplacementAsync(SellerA, request.RequestId, Submission(quote),
                default)).PendingGiftReplacement);

        // While the proposal is pending the original letter cannot be accepted by the seller...
        await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, true, default),
            PromotionErrorCodes.GiftReplacementRejected);
        // ...and only the exact pending proposal version can be approved.
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, pending.ProposalVersion + 1, pending.TermsFingerprint,
            default), PromotionErrorCodes.GiftReplacementRejected);
        var approved = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, pending.ProposalVersion, pending.TermsFingerprint,
            default);
        Assert.Equal(CampaignParticipationStatuses.Accepted, approved.RequestStatus);
        Assert.Equal("approved", approved.ProposalStatus);
        // The losing acceptance and any stale decision now fail without side effects.
        await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, true, default),
            PromotionErrorCodes.ParticipationResponseRejected);
        await ExpectCode(() => w.Participation.RespondAsync(SellerA, request.RequestId, false, default),
            PromotionErrorCodes.ParticipationResponseRejected);
        await ExpectCode(() => w.Participation.RejectGiftReplacementAsync(AdminEditScope(campaignId),
            request.RequestId, pending.ProposalId, pending.ProposalVersion, pending.TermsFingerprint,
            default), PromotionErrorCodes.GiftReplacementRejected);
        Assert.Single(await w.Db.Set<CampaignGiftReplacementAgreement>().AsNoTracking().ToArrayAsync());

        // An ordinary acceptance without a pending proposal stays unchanged for another campaign.
        var secondCampaignId = Guid.NewGuid();
        var secondGiftRow = Guid.NewGuid();
        var secondOfferA = AddOffer(w, SellerA, 200000m);
        var secondOfferAlt = AddOffer(w, SellerA, 240000m);
        await SetupAsync(w, secondCampaignId, [GiftBenefit(Guid.NewGuid(), secondGiftRow, secondOfferA, 1m)],
            [SellerPlan()], allowReplacement: true, [secondOfferA], [SellerA]);
        secondGiftRow = await RowForOffer(w, secondOfferA);
        var secondRequest = await RequestFor(w, secondCampaignId, SellerA);
        var secondQuote = await w.Participation.QuoteGiftReplacementAsync(SellerA, secondRequest.RequestId,
            secondGiftRow, "offer", secondOfferAlt, null, null, default);
        var secondPending = Assert.IsType<SellerGiftReplacementProposalView>(
            (await w.Participation.SubmitGiftReplacementAsync(SellerA, secondRequest.RequestId,
                Submission(secondQuote), default)).PendingGiftReplacement);
        var secondDeclined = await w.Participation.RespondAsync(SellerA, secondRequest.RequestId, false, default);
        Assert.Equal(CampaignParticipationStatuses.Declined, secondDeclined.Status);
        await ExpectCode(() => w.Participation.ApproveGiftReplacementAsync(AdminEditScope(secondCampaignId),
            secondRequest.RequestId, secondPending.ProposalId, 1, secondPending.TermsFingerprint, default),
            PromotionErrorCodes.GiftReplacementRejected);
        Assert.Empty(await w.Db.Set<CampaignGiftReplacementAgreement>().Where(
            x => x.CampaignId == secondCampaignId).AsNoTracking().ToArrayAsync());
    }

    [Fact]
    public async Task Two_seller_workflow_rereads_final_amounts_and_leaves_second_seller_unchanged()
    {
        var w = CreateWorld();
        await using var _ = w.Db;
        var campaignId = Guid.NewGuid();
        var benefitId = Guid.NewGuid();
        var rowA = Guid.NewGuid();
        var rowB = Guid.NewGuid();
        var offerA = AddOffer(w, SellerA, 200000m);
        var offerAAlt = AddOffer(w, SellerA, 300000m);
        var offerB = AddOffer(w, SellerB, 150000m);
        var scopeOffer = AddOffer(w, SellerC, 50000m);
        var benefit = GiftBenefit(benefitId, rowA, offerA, 1m) with
        {
            GiftItems = [new GiftRowInput(rowA, "offer", offerA, null, null, 1m),
                new GiftRowInput(rowB, "offer", offerB, null, null, 1m)],
        };
        await SetupAsync(w, campaignId, [benefit], [SharedSellerPlan(6000)], allowReplacement: true,
            [scopeOffer], [SellerC]);
        rowA = await RowForOffer(w, offerA);
        rowB = await RowForOffer(w, offerB);

        var requestA = await RequestFor(w, campaignId, SellerA);
        var requestB = await RequestFor(w, campaignId, SellerB);
        Assert.Equal(CampaignParticipationStatuses.Pending, (await RequestFor(w, campaignId, SellerC)).Status);
        var letterA = await w.Participation.GetLetterAsync(SellerA, requestA.RequestId, default);
        var letterB = await w.Participation.GetLetterAsync(SellerB, requestB.RequestId, default);
        Assert.Contains(PromotionParticipationRoles.GiftSupplier, letterA.Roles);
        Assert.Equal(rowA, Assert.Single(letterA.ReplaceableGiftRows!).GiftRowId);
        Assert.Equal(rowB, Assert.Single(letterB.ReplaceableGiftRows!).GiftRowId);
        var baseline = await w.Contracts.GetAsync(AdminScope(campaignId), default);
        Assert.Equal(2, baseline.GiftCommitments!.Count);
        var baselineA = baseline.GiftCommitments.Single(c => c.GiftItemId == rowA);
        var baselineB = baseline.GiftCommitments.Single(c => c.GiftItemId == rowB);
        Assert.Equal(("200000", "80000", "120000"),
            (baselineA.TotalMinor,
                baselineA.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor,
                baselineA.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor));
        Assert.Equal(("150000", "60000", "90000"),
            (baselineB.TotalMinor,
                baselineB.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor,
                baselineB.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor));

        var quote = await w.Participation.QuoteGiftReplacementAsync(SellerA, requestA.RequestId, rowA,
            "offer", offerAAlt, null, null, default);
        Assert.Equal(300000, quote.Proposed.TotalMinor);
        var pending = Assert.IsType<SellerGiftReplacementProposalView>(
            (await w.Participation.SubmitGiftReplacementAsync(SellerA, requestA.RequestId, Submission(quote),
                default)).PendingGiftReplacement);
        Assert.Equal(1, pending.ProposalVersion);

        // The second seller is not blocked or changed by the first seller's pending proposal.
        var letterBDuring = await w.Participation.GetLetterAsync(SellerB, requestB.RequestId, default);
        Assert.True(letterBDuring.CanAccept);
        Assert.Null(letterBDuring.PendingGiftReplacement);
        Assert.Null(letterBDuring.EffectiveGiftReplacement);

        var approved = await w.Participation.ApproveGiftReplacementAsync(AdminEditScope(campaignId),
            requestA.RequestId, pending.ProposalId, 1, pending.TermsFingerprint, default);
        var agreementId = approved.Agreement!.AgreementId;
        w.Db.ChangeTracker.Clear();

        // Independent reread through fresh DbContexts (same relational store) of every effective read.
        await using var fresh = OpenFresh(w);
        var snapshot = await fresh.Contracts.GetAsync(AdminScope(campaignId), default);
        Assert.True(snapshot.AllowSellerGiftReplacement);
        Assert.Equal(2, snapshot.GiftCommitments!.Count);
        var replaced = snapshot.GiftCommitments.Single(c => c.CommitmentId == agreementId);
        Assert.Equal(rowA, replaced.GiftItemId);
        Assert.Equal(SellerA, replaced.SupplierPartyId);
        Assert.Equal(offerAAlt, replaced.ReferenceOfferId);
        Assert.Equal("300000", replaced.TotalMinor);
        Assert.Equal("120000", replaced.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor);
        Assert.Equal("180000", replaced.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor);
        Assert.Equal(4000, replaced.Shares.Single(s => s.PartyType == "platform").ShareBps);
        Assert.Equal(6000, replaced.Shares.Single(s => s.PartyType == "seller").ShareBps);
        Assert.DoesNotContain(snapshot.GiftCommitments, c => c.GiftItemId == rowA
            && c.CommitmentId != agreementId);
        var unchangedB = snapshot.GiftCommitments.Single(c => c.GiftItemId == rowB);
        Assert.Equal(baselineB.CommitmentId, unchangedB.CommitmentId);
        Assert.Equal("150000", unchangedB.TotalMinor);
        Assert.Equal("60000", unchangedB.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor);
        Assert.Equal("90000", unchangedB.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor);
        Assert.Equal(SellerB, unchangedB.SupplierPartyId);
        Assert.Equal(offerB, unchangedB.ReferenceOfferId);

        var freshLetterA = await fresh.Participation.GetLetterAsync(SellerA, requestA.RequestId, default);
        Assert.Equal(CampaignParticipationStatuses.Accepted, freshLetterA.Status);
        var effectiveA = freshLetterA.EffectiveGiftReplacement!;
        Assert.Equal(agreementId, effectiveA.AgreementId);
        Assert.Equal(200000, effectiveA.Original!.TotalMinor);
        Assert.Equal(80000, effectiveA.Original.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor);
        Assert.Equal(120000, effectiveA.Original.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor);
        Assert.Equal(300000, effectiveA.Proposed!.TotalMinor);
        Assert.Equal(120000, effectiveA.Proposed.Shares.Single(s => s.PartyType == "platform").ShareAmountMinor);
        Assert.Equal(180000, effectiveA.Proposed.Shares.Single(s => s.PartyType == "seller").ShareAmountMinor);
        Assert.Null(freshLetterA.PendingGiftReplacement);
        Assert.Equal("approved", Assert.Single(freshLetterA.GiftReplacementHistory!).Status);
        Assert.Equal(Admin, effectiveA.ApprovedByActorId);
        Assert.Equal(Now, effectiveA.ApprovedAt);

        var freshLetterB = await fresh.Participation.GetLetterAsync(SellerB, requestB.RequestId, default);
        Assert.Equal(CampaignParticipationStatuses.Pending, freshLetterB.Status);
        Assert.True(freshLetterB.CanAccept);
        Assert.True(freshLetterB.CanProposeGiftReplacement);
        Assert.Null(freshLetterB.PendingGiftReplacement);
        Assert.Null(freshLetterB.EffectiveGiftReplacement);
        Assert.Empty(freshLetterB.GiftReplacementHistory!);
        Assert.Equal(rowB, Assert.Single(freshLetterB.ReplaceableGiftRows!).GiftRowId);
        Assert.Equal(offerB, freshLetterB.ReplaceableGiftRows![0].ReferenceOfferId);

        var roster = await fresh.Participation.GetRosterAsync(AdminScope(campaignId), 1, 1, null, default);
        Assert.Equal(3, roster.TotalCount);
        var rowViewA = roster.Rows.Single(r => r.SellerPartyId == SellerA);
        Assert.Equal(CampaignParticipationStatuses.Accepted, rowViewA.Status);
        Assert.True(rowViewA.AllowSellerGiftReplacement);
        Assert.Equal(agreementId, rowViewA.EffectiveGiftReplacement!.AgreementId);
        Assert.Null(rowViewA.PendingGiftReplacement);
        Assert.Equal("approved", Assert.Single(rowViewA.GiftReplacementHistory!).Status);
        Assert.Equal(requestA.RequestId, rowViewA.RequestId);
        var rowViewB = roster.Rows.Single(r => r.SellerPartyId == SellerB);
        Assert.Equal(CampaignParticipationStatuses.Pending, rowViewB.Status);
        Assert.True(rowViewB.CanExclude);
        Assert.Null(rowViewB.EffectiveGiftReplacement);
        Assert.Null(rowViewB.PendingGiftReplacement);
        Assert.Empty(rowViewB.GiftReplacementHistory!);

        var summary = await fresh.Participation.GetSummaryAsync(AdminScope(campaignId), default);
        Assert.Equal(3, summary.TotalRecipients);
        Assert.Equal(1, summary.Accepted);
        Assert.Equal(2, summary.Pending);
        Assert.Equal(0, summary.PendingGiftReplacements);
        Assert.Equal(1, summary.ApprovedGiftReplacements);

        // The unchanged second seller can still accept its original terms after reload.
        var acceptedB = await fresh.Participation.RespondAsync(SellerB, requestB.RequestId, true, default);
        Assert.Equal(CampaignParticipationStatuses.Accepted, acceptedB.Status);
        Assert.Null(acceptedB.EffectiveGiftReplacement);
        var summaryAfter = await fresh.Participation.GetSummaryAsync(AdminScope(campaignId), default);
        Assert.Equal(2, summaryAfter.Accepted);
        Assert.Equal(1, summaryAfter.Pending);
        Assert.Equal(1, summaryAfter.ApprovedGiftReplacements);
    }

    private sealed record World(DbContextOptions<PromotionDbContext> Options, PromotionDbContext Db, Facts Facts,
        ScopeResolver Resolver, MutableClock Clock, CampaignContractStore Contracts,
        CampaignParticipationStore Participation);

    private sealed record Confirmed(Guid CampaignId, Guid RevisionId, long RevisionNumber,
        string TermsFingerprint, long CampaignRevision);

    private sealed class Fresh(DbContext Db, CampaignContractStore contracts,
        CampaignParticipationStore participation) : IAsyncDisposable
    {
        public CampaignContractStore Contracts { get; } = contracts;
        public CampaignParticipationStore Participation { get; } = participation;
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private static World CreateWorld()
    {
        var options = Db();
        var db = new PromotionDbContext(options);
        var facts = new Facts();
        var resolver = new ScopeResolver();
        var clock = new MutableClock();
        var contracts = NewContracts(db, facts, resolver, clock);
        var participation = new CampaignParticipationStore(db, clock, new SeqIds(), new AllowGuard(),
            resolver, contracts);
        return new World(options, db, facts, resolver, clock, contracts, participation);
    }

    private static Fresh OpenFresh(World w)
    {
        var db = new PromotionDbContext(w.Options);
        var contracts = NewContracts(db, w.Facts, w.Resolver, w.Clock);
        var participation = new CampaignParticipationStore(db, w.Clock, new SeqIds(), new AllowGuard(),
            w.Resolver, contracts);
        return new Fresh(db, contracts, participation);
    }

    private static CampaignContractStore NewContracts(PromotionDbContext db, Facts facts, ScopeResolver resolver,
        IClock clock) =>
        new(db, clock, new SeqIds(), new AllowGuard(), facts, facts, facts, facts, facts, resolver,
            new LanguageRegistry(), giftQuantityPolicies: facts, currencyReferences: facts);

    private static PromotionCampaignScope AdminScope(Guid campaignId) => new(campaignId, null);

    private static CampaignCustomerEditScope AdminEditScope(Guid campaignId, Guid? ownerSellerId = null,
        Guid? actor = null) =>
        new(new PromotionCampaignScope(campaignId, null, ownerSellerId), actor ?? Admin);

    private static Guid AddOffer(World w, Guid sellerId, decimal amount)
    {
        var offerId = Guid.NewGuid();
        w.Facts.Offers[offerId] = new OfferReference(offerId, Guid.NewGuid(), sellerId,
            SalesChannel.Marketplace, OfferStatus.Active, "SKU-" + offerId.ToString("N")[..6]);
        w.Facts.GiftFacts[offerId] = new OfferGiftEligibilityFact(offerId, true, false, true, true);
        w.Facts.GiftAvailability[offerId] = new OfferGiftAvailabilityFact(offerId, true, true, true, 50m);
        w.Facts.Prices[offerId] = new PriceQuote(Guid.NewGuid(), offerId, "IR", SalesChannel.Marketplace,
            amount, "IRR", true, true);
        return offerId;
    }

    private static void SeedBundle(World w, Guid bundleId, long revision, Guid sellerId,
        IReadOnlyList<(Guid OfferId, decimal Quantity)> components)
    {
        var key = new BundleRevisionKey(bundleId, revision);
        w.Facts.Bundles[key] = new BundleDefinitionReference(bundleId, revision,
            BundleCompositionMode.FixedAllOf, sellerId, "IRR", new string('a', 64),
            components.Select(c => new BundleComponent(c.OfferId, c.Quantity, sellerId)).ToArray(), true);
        w.Facts.BundleAvailability[key] = new BundleAvailabilityFact(bundleId, revision, true, true,
            components.Count, components.Select(c => new BundleAvailabilityComponent(c.OfferId, c.Quantity,
                c.Quantity * 4m, true)).ToArray());
    }

    private static async Task<Confirmed> SetupAsync(World w, Guid campaignId, IReadOnlyList<BenefitInput> benefits,
        IReadOnlyList<FundingPlanInput> plans, bool allowReplacement, IReadOnlyList<Guid> scopeOffers,
        IReadOnlyList<Guid> sellers)
    {
        await SeedPlatformCampaign(w.Db, campaignId, scopeOffers);
        w.Resolver.Sellers = sellers.ToList();
        var document = PlatformDocument(benefits, plans);
        var profile = new CampaignContractProfile(null, null, false, allowReplacement);
        var draft = await w.Contracts.SaveDraftAsync(AdminScope(campaignId), 1, "Gifts", EffectiveFrom,
            EffectiveTo, "IR", document, default, profile);
        var confirmed = await w.Contracts.TransitionAsync(AdminScope(campaignId), draft.CampaignRevision,
            draft.RevisionId!.Value, "confirmed", null, null, default);
        return new Confirmed(campaignId, confirmed.Snapshot.RevisionId!.Value,
            confirmed.Snapshot.RevisionNumber, confirmed.Snapshot.TermsFingerprint!,
            confirmed.Snapshot.CampaignRevision);
    }

    private static async Task<CampaignParticipationRequest> RequestFor(World w, Guid campaignId, Guid sellerId) =>
        await w.Db.CampaignParticipationRequests.AsNoTracking()
            .SingleAsync(x => x.CampaignId == campaignId && x.SellerPartyId == sellerId);

    private static async Task<Guid> RowForOffer(World w, Guid offerId) =>
        (await w.Db.Set<CampaignBenefitGiftItem>().AsNoTracking()
            .SingleAsync(x => x.OfferId == offerId)).GiftItemId;

    private static string[] RoleList(string csv) =>
        string.IsNullOrWhiteSpace(csv) ? [] : csv.Split(',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static GiftReplacementSubmission Submission(Guid requestId, Guid revisionId,
        CampaignGiftReplacementQuote quote) =>
        new(quote.Original.GiftRowId, quote.Proposed.RowKind, quote.Proposed.ReferenceOfferId,
            quote.Proposed.BundleId, quote.Proposed.BundleRevision, quote.OriginalTermsFingerprint,
            quote.ProposedTermsFingerprint, GiftReplacementTerms.CombineFingerprint(requestId, revisionId,
                quote.SellerPartyId, quote.OriginalTermsFingerprint, quote.ProposedTermsFingerprint));

    private static async Task ExpectCode(Func<Task> action, string code)
    {
        var exception = await Assert.ThrowsAsync<ContractOperationException>(action);
        Assert.Equal(code, exception.Code);
    }

    private static async Task SeedPlatformCampaign(PromotionDbContext db, Guid campaignId,
        IReadOnlyList<Guid> offerIds)
    {
        var campaign = CommercialCampaign.CreateDraft(campaignId, null, "Consent", EffectiveFrom, EffectiveTo,
            Now, "IR");
        db.Add(campaign);
        var rule = campaign.CreateRuleDraft(Guid.NewGuid(), "Rule", Now);
        db.Add(rule);
        var versionId = Guid.NewGuid();
        db.Add(PromotionVersion.CreateDraft(versionId, rule.PromotionId, 1, Now));
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, null, 0, "all", Now);
        db.Add(root);
        var node = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), versionId, root, 0, "offer_id",
            "in", false, Now);
        node.ApplyMembershipDelta(offerIds.Count, 0);
        db.Add(node);
        var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, Now);
        db.Add(set);
        db.AddRange(offerIds.Select(offerId => PromotionConditionMember.Create(set, offerId)));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static CampaignContractDocument PlatformDocument(BenefitInput benefit, FundingPlanInput plan) =>
        PlatformDocument([benefit], [plan]);

    private static CampaignContractDocument PlatformDocument(IReadOnlyList<BenefitInput> benefits,
        IReadOnlyList<FundingPlanInput> plans) =>
        new("IRR", Deadline, benefits, plans, new LimitsInput("limited", 1_000_000, 100, 2, "campaign",
            500_000, "auto", null, []));

    private static FundingPlanInput SellerPlan() =>
        new(Guid.NewGuid(), "campaign_default", null, "seller",
            [new FundingAllocationInput(Guid.NewGuid(), "seller", null, null)]);

    private static FundingPlanInput SharedSellerPlan(int sellerBps) =>
        new(Guid.NewGuid(), "campaign_default", null, "shared",
        [
            new FundingAllocationInput(Guid.NewGuid(), "platform", null, 10000 - sellerBps),
            new FundingAllocationInput(Guid.NewGuid(), "seller", null, sellerBps),
        ]);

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

    private static GiftReplacementSubmission Submission(SellerGiftReplacementQuoteView quote) =>
        new(quote.GiftRowId, quote.Proposed.RowKind, quote.Proposed.ReferenceOfferId, quote.Proposed.BundleId,
            quote.Proposed.BundleRevision, quote.OriginalTermsFingerprint, quote.ProposedTermsFingerprint,
            quote.TermsFingerprint);

    private static DbContextOptions<PromotionDbContext> Db() =>
        new DbContextOptionsBuilder<PromotionDbContext>()
            .UseInMemoryDatabase("gift-replacement-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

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
        public List<SystemCurrencyView> Currencies { get; } = [new("IRR", "Iranian Rial", "IRR", 0, 0)];

        public Task<EffectiveQuantityPolicy?> GetEffectiveQuantityPolicyForVariantAsync(Guid variantId,
            CancellationToken cancellationToken) =>
            Task.FromResult<EffectiveQuantityPolicy?>(new EffectiveQuantityPolicy(variantId, variantId, "unit",
                "Unit", "unit", 0, 1m, QuantityRoundingMode.Nearest));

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
        public List<Guid> Sellers { get; set; } = [];

        public Task<IReadOnlyList<Guid>> ListAllEligibleSellerIdsAsync(Guid? ownerSellerId, string currency,
            PromotionItemScopeSpec scope, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Guid>>(Sellers.ToArray());

        public Task<IReadOnlyList<Guid>> ListEligibleSellersFromStoredDynamicAsync(Guid? ownerSellerId,
            string currency, PromotionStoredScopeSelector selector, IPromotionStoredScopeProbe probe,
            CancellationToken token) => Task.FromResult<IReadOnlyList<Guid>>(Sellers.ToArray());

        public Task<IReadOnlyList<Guid>?> ReadSellerRelevantScopeMembersAsync(Guid sellerId, string? market,
            string currency, string kind, IReadOnlyList<Guid> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Guid>?>(ids.Take(1).ToArray());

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
