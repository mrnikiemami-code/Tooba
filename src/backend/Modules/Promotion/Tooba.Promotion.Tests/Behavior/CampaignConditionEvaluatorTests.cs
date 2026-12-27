using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignConditionEvaluatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private readonly Guid version = Guid.NewGuid();
    private readonly EligibilityPurchase a = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), 10, 110, 1100, 100, Guid.NewGuid());
    private readonly EligibilityPurchase b = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), 20, 90, 1800, 200, Guid.NewGuid());

    private PromotionConditionNode Root(string op = "all") =>
        PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, op, Now);

    private EligibilityFacts Facts() => new("IR", "IRR", Now, true, [a, b],
        new Dictionary<Guid, IReadOnlySet<Guid>>(), new Dictionary<Guid, PromotionProductQuantityOperands>(),
        new Dictionary<Guid, EligibilityHistory>(), new Dictionary<Guid, IReadOnlySet<string>>(), null);

    [Fact]
    public void Explicit_single_all_root_is_unconditional_but_missing_rule_or_empty_any_is_unknown()
    {
        var facts = Facts();
        var result = CampaignConditionEvaluator.Evaluate(version, [Root()], facts);
        Assert.True(result.Eligible);
        Assert.True(result.LineIds.ToHashSet().SetEquals(facts.Purchases.Select(p => p.LineId)));
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [], facts).Eligible);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [Root("any")], facts).Eligible);
    }

    [Fact]
    public void Brand_and_price_must_match_the_same_line()
    {
        var root = Root();
        var brand = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0,
            "brand_id", "eq", false, Now);
        brand.ApplyMembershipDelta(1, 0);
        var price = PromotionConditionNode.CreateSalePrice(Guid.NewGuid(), version, root, 1,
            new PromotionSalePriceOperands("lte", 100, null, "IRR"), "IRR", Now);
        var facts = Facts() with { Members = new Dictionary<Guid, IReadOnlySet<Guid>>
            { [brand.NodeId] = new HashSet<Guid> { a.BrandId!.Value } } };
        Assert.False(CampaignConditionEvaluator.Evaluate(version, [root, brand, price], facts).Eligible);
        var changed = facts with { Purchases = [a with { SalePrice = 100 }, b] };
        Assert.Equal(a.LineId, Assert.Single(CampaignConditionEvaluator.Evaluate(version, [root, brand, price], changed).LineIds));
    }

    [Theory]
    [InlineData(11, 19, false)]
    [InlineData(10, 20, true)]
    public void Independent_minimums_survive_split_lines(int first, int second, bool expected)
    {
        var root = Root();
        var required = new PromotionProductQuantityOperands([new(a.ProductId!.Value, first), new(b.ProductId!.Value, second)]);
        var node = PromotionConditionNode.CreateProductQuantities(Guid.NewGuid(), version, root, 0, required, Now);
        var facts = Facts() with {
            Purchases = [a with { Quantity = 4 }, a with { LineId = Guid.NewGuid(), Quantity = 6 }, b],
            Minimums = new Dictionary<Guid, PromotionProductQuantityOperands> { [node.NodeId] = required }
        };
        var match = CampaignConditionEvaluator.Evaluate(version, [root, node], facts);
        Assert.Equal<bool?>(expected, match.Eligible);
        if (expected)
        {
            Assert.Equal(2, match.Quantities!.Count);
            Assert.Contains(match.Quantities, q => q.ProductId == a.ProductId && q.Actual == 10 && q.Required == first && q.Passed);
            Assert.Contains(match.Quantities, q => q.ProductId == b.ProductId && q.Actual == 20 && q.Required == second && q.Passed);
        }
    }

    [Fact]
    public void Bundle_target_matches_exact_paid_revision_without_component_identity()
    {
        var root = Root();
        var key = new ScopedBundleKey(Guid.NewGuid(), 3);
        var node = PromotionConditionNode.CreateBundleRevisions(Guid.NewGuid(), version, root, 0,
            new PromotionBundleRevisionOperands([key]), Now);
        var bundle = EligibilityPurchase.ForBundle(Guid.NewGuid(), a.SellerId, key, 2, 150, 300, 400);
        var other = bundle with { LineId = Guid.NewGuid(), Bundle = key with { BundleRevision = 4 } };
        Assert.True(bundle.HasValidIdentity);
        var match = CampaignConditionEvaluator.Evaluate(version, [root, node], Facts() with { Purchases = [a, bundle, other] });
        Assert.True(match.Eligible);
        Assert.Equal(bundle.LineId, Assert.Single(match.LineIds));
        Assert.False(CampaignCandidateRouting.RequiresPurchaseKey([version], [root, node]));
        Assert.False(CampaignConditionEvaluator.Evaluate(version, [root, node], Facts() with { Purchases = [other] }).Eligible);

        // A bundle cannot masquerade as a component Offer or Product.
        var mixed = bundle with { OfferId = a.OfferId, VariantId = a.VariantId, ProductId = a.ProductId };
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [root, node], Facts() with { Purchases = [mixed] }).Eligible);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [root, node],
            Facts() with { Purchases = [bundle with { Quantity = 1.5m }] }).Eligible);
    }

    [Fact]
    public void Bundle_is_not_an_offer_even_under_negation_or_offer_sale_price()
    {
        var bundle = EligibilityPurchase.ForBundle(Guid.NewGuid(), a.SellerId,
            new ScopedBundleKey(Guid.NewGuid(), 1), 1, 50, 50, null);
        var root = Root("not");
        var offer = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0,
            "offer_id", "in", false, Now);
        offer.ApplyMembershipDelta(1, 0);
        var facts = Facts() with { Purchases = [bundle], Members = new Dictionary<Guid, IReadOnlySet<Guid>>
            { [offer.NodeId] = new HashSet<Guid> { a.OfferId!.Value } } };
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [root, offer], facts).Eligible);

        var priceRoot = Root();
        var price = PromotionConditionNode.CreateSalePrice(Guid.NewGuid(), version, priceRoot, 0,
            new PromotionSalePriceOperands("lte", 100, null, "IRR"), "IRR", Now);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [priceRoot, price], facts).Eligible);
    }

    [Fact]
    public void Whole_bundle_counts_once_in_basket_but_never_as_independent_product_quantity()
    {
        var bundle = EligibilityPurchase.ForBundle(Guid.NewGuid(), a.SellerId,
            new ScopedBundleKey(Guid.NewGuid(), 1), 2, 150, 300, 400);
        var root = Root();
        var required = new PromotionProductQuantityOperands([new(a.ProductId!.Value, 1)]);
        var quantity = PromotionConditionNode.CreateProductQuantities(Guid.NewGuid(), version, root, 0, required, Now);
        var facts = Facts() with { Purchases = [bundle], Minimums = new Dictionary<Guid, PromotionProductQuantityOperands>
            { [quantity.NodeId] = required } };
        Assert.False(CampaignConditionEvaluator.Evaluate(version, [root, quantity], facts).Eligible);

        var cartRoot = Root();
        var lines = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, cartRoot, 0,
            new PromotionScalarOperands("cart_line_count", "eq", Value: 1), Now);
        var amount = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, cartRoot, 1,
            new PromotionScalarOperands("cart_amount", "eq", Value: 300, Currency: "IRR"), Now);
        var units = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, cartRoot, 2,
            new PromotionScalarOperands("cart_quantity", "eq", Value: 2), Now);
        Assert.Equal(bundle.LineId, Assert.Single(CampaignConditionEvaluator.Evaluate(version,
            [cartRoot, lines, amount, units], facts).LineIds));
    }

    [Fact]
    public void Missing_history_stays_unknown_under_negation()
    {
        var root = Root("not");
        var node = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new PromotionScalarOperands("first_purchase", "exists"), Now);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [root, node], Facts()).Eligible);
        var known = Facts() with { History = new Dictionary<Guid, EligibilityHistory> { [node.NodeId] = new(0, null) } };
        Assert.False(CampaignConditionEvaluator.Evaluate(version, [root, node], known).Eligible);
    }

    [Theory]
    [InlineData(22, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(12, false)]
    public void Overnight_interval_is_half_open(int hour, bool expected)
    {
        var root = Root();
        var node = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new PromotionScalarOperands("clock_range", "between", TimeFrom: new TimeOnly(22, 0), TimeTo: new TimeOnly(2, 0)), Now);
        Assert.Equal<bool?>(expected, CampaignConditionEvaluator.Evaluate(version, [root, node],
            Facts() with { LocalTime = Now.AddHours(hour) }).Eligible);
    }

    [Fact]
    public void Frozen_rule_restores_threshold_and_rejects_wrong_version_or_format()
    {
        var root = Root();
        var node = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new PromotionScalarOperands("cart_quantity", "gte", Value: 30), Now);
        EligibilityRule Stored(Guid key, int format) => new()
        {
            RevisionId = Guid.NewGuid(), PromotionId = Guid.NewGuid(), VersionNumber = 1,
            PromotionVersionId = key,
            Payload = JsonSerializer.Serialize(new
            {
                Format = format, EffectiveFrom = Now, Nodes = new[] { root, node },
                Sets = Array.Empty<object>(), Quantities = Array.Empty<object>()
            })
        };
        var frozen = Assert.IsType<FrozenRule>(EligibilityRuleDecoder.Decode(Stored(version, 1)));
        Assert.True(CampaignConditionEvaluator.Evaluate(version, frozen.Nodes, Facts()).Eligible);
        Assert.False(CampaignConditionEvaluator.Evaluate(version, frozen.Nodes, Facts() with { Purchases = [a] }).Eligible);
        Assert.Null(EligibilityRuleDecoder.Decode(Stored(Guid.NewGuid(), 1)));
        Assert.Null(EligibilityRuleDecoder.Decode(Stored(version, 2)));
    }

    [Fact]
    public void Card_without_cart_never_treats_missing_quantity_as_zero_even_under_not()
    {
        var card = a with { LineId = a.OfferId!.Value, Quantity = 0, MerchandiseAmount = null };
        var facts = Facts() with { HasCart = false, Purchases = [card] };
        var negation = Root("not");
        var quantity = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, negation, 0,
            new PromotionScalarOperands("cart_quantity", "gte", Value: 1), Now);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [negation, quantity], facts).Eligible);

        var root = Root();
        var brand = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0, "brand_id", "eq", false, Now);
        brand.ApplyMembershipDelta(1, 0);
        facts = facts with { Members = new Dictionary<Guid, IReadOnlySet<Guid>>
            { [brand.NodeId] = new HashSet<Guid> { a.BrandId!.Value } } };
        var match = CampaignConditionEvaluator.Evaluate(version, [root, brand], facts);
        Assert.True(match.Eligible);
        Assert.Empty(match.Quantities!);
    }

    private sealed class HistorySource : IEligibilityContextFactSource
    {
        public IReadOnlySet<string> Facts { get; } = new HashSet<string> { "first_purchase" };
        public int Calls { get; private set; }
        public Task<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>> ReadAsync(
            IReadOnlyList<EligibilityFactRequest> requests, CancellationToken token)
        {
            Calls++;
            return Task.FromResult<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>>(
                requests.ToDictionary(x => x.Key, x => new EligibilityFactValue(
                    History: new(x.Purchases.Single().OfferId == firstOffer ? 0 : 1, null),
                    Versions: [new(x.Node.NodeId, "orders", "authorized-snapshot", "1")])));
        }
        private readonly Guid firstOffer;
        public HistorySource(Guid firstOffer) => this.firstOffer = firstOffer;
    }

    [Fact]
    public async Task External_fact_requests_are_batched_and_isolated_by_context_and_node()
    {
        var root = Root();
        var first = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new PromotionScalarOperands("first_purchase", "exists"), Now);
        var buyer = Guid.NewGuid();
        var campaign = Guid.NewGuid();
        var revision = Guid.NewGuid();
        var promotion = Guid.NewGuid();
        EligibilityRuleWork Work(EligibilityPurchase purchase, Guid? user) =>
            new(new(purchase.LineId, revision, promotion, version), campaign, null, user, "Marketplace",
                Facts() with { Purchases = [purchase], AuthorizedSellers = new HashSet<Guid> { purchase.SellerId } },
                [root, first]);
        var firstWork = Work(a, buyer);
        var secondWork = Work(b, buyer);
        var guest = Work(a with { LineId = Guid.NewGuid() }, null);
        var requests = EligibilityContextFactLoader.Requests([firstWork, secondWork, guest], new RequestContext().Current!, Now,
            new Dictionary<Guid, (Guid?, int?)>());
        Assert.Equal(2, requests.Count);
        Assert.All(requests, x => Assert.Equal(x.Purchases.Single().SellerId, Assert.Single(x.AuthorizedSellers)));
        var source = new HistorySource(a.OfferId!.Value);
        var replies = await new EligibilityContextFactLoader([source]).ReadAsync(requests, default);
        Assert.Equal(1, source.Calls);
        var (firstFacts, stamps) = EligibilityContextFactLoader.Apply(firstWork, replies);
        Assert.Equal(first.NodeId, Assert.Single(stamps).NodeId);
        Assert.True(CampaignConditionEvaluator.Evaluate(version, firstWork.Nodes, firstFacts).Eligible);
        Assert.False(CampaignConditionEvaluator.Evaluate(version, secondWork.Nodes,
            EligibilityContextFactLoader.Apply(secondWork, replies).Facts).Eligible);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, guest.Nodes,
            EligibilityContextFactLoader.Apply(guest, replies).Facts).Eligible);
    }

    private sealed class NoTypedLeaves : IAudienceMembershipBatch
    {
        public Task<IReadOnlyDictionary<AudienceProbe, bool?>> ProbeBatchAsync(
            IReadOnlyCollection<AudienceProbe> probes, Guid customerUserId, CancellationToken token) =>
            throw new InvalidOperationException("Untargeted rule must not request memberships.");
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class RequestContext : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; set; } = new(
            new EditionContext(ToobaEdition.Marketplace, "test-market"), null, new ConnectionReference("market"), "test");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reader_reloads_frozen_members_and_refuses_stale_terms(bool enabled)
    {
        var options = new DbContextOptionsBuilder<PromotionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        var revisionId = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var revision = CampaignContractRevision.CreateDraft(revisionId, Guid.NewGuid(), 1, "Campaign",
            a.SellerId, "IR", "IRR", Now.AddHours(-1), null, null, fingerprint, Now);
        revision.TransitionTo("confirmed", Now);
        revision.TransitionTo("published", Now);
        revision.TransitionTo("active", Now);
        var root = Root();
        var leaf = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0, "offer_id", "in", false, Now);
        leaf.ApplyMembershipDelta(1, 0);
        var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), leaf, Now);
        await using (var write = new PromotionDbContext(options))
        {
            write.AddRange(revision, new EligibilityHeader
            {
                RevisionId = revisionId, RuleCount = 1, RequiresPurchaseKey = true, TermsFingerprint = fingerprint,
                Audience = JsonSerializer.Serialize(new { Format = 1, Definition = (string?)null, Sets = Array.Empty<object>() })
            }, new EligibilityRule
            {
                RevisionId = revisionId, PromotionId = Guid.NewGuid(), PromotionVersionId = version, VersionNumber = 1,
                Payload = JsonSerializer.Serialize(new
                {
                    Format = 1, SellerPartyId = a.SellerId, EffectiveFrom = Now.AddHours(-1),
                    Nodes = new[] { root, leaf }, Sets = new[] { set }, Quantities = Array.Empty<object>()
                })
            }, new EligibilityMember
            {
                RevisionId = revisionId, SelectionSetId = set.SelectionSetId, ReferenceId = a.OfferId!.Value, Kind = "condition"
            });
            await write.SaveChangesAsync();
        }

        await using var read = new PromotionDbContext(options);
        var context = new RequestContext();
        var batchCache = new RuleCacheFixture();
        var ruleCoordinator = new CampaignEligibilityLoadCoordinator();
        var reader = new CampaignEligibilitySnapshotReader(read, context, new Clock(), new NoTypedLeaves(),
            cache: batchCache, cacheKeys: new CanonicalCacheKeyBuilder(),
            cacheSettings: new(enabled, true, 256 * 1024, TimeSpan.FromMinutes(30)), coordinator: ruleCoordinator);
        var input = new EligibilityInput(revisionId, fingerprint, "Marketplace", Facts(), null);
        var decision = Assert.Single(await reader.ReadBatchAsync([input], default));
        Assert.True(decision.Eligible);
        Assert.Equal(a.LineId, Assert.Single(decision.Lines));
        Assert.Equal(revision.CampaignId, decision.CampaignId);
        Assert.Equal(revision.RevisionNumber, decision.CampaignRevision);
        Assert.Equal(1, decision.RuleVersion);
        Assert.Equal(a.Quantity, Assert.Single(decision.Purchases).Quantity);
        var discovered = Assert.Single(await reader.DiscoverAndReadAsync(Facts(), "Marketplace", null, default));
        Assert.Equal(decision.RevisionId, discovered.RevisionId);
        Assert.Equal(decision.Eligible, discovered.Eligible);
        Assert.Equal(a.LineId, Assert.Single(discovered.Lines));
        Assert.Equal(enabled ? 1 : 0, batchCache.Writes);
        Assert.Equal(enabled ? 1 : 0, batchCache.Hits);
        var card = a with { LineId = a.OfferId!.Value, Quantity = 0, MerchandiseAmount = null };
        var otherCardId = Guid.NewGuid();
        var otherCard = card with { LineId = otherCardId, OfferId = otherCardId };
        var cards = await reader.DiscoverAndReadBatchAsync(
            [new(card.LineId, Facts() with { HasCart = false, Purchases = [card] }),
             new(otherCardId, Facts() with { HasCart = false, Purchases = [otherCard] })],
            "Marketplace", null, default);
        var cardDecision = Assert.Single(cards);
        Assert.Equal(card.LineId, cardDecision.ContextId);
        Assert.True(cardDecision.Eligible);
        Assert.Empty(cardDecision.Lines);
        Assert.Empty(cardDecision.Purchases);
        var otherOffer = Facts() with { Purchases = [a with { OfferId = Guid.NewGuid() }] };
        Assert.Empty(await reader.DiscoverAndReadAsync(otherOffer, "Marketplace", null, default));
        Assert.Empty(await reader.DiscoverAndReadAsync(Facts() with { Currency = "USD" }, "Marketplace", null, default));
        var stale = Assert.Single(await reader.ReadBatchAsync([input with { TermsFingerprint = new string('b', 64) }], default));
        Assert.Null(stale.Eligible);
        Assert.Empty(stale.Lines);
        Assert.Empty(stale.Purchases);
        Assert.Empty(stale.Quantities);
        // The same unmatched offer must reach evaluation when the snapshot
        // predates routing metadata, and must then be rejected by the rule.
        var header = await read.Set<EligibilityHeader>().SingleAsync();
        read.Entry(header).Property(x => x.RequiresPurchaseKey).CurrentValue = false;
        await read.SaveChangesAsync();
        var fallback = Assert.Single(await reader.DiscoverAndReadAsync(otherOffer, "Marketplace", null, default));
        Assert.False(fallback.Eligible);
        if (enabled)
        {
            // A valid cache key with foreign payload identity is a DB miss, not a decision.
            var pair = Assert.Single(batchCache.Values);
            batchCache.Values[pair.Key] = pair.Value with { TermsFingerprint = new string('f', 64) };
            Assert.True(Assert.Single(await reader.ReadBatchAsync([input], default)).Eligible);
            Assert.Equal(2, batchCache.Writes);
            // The frozen body may be warm; memberships must still come from the DB in this request.
            var member = await read.Set<EligibilityMember>().SingleAsync();
            read.Remove(member);
            await read.SaveChangesAsync();
            Assert.False(Assert.Single(await reader.ReadBatchAsync([input], default)).Eligible);
            Assert.Equal(2, batchCache.Writes);
        }
        else Assert.Equal(0, batchCache.Reads);
        Assert.Equal(0, ruleCoordinator.Count);
        context.Current = null;
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadBatchAsync([input], default));
    }

    [Theory]
    [InlineData("all", "in", true)]
    [InlineData("any", "in", false)]
    [InlineData("all", "not_in", false)]
    public void Purchase_key_must_be_necessary_on_every_successful_path(string group, string op, bool expected)
    {
        var root = Root(group);
        var target = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0,
            "offer_id", op, false, Now);
        target.ApplyMembershipDelta(1, 0);
        var first = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 1,
            new PromotionScalarOperands("first_purchase", "exists"), Now);
        Assert.Equal(expected, CampaignCandidateRouting.RequiresPurchaseKey([version], [root, target, first]));
    }

    [Fact]
    public void Alternatives_may_use_distinct_keys_but_negation_and_unrestricted_rules_are_preserved()
    {
        var root = Root("any");
        var left = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 0,
            "product_id", "in", false, Now);
        var right = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, root, 1,
            "variant_id", "eq", false, Now);
        left.ApplyMembershipDelta(1, 0);
        right.ApplyMembershipDelta(1, 0);
        Assert.True(CampaignCandidateRouting.RequiresPurchaseKey([version], [root, left, right]));
        var other = Guid.NewGuid();
        var unrestricted = PromotionConditionNode.CreateGroup(Guid.NewGuid(), other, null, 0, "all", Now);
        Assert.False(CampaignCandidateRouting.RequiresPurchaseKey([version, other], [root, left, right, unrestricted]));
        var negation = Root("not");
        var leaf = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version, negation, 0,
            "offer_id", "in", false, Now);
        leaf.ApplyMembershipDelta(1, 0);
        Assert.False(CampaignCandidateRouting.RequiresPurchaseKey([version], [negation, leaf]));
    }
 
    [Fact]
    public async Task Inflight_slots_are_reference_owned_and_waiter_cancellation_is_independent()
    {
        var coordinator = new CampaignEligibilityLoadCoordinator();
        var key = new CacheKey("same", "promotion-eligibility", "marketplace");
        var first = coordinator.Claim(key);
        var waiter = coordinator.Claim(key);
        Assert.True(first.Owner);
        Assert.False(waiter.Owner);
        Assert.Same(first.Slot, waiter.Slot);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiter.Slot.Task.WaitAsync(canceled.Token));
        Assert.False(first.Slot.Task.IsCompleted);
        coordinator.Release(key, first.Slot);
        first.Slot.TrySetCanceled();
        var retry = coordinator.Claim(key);
        Assert.True(retry.Owner);
        coordinator.Release(key, first.Slot);
        Assert.Equal(1, coordinator.Count);
        coordinator.Release(key, retry.Slot);
        retry.Slot.TrySetResult(null);
        Assert.Equal(0, coordinator.Count);
    }

    [Fact]
    public void Rule_cache_key_separates_database_market_channel_and_revision()
    {
        var ctx = new RequestContext().Current!;
        var revision = CampaignContractRevision.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), 1, "Rule",
            a.SellerId, "IR", "IRR", Now, null, null, new string('a', 64), Now);
        var id = new EligibilityRuleIdentity(revision.RevisionId, Guid.NewGuid(), Guid.NewGuid(), 1);
        var builder = new CanonicalCacheKeyBuilder();
        CacheKey? Key(CommerceContext scope, string market = "IR", string channel = "Marketplace") =>
            CampaignEligibilitySnapshotReader.TryKey(id, revision, scope, market, "IRR", channel, builder);
        var first = Key(ctx);
        Assert.NotNull(first);
        Assert.NotEqual(first, Key(new(new EditionContext(ToobaEdition.Marketplace, "test-market"),
            null, new ConnectionReference("other-db"), "test")));
        Assert.NotEqual(first, Key(ctx, "TR"));
        Assert.NotEqual(first, Key(ctx, channel: "SingleStore"));
        Assert.Null(CampaignEligibilitySnapshotReader.TryKey(id with { RevisionId = Guid.NewGuid() }, revision,
            ctx, "IR", "IRR", "Marketplace", builder));
    }

    // Contract-only fixture; this is not an operational Redis proof.
    private sealed class RuleCacheFixture : ICacheBatch
    {
        private sealed record Fence : CacheWriteFence;
        public Dictionary<CacheKey, EligibilityRulePayload> Values { get; } = new();
        public int Reads, Hits, Writes;

        public Task<IReadOnlyDictionary<CacheKey, T?>> GetManyAsync<T>(IReadOnlyCollection<CacheKey> keys, CancellationToken token) where T : class
        {
            token.ThrowIfCancellationRequested();
            Reads++;
            var result = new Dictionary<CacheKey, T?>();
            foreach (var key in keys)
                if (Values.TryGetValue(key, out var payload) && payload is T typed) { result.Add(key, typed); Hits++; }
            return Task.FromResult<IReadOnlyDictionary<CacheKey, T?>>(result);
        }

        public Task<IReadOnlyDictionary<CacheKey, CacheWriteFence>> CaptureWriteFencesAsync(
            IReadOnlyCollection<CacheWriteIntent> writes, CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<CacheKey, CacheWriteFence>>(writes.ToDictionary(w => w.Key, _ => (CacheWriteFence)new Fence()));

        public Task SetManyAsync<T>(IReadOnlyCollection<CacheBatchWrite<T>> writes, CancellationToken token) where T : class
        {
            foreach (var write in writes)
                if (write.Value is EligibilityRulePayload payload) { Values[write.Key] = payload; Writes++; }
            return Task.CompletedTask;
        }
    }

}
