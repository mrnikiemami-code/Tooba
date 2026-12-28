using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tooba.BuildingBlocks;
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
/// Server-owned S11 consent behavior: contract confirmation derives the recipient snapshot and
/// immutable terms from the persisted item scope, letters require the exact current revision,
/// responses fail on stale/foreign/expired state, and exclusion touches one seller only.
/// </summary>
public sealed class CampaignParticipationStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EffectiveFrom = Now.AddDays(10);
    private static readonly DateTimeOffset EffectiveTo = Now.AddDays(20);
    private static readonly DateTimeOffset Deadline = Now.AddDays(2);
    private static readonly Guid SellerA = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995801");
    private static readonly Guid SellerB = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995802");
    private static readonly Guid SellerC = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995803");
    private static readonly Guid Offer = Guid.Parse("01a030d1-40cb-7000-8abe-6d3173995804");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Approved_item_scope_is_independent_of_qualifying_conditions(bool allItems)
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        var product = Guid.NewGuid();
        var qualifier = Guid.NewGuid();
        var campaign = CommercialCampaign.CreateDraft(campaignId, null, "Consent", EffectiveFrom, EffectiveTo, Now, "IR");
        db.Add(campaign);
        var rule = campaign.CreateRuleDraft(Guid.NewGuid(), "Rule", Now);
        db.Add(rule);
        var versionId = Guid.NewGuid();
        db.Add(PromotionVersion.CreateDraft(versionId, rule.PromotionId, 1, Now));
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, null, 0, "all", Now);
        var itemScope = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, root, 0,
            allItems ? "all" : "any", Now);
        var conditions = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, root, 1, "all", Now);
        db.AddRange(root, itemScope, conditions);

        void AddTarget(PromotionConditionNode parent, int order, string fact, Guid member)
        {
            var node = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), versionId, parent, order,
                fact, "in", false, Now);
            node.ApplyMembershipDelta(1, 0);
            var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, Now);
            db.AddRange(node, set, PromotionConditionMember.Create(set, member));
        }

        if (!allItems)
        {
            AddTarget(itemScope, 0, "offer_id", Offer);
            AddTarget(itemScope, 1, "product_id", product);
        }
        AddTarget(conditions, 0, "offer_id", qualifier);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, SellerC);
        var resolver = new ScopeResolver { Sellers = [SellerA] };
        var store = Store(db, facts, resolver);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await store.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1500)), default);
        var confirmed = await store.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value,
            "confirmed", null, null, default);

        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        Assert.Equal(allItems ? "all" : "direct", resolver.LastScope!.Mode);
        if (!allItems)
        {
            Assert.Equal(Offer, Assert.Single(resolver.LastScope.Direct!.OfferIds!));
            Assert.Equal(product, Assert.Single(resolver.LastScope.Direct!.ProductIds!));
        }
        var terms = await store.GetParticipationTermsAsync(campaignId, draft.RevisionNumber, default);
        Assert.NotNull(terms);
        Assert.DoesNotContain(qualifier, terms!.ItemScope.SelectMany(group => group.Ids));
        Assert.Equal(allItems ? 0 : 2, terms.ItemScope.Count);
        Assert.Equal(SellerA, (await db.Set<CampaignParticipationRequest>().AsNoTracking().SingleAsync()).SellerPartyId);
    }

    [Fact]
    public async Task Contract_confirmation_freezes_terms_scope_and_server_resolved_recipients()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await SeedScope(db, campaignId, Offer);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, SellerC);
        var resolver = new ScopeResolver { Sellers = [SellerA, SellerB, SellerA] };
        var store = Store(db, facts, resolver);
        var scope = new PromotionCampaignScope(campaignId, null);

        var draft = await store.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1500)), default);
        var confirmed = await store.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value,
            "confirmed", null, null, default);
        Assert.Equal("confirmed", confirmed.Snapshot.Lifecycle);
        Assert.Equal(1, resolver.Calls);
        Assert.Equal("direct", resolver.LastScope!.Mode);

        var requests = await db.Set<CampaignParticipationRequest>().AsNoTracking()
            .OrderBy(x => x.SellerPartyId).ToArrayAsync();
        Assert.Equal(2, requests.Length);
        Assert.Equal([SellerA, SellerB], requests.Select(x => x.SellerPartyId).OrderBy(x => x).ToArray());
        var frozen = await db.Set<CampaignConsentScopeSnapshot>().AsNoTracking().SingleAsync();
        Assert.Equal(draft.RevisionId!.Value, frozen.RevisionId);
        Assert.Equal(confirmed.Snapshot.TermsFingerprint, frozen.TermsFingerprint);
        var frozenMember = await db.Set<CampaignConsentScopeMember>().AsNoTracking().SingleAsync();
        Assert.Equal(frozen.RevisionId, frozenMember.RevisionId);
        Assert.Equal(Offer, frozenMember.ReferenceId);
        Assert.All(requests, request =>
        {
            Assert.Equal(draft.RevisionNumber, request.CampaignRevision);
            Assert.Equal(Deadline, request.ResponseDeadline);
            Assert.Equal(confirmed.Snapshot.TermsFingerprint, request.TermsFingerprint);
            Assert.Equal(PromotionParticipationRoles.Selling, request.Roles);
            Assert.Equal(CampaignParticipationStatuses.Pending, request.Status);
        });

        var terms = await store.GetParticipationTermsAsync(campaignId, draft.RevisionNumber, default);
        Assert.NotNull(terms);
        Assert.Equal(confirmed.Snapshot.TermsFingerprint, terms!.TermsFingerprint);
        Assert.Equal(Deadline, terms.ParticipationDeadline);
        Assert.Equal(1500, terms.Document.Benefits.Single().PercentageBps);
        Assert.Equal(Offer, Assert.Single(terms.ItemScope).Ids.Single());

        var legacy = new CampaignParticipationStore(db, new FixedClock(), new SeqIds(), new AllowGuard(),
            resolver, store);
        var contained = await Assert.ThrowsAsync<ContractOperationException>(() => legacy.ConfirmAsync(
            new ConfirmPromotionCampaignRequest(scope, 999, Deadline, new PromotionItemScopeSpec("direct",
                new PromotionItemScopeDirect([Offer], null, null, null, null, null), null), "IRR", "fa-IR", "client"),
            default));
        Assert.Equal(PromotionErrorCodes.ParticipationTermsUnavailable, contained.Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Large_direct_scope_batches_preserve_exact_union_or_intersection(bool approvedUnion)
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        Guid Member(int i) => new(i, 0, 0, new byte[8]);
        var first = Enumerable.Range(1, 250).Select(Member).ToArray();
        var second = Enumerable.Range(201, 250).Select(Member).ToArray();
        await SeedScope(db, campaignId, first, second, approvedUnion);
        var resolver = new ScopeResolver { Sellers = [SellerA, SellerA, SellerB] };
        var store = Store(db, new Facts(), resolver);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await store.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        await store.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value, "confirmed", null, null, default);
        var actual = resolver.ReceivedDirectOffers.SelectMany(x => x).ToArray();
        var expected = approvedUnion ? first.Union(second) : first.Intersect(second);
        Assert.Equal(expected.OrderBy(x => x), actual.OrderBy(x => x));
        Assert.All(resolver.ReceivedDirectOffers, batch => Assert.InRange(batch.Length, 1, 200));
        Assert.Equal(approvedUnion ? 3 : 1, resolver.ReceivedDirectOffers.Count);
        Assert.Equal(2, await db.Set<CampaignParticipationRequest>().CountAsync());
    }

    [Fact]
    public async Task Large_dynamic_scope_uses_owning_selection_probe_for_recipients()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        var members = Enumerable.Range(1, 41).Select(i => new Guid(i, 0, 0, new byte[8])).ToArray();
        await SeedScope(db, campaignId, members, fact: "product_id");
        var resolver = new ScopeResolver { Sellers = [SellerA], StoredProbeCandidate = members[0] };
        var store = Store(db, new Facts(), resolver);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await store.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        await store.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value, "confirmed", null, null, default);
        Assert.NotNull(resolver.LastStoredSelector);
        Assert.Equal(0, resolver.Calls);
        Assert.Contains(members[0], Assert.Single(resolver.StoredProbeMatches!.Values));
        Assert.Equal(1, await db.Set<CampaignParticipationRequest>().CountAsync());
    }

    [Fact]
    public async Task Large_letter_uses_selection_identity_and_bounded_pages_with_exact_request_authority()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        var members = Enumerable.Range(1, 41).Select(i => new Guid(i, 0, 0, new byte[8])).ToArray();
        await SeedScope(db, campaignId, members);
        var resolver = new ScopeResolver { Sellers = [SellerA] };
        var contracts = Store(db, new Facts(), resolver);
        var participation = new CampaignParticipationStore(db, new FixedClock(), new SeqIds(), new AllowGuard(),
            resolver, contracts);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await contracts.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1500)), default);
        await contracts.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value, "confirmed", null, null, default);
        var request = await db.Set<CampaignParticipationRequest>().AsNoTracking().SingleAsync();
        var letter = await participation.GetLetterAsync(SellerA, request.RequestId, default);
        Assert.True(letter.CanAccept);
        var terms = Assert.IsType<CampaignParticipationTerms>(letter.Terms);
        var group = Assert.Single(terms.ItemScope);
        Assert.Empty(group.Ids);
        var reference = Assert.Single(group.Selections!);
        Assert.Equal(41, reference.MemberCount);

        Task<SellerParticipationScopePage> Read(Guid seller, Guid revision, string fingerprint, string kind,
            Guid set, long setRevision, int count, int page) => participation.ReadScopePageAsync(seller,
                request.RequestId, revision, fingerprint, kind, set, setRevision, count, page, default);
        var actual = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await Read(SellerA, terms.RevisionId, terms.TermsFingerprint, group.Kind,
                reference.SelectionSetId, reference.SetRevision, 41, page);
            Assert.Equal(page == 3 ? 1 : 20, result.Ids.Count);
            Assert.Equal(result.Ids.Take(1), result.SellerRelevantIds);
            actual.AddRange(result.Ids);
        }
        Assert.Equal(members.OrderBy(x => x), actual.OrderBy(x => x));
        var foreign = await Assert.ThrowsAsync<ContractOperationException>(() => Read(SellerB, terms.RevisionId,
            terms.TermsFingerprint, group.Kind, reference.SelectionSetId, reference.SetRevision, 41, 1));
        Assert.Equal(PromotionErrorCodes.ParticipationRequestMissing, foreign.Code);
        await Assert.ThrowsAsync<ContractOperationException>(() => Read(SellerA, Guid.NewGuid(),
            terms.TermsFingerprint, group.Kind, reference.SelectionSetId, reference.SetRevision, 41, 1));
        await Assert.ThrowsAsync<ContractOperationException>(() => Read(SellerA, terms.RevisionId,
            new string('0', 64), group.Kind, reference.SelectionSetId, reference.SetRevision, 41, 1));
        await Assert.ThrowsAsync<ContractOperationException>(() => Read(SellerA, terms.RevisionId,
            terms.TermsFingerprint, "product_id", reference.SelectionSetId, reference.SetRevision, 41, 1));
        await Assert.ThrowsAsync<ContractOperationException>(() => Read(SellerA, terms.RevisionId,
            terms.TermsFingerprint, group.Kind, Guid.NewGuid(), reference.SetRevision, 41, 1));
        await Assert.ThrowsAsync<ContractOperationException>(() => Read(SellerA, terms.RevisionId,
            terms.TermsFingerprint, group.Kind, reference.SelectionSetId, reference.SetRevision + 1, 41, 1));
        await Assert.ThrowsAsync<ContractOperationException>(() => Read(SellerA, terms.RevisionId,
            terms.TermsFingerprint, group.Kind, reference.SelectionSetId, reference.SetRevision, 40, 1));
    }

    [Fact]
    public async Task Seller_letter_exposes_immutable_terms_and_accept_requires_exact_current_revision()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await SeedScope(db, campaignId, Offer);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, SellerC);
        var resolver = new ScopeResolver { Sellers = [SellerA, SellerB] };
        var contracts = Store(db, facts, resolver);
        var calendar = new MutableClock();
        var participation = new CampaignParticipationStore(db, calendar, new SeqIds(), new AllowGuard(),
            resolver, contracts);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await contracts.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        await contracts.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value, "confirmed",
            null, null, default);

        var requests = await db.Set<CampaignParticipationRequest>().AsNoTracking().ToArrayAsync();
        var sellerARequest = requests.Single(x => x.SellerPartyId == SellerA);
        var sellerBRequest = requests.Single(x => x.SellerPartyId == SellerB);

        var letter = await participation.GetLetterAsync(SellerA, sellerARequest.RequestId, default);
        Assert.True(letter.CanAccept);
        Assert.True(letter.CanRespond);
        Assert.False(letter.TermsStale);
        Assert.NotNull(letter.Terms);
        Assert.Equal(1000, letter.Terms!.Document.Benefits.Single().PercentageBps);

        var foreign = await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.GetLetterAsync(SellerC, sellerARequest.RequestId, default));
        Assert.Equal(PromotionErrorCodes.ParticipationRequestMissing, foreign.Code);
        var foreignRespond = await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.RespondAsync(SellerC, sellerARequest.RequestId, true, default));
        Assert.Equal(PromotionErrorCodes.ParticipationRequestMissing, foreignRespond.Code);

        var accepted = await participation.RespondAsync(SellerA, sellerARequest.RequestId, true, default);
        Assert.Equal(CampaignParticipationStatuses.Accepted, accepted.Status);
        Assert.False(accepted.CanAccept);
        Assert.False(accepted.CanRespond);
        var twice = await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.RespondAsync(SellerA, sellerARequest.RequestId, true, default));
        Assert.Equal(PromotionErrorCodes.ParticipationResponseRejected, twice.Code);

        calendar.UtcNow = Deadline.AddSeconds(1);
        var late = await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.RespondAsync(SellerB, sellerBRequest.RequestId, true, default));
        Assert.Equal(PromotionErrorCodes.ParticipationResponseRejected, late.Code);
        var expiredInbox = await participation.ListForSellerAsync(SellerB, "expired", 1, 20, default);
        Assert.Equal(sellerBRequest.RequestId, Assert.Single(expiredInbox.Rows).RequestId);
        var summary = await participation.GetSummaryAsync(scope, default);
        Assert.Equal(1, summary.Accepted);
        Assert.Equal(1, summary.Expired);
        Assert.Equal(0, summary.Pending);
    }

    [Fact]
    public async Task Letter_with_mismatched_request_fingerprint_never_exposes_other_terms()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await SeedScope(db, campaignId, Offer);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, SellerC);
        var resolver = new ScopeResolver { Sellers = [SellerA] };
        var contracts = Store(db, facts, resolver);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await contracts.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        await contracts.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value,
            "confirmed", null, null, default);

        // Simulate an inconsistent historic request without modifying the stored contract.
        var row = await db.Set<CampaignParticipationRequest>().SingleAsync();
        var requestId = row.RequestId;
        db.Entry(row).Property(x => x.TermsFingerprint).CurrentValue = new string('f', 64);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var participation = new CampaignParticipationStore(db, new FixedClock(), new SeqIds(),
            new AllowGuard(), resolver, contracts);
        var letter = await participation.GetLetterAsync(SellerA, requestId, default);
        Assert.Null(letter.Terms);
        Assert.True(letter.TermsStale);
        Assert.False(letter.CanRespond);
        Assert.False(letter.CanAccept);
    }

    [Fact]
    public async Task Confirmed_roster_pages_and_filters_only_persisted_current_recipients()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await SeedScope(db, campaignId, Offer);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, SellerC);
        var sellers = Enumerable.Range(1, 25).Select(i => new Guid(i, 0, 0, new byte[8])).ToArray();
        var resolver = new ScopeResolver { Sellers = sellers.ToList() };
        var contracts = Store(db, facts, resolver);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await contracts.SaveDraftAsync(scope, 1, "Roster", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        await contracts.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value, "confirmed", null, null, default);
        var calendar = new MutableClock();
        var participation = new CampaignParticipationStore(db, calendar, new SeqIds(), new AllowGuard(), resolver, contracts);
        var page = await participation.GetRosterAsync(scope, draft.RevisionNumber, 2, null, default);
        Assert.Equal(25, page.TotalCount);
        Assert.Equal(20, page.PageSize);
        Assert.Equal(sellers.Skip(20).ToArray(), page.Rows.Select(x => x.SellerPartyId).ToArray());
        Assert.All(page.Rows, row => Assert.True(row.CanExclude));

        await participation.ExcludeAsync(scope, draft.RevisionNumber, sellers[24], default);
        var filtered = await participation.GetRosterAsync(scope, draft.RevisionNumber, 1, [sellers[24], SellerC], default);
        var excluded = Assert.Single(filtered.Rows);
        Assert.Equal(1, filtered.TotalCount);
        Assert.Equal(CampaignParticipationStatuses.Excluded, excluded.Status);
        Assert.False(excluded.CanExclude);
        Assert.Empty((await participation.GetRosterAsync(scope, draft.RevisionNumber, 1, [], default)).Rows);
        calendar.UtcNow = Deadline.AddSeconds(1);
        var expired = await participation.GetRosterAsync(scope, draft.RevisionNumber, 1, [sellers[0]], default);
        Assert.Equal(CampaignParticipationStatuses.Expired, Assert.Single(expired.Rows).Status);
        Assert.False(Assert.Single(expired.Rows).CanExclude);
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.GetRosterAsync(scope, draft.RevisionNumber + 1, 1, null, default));
    }

    [Fact]
    public async Task Platform_exclusion_cannot_address_a_seller_owned_campaign()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        db.Add(CommercialCampaign.CreateDraft(campaignId, SellerA, "Seller consent",
            EffectiveFrom, EffectiveTo, Now, "IR"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var resolver = new ScopeResolver { Sellers = [SellerB] };
        var participation = new CampaignParticipationStore(db, new FixedClock(), new SeqIds(),
            new AllowGuard(), resolver, Store(db, new Facts(), resolver));

        var foreign = await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.ExcludeAsync(new PromotionCampaignScope(campaignId, null), 1, SellerB, default));
        Assert.Equal(PromotionErrorCodes.Missing, foreign.Code);
        Assert.Empty(await db.Set<CampaignParticipationRequest>().AsNoTracking().ToArrayAsync());
    }

    [Fact]
    public async Task Exclusion_targets_one_seller_requires_current_revision_and_resave_stales_open_terms()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        await SeedScope(db, campaignId, Offer);
        var facts = new Facts();
        facts.Offers[Offer] = OfferReference(Offer, SellerC);
        var resolver = new ScopeResolver { Sellers = [SellerA, SellerB] };
        var contracts = Store(db, facts, resolver);
        var participation = new CampaignParticipationStore(db, new FixedClock(), new SeqIds(),
            new AllowGuard(), resolver, contracts);
        var scope = new PromotionCampaignScope(campaignId, null);
        var draft = await contracts.SaveDraftAsync(scope, 1, "Consent", EffectiveFrom, EffectiveTo, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        var confirmed = await contracts.TransitionAsync(scope, draft.CampaignRevision, draft.RevisionId!.Value,
            "confirmed", null, null, default);

        var receipt = await participation.ExcludeAsync(scope, draft.RevisionNumber, SellerB, default);
        Assert.Equal(SellerB, receipt.SellerPartyId);
        Assert.Equal(CampaignParticipationStatuses.Excluded, receipt.Status);
        var requests = await db.Set<CampaignParticipationRequest>().AsNoTracking().ToArrayAsync();
        Assert.Equal(CampaignParticipationStatuses.Excluded,
            requests.Single(x => x.SellerPartyId == SellerB).Status);
        Assert.Equal(CampaignParticipationStatuses.Pending,
            requests.Single(x => x.SellerPartyId == SellerA).Status);
        var summary = await participation.GetSummaryAsync(scope, default);
        Assert.Equal(1, summary.Pending);
        Assert.Equal(1, summary.Excluded);
        var sellerARequest = requests.Single(x => x.SellerPartyId == SellerA);
        var sellerBRequest = requests.Single(x => x.SellerPartyId == SellerB);
        var excludedInbox = await participation.ListForSellerAsync(SellerB, "excluded", 1, 20, default);
        Assert.Equal(sellerBRequest.RequestId, Assert.Single(excludedInbox.Rows).RequestId);

        var staleRevision = await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.ExcludeAsync(scope, draft.RevisionNumber + 5, SellerA, default));
        Assert.Equal(PromotionErrorCodes.ParticipationRequestMissing, staleRevision.Code);
        var edited = await contracts.SaveDraftAsync(scope, confirmed.Snapshot.CampaignRevision, "Consent v2",
            EffectiveFrom, EffectiveTo, "IR", Document(PercentageBenefit(Guid.NewGuid(), 2000)), default);
        Assert.Equal(2, edited.RevisionNumber);
        // A successor replaces the mutable source members; the old letter must use the frozen copy.
        var originalMember = await db.Set<PromotionConditionMember>().SingleAsync();
        var originalSetId = originalMember.SelectionSetId;
        var originalSet = await db.Set<PromotionConditionSelectionSet>().SingleAsync(x => x.SelectionSetId == originalSetId);
        db.Remove(originalMember);
        db.Add(PromotionConditionMember.Create(originalSet, Guid.NewGuid()));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var staleAccept = await Assert.ThrowsAsync<ContractOperationException>(() =>
            participation.RespondAsync(SellerA, sellerARequest.RequestId, true, default));
        Assert.Equal(PromotionErrorCodes.ParticipationResponseRejected, staleAccept.Code);
        var letter = await participation.GetLetterAsync(SellerA, sellerARequest.RequestId, default);
        Assert.Equal(CampaignParticipationStatuses.Superseded, letter.Status);
        Assert.False(letter.CanAccept);
        Assert.False(letter.CanRespond);
        Assert.Equal(CampaignParticipationStatuses.Superseded, letter.Status);
        Assert.NotNull(letter.Terms);
        Assert.Equal(1000, letter.Terms!.Document.Benefits.Single().PercentageBps);
        var group = Assert.Single(letter.Terms.ItemScope);
        Assert.Equal(Offer, Assert.Single(group.Ids));
        var reference = Assert.Single(group.Selections!);
        var page = await participation.ReadScopePageAsync(SellerA, sellerARequest.RequestId,
            letter.Terms.RevisionId, letter.Terms.TermsFingerprint, group.Kind, reference.SelectionSetId,
            reference.SetRevision, reference.MemberCount, 1, default);
        Assert.Equal(Offer, Assert.Single(page.Ids));
        Assert.Null(page.SellerRelevantIds);
    }

    private static Task SeedScope(PromotionDbContext db, Guid campaignId, Guid offerId) => SeedScope(db, campaignId, [offerId]);

    private static async Task SeedScope(PromotionDbContext db, Guid campaignId, IReadOnlyList<Guid> offerIds,
        IReadOnlyList<Guid>? second = null, bool approvedUnion = false, string fact = "offer_id")
    {
        var campaign = CommercialCampaign.CreateDraft(campaignId, null, "Consent", EffectiveFrom, EffectiveTo, Now, "IR");
        db.Add(campaign);
        var rule = campaign.CreateRuleDraft(Guid.NewGuid(), "Rule", Now);
        db.Add(rule);
        var versionId = Guid.NewGuid();
        var version = PromotionVersion.CreateDraft(versionId, rule.PromotionId, 1, Now);
        db.Add(version);
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, null, 0, "all", Now);
        db.Add(root);
        var parent = root;
        if (approvedUnion)
        {
            parent = PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, root, 0, "any", Now);
            db.AddRange(parent, PromotionConditionNode.CreateGroup(Guid.NewGuid(), versionId, root, 1, "all", Now));
        }
        AddLeaf(offerIds, 0);
        if (second is not null) AddLeaf(second, 1);
        void AddLeaf(IReadOnlyList<Guid> values, int order)
        {
            var node = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), versionId, parent, order, fact,
                "in", false, Now);
            node.ApplyMembershipDelta(values.Count, 0);
            db.Add(node);
            var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, Now);
            db.Add(set);
            db.AddRange(values.Select(offerId => PromotionConditionMember.Create(set, offerId)));
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static CampaignContractStore Store(PromotionDbContext db, Facts facts, ScopeResolver resolver) =>
        new(db, new FixedClock(), new SeqIds(), new AllowGuard(), facts.PartnersRegistry, facts.GiftLookup,
            facts.OfferGateway, facts.BundleLookup, facts.PriceGateway, resolver, new LanguageRegistry(),
            currencyReferences: facts);

    private static CampaignContractDocument Document(BenefitInput benefit) =>
        new("IRR", Deadline, [benefit],
            [new FundingPlanInput(Guid.NewGuid(), "campaign_default", null, "platform",
                [new FundingAllocationInput(Guid.NewGuid(), "platform", null, null)])],
            new LimitsInput("limited", 1_000_000, 100, 2, "campaign", 500_000, "auto", null, []));

    private static BenefitInput PercentageBenefit(Guid benefitId, int bps) =>
        new(benefitId, "single", "percentage_off", null, null, null, "once", null, null, bps, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, [], [], [], [], [], []);

    private static OfferReference OfferReference(Guid offerId, Guid sellerPartyId) =>
        new(offerId, Guid.NewGuid(), sellerPartyId, SalesChannel.Marketplace, OfferStatus.Active, "SKU-1");

    private static DbContextOptions<PromotionDbContext> Db() =>
        new DbContextOptionsBuilder<PromotionDbContext>().UseInMemoryDatabase("participation-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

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
                new LanguageLookupSnapshot(Guid.Parse("01a030d1-40cb-7000-8abe-6d31739957b1"), "fa-IR", "fa-IR",
                    "fa", true) { IsActive = true, Direction = "rtl" },
                new LanguageLookupSnapshot(Guid.Parse("01a030d1-40cb-7000-8abe-6d31739957b2"), "en-US", "en-US",
                    "en", false) { IsActive = true, Direction = "ltr" },
            ]);
    }

    private sealed class Facts : ICommercialPartnerRegistry, IOfferGiftEligibilityLookup, IOfferLookupGateway,
        IOfferBundleLookup, IPriceLookupGateway, ICurrencyReferenceReader
    {
        public Dictionary<Guid, OfferReference> Offers { get; } = [];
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
            Task.FromResult<CommercialPartnerReference?>(null);

        public Task<IReadOnlyDictionary<Guid, CommercialPartnerReference>> ResolveEligibleAsync(
            IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, CommercialPartnerReference>>(
                new Dictionary<Guid, CommercialPartnerReference>());

        public Task<CommercialPartnerPage> SearchEligibleAsync(PartnerRegistrySearch search,
            CancellationToken cancellationToken) =>
            Task.FromResult(new CommercialPartnerPage([], search.Page, search.PageSize, 0));

        public Task<CommercialPartnerReference?> RegisterAsync(Guid partyId, CancellationToken cancellationToken) =>
            Task.FromResult<CommercialPartnerReference?>(null);

        public Task<bool> DeactivateAsync(Guid partyId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<OfferGiftEligibilityFact> GetOfferGiftEligibilityAsync(Guid offerId,
            CancellationToken cancellationToken) =>
            Task.FromResult(new OfferGiftEligibilityFact(offerId, false, false, false, false, "UNKNOWN"));

        public Task<IReadOnlyDictionary<Guid, OfferGiftEligibilityFact>> GetOfferGiftEligibilityBatchAsync(
            IReadOnlyCollection<Guid> offerIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, OfferGiftEligibilityFact>>(offerIds.Distinct()
                .ToDictionary(id => id, id => new OfferGiftEligibilityFact(id, false, false, false, false, "UNKNOWN")));

        public Task<OfferGiftAvailabilityFact> GetOfferGiftAvailabilityAsync(Guid offerId,
            CancellationToken cancellationToken) =>
            Task.FromResult(new OfferGiftAvailabilityFact(offerId, false, false, false, 0m, "UNKNOWN"));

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
            Task.FromResult<PriceQuote?>(null);

        public Task<IReadOnlyDictionary<Guid, PriceQuote>> ResolvePricesBatchAsync(
            IReadOnlyCollection<Guid> offerIds, string market, SalesChannel channel, string currency,
            DateTimeOffset at, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PriceQuote>>(new Dictionary<Guid, PriceQuote>());

        public Task<IReadOnlyDictionary<Guid, PriceQuote>> ResolveCampaignPricesBatchAsync(
            IReadOnlyCollection<Guid> offerIds, Guid campaignId, string market, SalesChannel channel,
            string currency, DateTimeOffset at, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, PriceQuote>>(new Dictionary<Guid, PriceQuote>());
    }

    private sealed class ScopeResolver : IPromotionItemScopeResolver
    {
        public List<Guid> Sellers { get; set; } = [];
        public int Calls { get; private set; }
        public PromotionItemScopeSpec? LastScope { get; private set; }
        public List<Guid[]> ReceivedDirectOffers { get; } = [];
        public Guid StoredProbeCandidate { get; set; }
        public PromotionStoredScopeSelector? LastStoredSelector { get; private set; }
        public IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? StoredProbeMatches { get; private set; }

        public async Task<IReadOnlyList<Guid>> ListEligibleSellersFromStoredDynamicAsync(Guid? ownerSellerId,
            string currency, PromotionStoredScopeSelector selector, IPromotionStoredScopeProbe probe, CancellationToken token)
        {
            LastStoredSelector = selector;
            StoredProbeMatches = await probe.ReadMatchesAsync([StoredProbeCandidate], token);
            return Sellers.ToArray();
        }
        public Task<IReadOnlyList<Guid>?> ReadSellerRelevantScopeMembersAsync(Guid sellerId, string? market, string currency,
            string kind, IReadOnlyList<Guid> ids, CancellationToken token)
            => Task.FromResult<IReadOnlyList<Guid>?>(ids.Take(1).ToArray());

        public Task<IReadOnlyList<Guid>> ListAllEligibleSellerIdsAsync(Guid? ownerSellerId, string currency,
            PromotionItemScopeSpec scope, CancellationToken token)
        {
            Calls++;
            LastScope = scope;
            if (scope.Direct?.OfferIds is { } offers) ReceivedDirectOffers.Add(offers.ToArray());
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
