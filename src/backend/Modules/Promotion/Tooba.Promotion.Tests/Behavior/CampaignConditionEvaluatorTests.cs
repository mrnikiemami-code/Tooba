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
        var root = Root("any");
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

    // One persisted-shape matrix: each fact goes through the same JSON decoder used by the reader,
    // including the authoritative selection descriptors and per-product relational operands.
    [Theory]
    [InlineData("offer_id")]
    [InlineData("product_id")]
    [InlineData("variant_id")]
    [InlineData("brand_id")]
    [InlineData("category_id")]
    [InlineData("seller_party_id")]
    [InlineData("market")]
    [InlineData("currency")]
    [InlineData("first_purchase")]
    [InlineData("history_order_count")]
    [InlineData("history_purchase_amount")]
    [InlineData("cart_amount")]
    [InlineData("cart_line_count")]
    [InlineData("cart_quantity")]
    [InlineData("cart_weight")]
    [InlineData("shipping_method")]
    [InlineData("payment_method")]
    [InlineData("weekday")]
    [InlineData("clock_range")]
    [InlineData("qualifying_quantity")]
    [InlineData("offer_all_of")]
    [InlineData("offer_sale_price")]
    [InlineData("bundle_revision")]
    [InlineData("qualifying_product_quantities")]
    public void Stored_condition_matrix_proves_match_nonmatch_and_missing_fact(string fact)
    {
        var root = Root(fact == "bundle_revision" ? "any" : "all");
        var id = Guid.NewGuid();
        var facts = Facts() with { Purchases = [a] };
        var positive = facts;
        var negative = facts;
        var missing = facts with { Purchases = [a with { SellerId = Guid.Empty }] };
        var card = a with { LineId = a.OfferId!.Value, Quantity = 0, MerchandiseAmount = null };
        var withoutCart = facts with { HasCart = false, Purchases = [card] };
        IReadOnlyList<PromotionConditionProductQuantity> quantities = [];
        PromotionConditionNode node;
        PromotionConditionNode Scalar(PromotionScalarOperands operands) =>
            PromotionConditionNode.CreateScalar(id, version, root, 0, operands, Now);
        PromotionConditionNode Reference(PromotionReferenceSetOperands operands) =>
            PromotionConditionNode.CreateReferenceSet(id, version, root, 0, operands, Now);
        EligibilityFacts Member(EligibilityFacts f, params Guid[] members) =>
            f with { Members = new Dictionary<Guid, IReadOnlySet<Guid>> { [id] = members.ToHashSet() } };
        EligibilityFacts History(int? count, decimal? amount) =>
            facts with { History = new Dictionary<Guid, EligibilityHistory> { [id] = new(count, amount) } };
        EligibilityFacts Shipping(params string[] methods) =>
            facts with { Shipping = new Dictionary<Guid, IReadOnlySet<string>> { [id] = methods.ToHashSet() } };

        switch (fact)
        {
            case "offer_id": case "product_id": case "variant_id": case "brand_id": case "category_id": case "seller_party_id":
                var category = Guid.NewGuid();
                var key = fact switch
                {
                    "offer_id" => a.OfferId!.Value, "product_id" => a.ProductId!.Value,
                    "variant_id" => a.VariantId!.Value, "brand_id" => a.BrandId!.Value,
                    "seller_party_id" => a.SellerId, _ => category
                };
                node = PromotionConditionNode.CreateDirectTarget(id, version, root, 0, fact,
                    fact == "offer_id" ? "in" : "eq", fact == "category_id", Now);
                node.ApplyMembershipDelta(1, 0);
                if (fact == "category_id")
                    facts = facts with { Purchases = [a with { Categories = new HashSet<Guid> { Guid.NewGuid() },
                        CategoriesWithAncestors = new HashSet<Guid> { category } }] };
                positive = Member(facts, key);
                negative = Member(facts);
                missing = fact switch
                {
                    "brand_id" => Member(facts with { Purchases = [a with { BrandId = null }] }, key),
                    "category_id" => Member(facts with { Purchases = [a with { CategoriesWithAncestors = null }] }, key),
                    _ => Member(missing, key)
                };
                break;
            case "market":
                node = Reference(new(fact, "eq", ["IR"]));
                negative = facts with { Market = "TR" }; missing = facts with { Market = "" };
                break;
            case "currency":
                node = Reference(new(fact, "eq", ["IRR"]));
                negative = facts with { Currency = "USD" }; missing = facts with { Currency = "" };
                break;
            case "first_purchase":
                node = Scalar(new(fact, "exists"));
                positive = History(0, null); negative = History(1, null); missing = facts; break;
            case "history_order_count":
                node = Scalar(new(fact, "gte", Value: 2, HistoryWindow: "all"));
                positive = History(2, null); negative = History(1, null); missing = facts; break;
            case "history_purchase_amount":
                node = Scalar(new(fact, "gte", Value: 190, Currency: "IRR", HistoryWindow: "all"));
                positive = History(null, 190); negative = History(null, 189); missing = facts; break;
            case "cart_amount":
                node = Scalar(new(fact, "gte", Value: 1100, Currency: "IRR"));
                negative = facts with { Purchases = [a with { MerchandiseAmount = 1099 }] };
                missing = facts with { Purchases = [a with { MerchandiseAmount = null }] }; break;
            case "cart_line_count":
                node = Scalar(new(fact, "eq", Value: 1));
                negative = facts with { Purchases = [a, b] }; missing = withoutCart; break;
            case "cart_quantity":
                node = Scalar(new(fact, "gte", Value: 10));
                negative = facts with { Purchases = [a with { Quantity = 9.5m }] }; missing = withoutCart; break;
            case "cart_weight":
                node = Scalar(new(fact, "gte", Value: 1, Unit: "kg"));
                negative = facts with { Purchases = [a with { UnitGrams = 99 }] };
                missing = facts with { Purchases = [a with { UnitGrams = null }] }; break;
            case "shipping_method":
                node = Reference(new(fact, "eq", ["a"]));
                positive = Shipping("a"); negative = Shipping("a", "b"); missing = facts; break;
            case "payment_method":
                var method = Guid.NewGuid();
                node = Reference(new(fact, "eq", PaymentMethodIds: [method]));
                positive = facts with { PaymentMethod = method };
                negative = facts with { PaymentMethod = Guid.NewGuid() }; missing = facts; break;
            case "weekday":
                node = Reference(new(fact, "eq", ["thu"]));
                negative = facts with { LocalTime = Now.AddDays(1) }; missing = facts with { LocalTime = null }; break;
            case "clock_range":
                node = Scalar(new(fact, "between", TimeFrom: new TimeOnly(22, 0), TimeTo: new TimeOnly(2, 0)));
                negative = facts with { LocalTime = Now.AddHours(12) }; missing = facts with { LocalTime = null }; break;
            case "qualifying_quantity":
                node = PromotionConditionNode.CreateQualifyingQuantity(id, version, root, 0,
                    new("product_id", "gte", 10), Now);
                node.ApplyMembershipDelta(1, 0);
                positive = Member(facts, a.ProductId!.Value);
                negative = Member(facts with { Purchases = [a with { Quantity = 9 }] }, a.ProductId.Value);
                missing = Member(withoutCart, a.ProductId.Value); break;
            case "offer_all_of":
                node = PromotionConditionNode.CreateDirectTarget(id, version, root, 0, "offer_id", "all_of", false, Now);
                node.ApplyMembershipDelta(2, 0);
                positive = Member(facts with { Purchases = [a, b] }, a.OfferId!.Value, b.OfferId!.Value);
                negative = Member(facts, a.OfferId.Value);
                missing = Member(withoutCart, a.OfferId.Value); break;
            case "offer_sale_price":
                node = PromotionConditionNode.CreateSalePrice(id, version, root, 0,
                    new("between", 110, 120, "IRR"), "IRR", Now);
                negative = facts with { Purchases = [a with { SalePrice = 109 }] };
                missing = facts with { Purchases = [a with { SalePrice = null }] }; break;
            case "bundle_revision":
                var bundle = new ScopedBundleKey(Guid.NewGuid(), 2);
                node = PromotionConditionNode.CreateBundleRevisions(id, version, root, 0, new([bundle]), Now);
                var purchase = EligibilityPurchase.ForBundle(Guid.NewGuid(), a.SellerId, bundle, 1, 110, 110, 100);
                positive = facts with { Purchases = [purchase] };
                negative = facts with { Purchases = [purchase with { Bundle = bundle with { BundleRevision = 3 } }] };
                break;
            case "qualifying_product_quantities":
                var operands = new PromotionProductQuantityOperands([new(a.ProductId!.Value, 10)]);
                node = PromotionConditionNode.CreateProductQuantities(id, version, root, 0, operands, Now);
                quantities = PromotionConditionProductQuantity.CreateRows(node, operands);
                negative = facts with { Purchases = [a with { Quantity = 9 }] }; missing = withoutCart; break;
            default: throw new ArgumentOutOfRangeException(nameof(fact));
        }
        var sets = node.IsMembershipPredicate ? new[] { PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, Now) }
            : Array.Empty<PromotionConditionSelectionSet>();
        var stored = new EligibilityRule
        {
            RevisionId = Guid.NewGuid(), PromotionId = Guid.NewGuid(), PromotionVersionId = version, VersionNumber = 1,
            Payload = JsonSerializer.Serialize(new { Format = 1, EffectiveFrom = Now, Nodes = new[] { root, node },
                Sets = sets, Quantities = quantities })
        };
        var decoded = Assert.IsType<FrozenRule>(EligibilityRuleDecoder.Decode(stored));
        EligibilityMatch Check(EligibilityFacts f) => CampaignConditionEvaluator.Evaluate(version, decoded.Nodes,
            f with { Minimums = decoded.Minimums });
        Assert.True(Check(positive).Eligible);
        Assert.False(Check(negative).Eligible);
        Assert.Null(Check(missing).Eligible);
        Assert.Empty(Check(missing).LineIds);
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
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), a.SellerId, "Campaign",
            Now.AddHours(-1), null, Now, "IR");
        var revision = CampaignContractRevision.CreateDraft(revisionId, campaign.CampaignId, 1, "Campaign",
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
            write.AddRange(campaign, revision, new EligibilityHeader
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

        // A bundle has a valid identity but no independent Offer key. Both
        // discovery and per-context pruning must preserve Unknown, even while
        // a separate ordinary context with a nonmatching key is pruned.
        var bundle = EligibilityPurchase.ForBundle(Guid.NewGuid(), a.SellerId,
            new ScopedBundleKey(Guid.NewGuid(), 1), 1, 50, 50, null);
        var bundleFacts = Facts() with { Purchases = [bundle] };
        var bundleDecision = Assert.Single(await reader.DiscoverAndReadAsync(bundleFacts, "Marketplace", null, default));
        Assert.Null(bundleDecision.Eligible);
        Assert.Equal("UNKNOWN", bundleDecision.Reason);
        Assert.Empty(bundleDecision.Lines);
        var bundleContextId = Guid.NewGuid();
        var ordinaryContextId = Guid.NewGuid();
        var mixedContexts = await reader.DiscoverAndReadBatchAsync(
            [new(bundleContextId, bundleFacts), new(ordinaryContextId, otherOffer)],
            "Marketplace", null, default);
        var retained = Assert.Single(mixedContexts);
        Assert.Equal(bundleContextId, retained.ContextId);
        Assert.Null(retained.Eligible);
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
        // A later contract must defeat candidate discovery even if an inconsistent
        // predecessor still says Active. The concurrency revision is not a contract number.
        read.Add(CampaignContractRevision.CreateDraft(Guid.NewGuid(), campaign.CampaignId, 2,
            "Campaign", a.SellerId, "IR", "IRR", Now.AddHours(-1), null, null, fingerprint, Now));
        await read.SaveChangesAsync();
        Assert.Empty(await reader.ReadBatchAsync([input], default));
        Assert.Empty(await reader.DiscoverAndReadAsync(Facts(), "Marketplace", null, default));
        context.Current = null;
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadBatchAsync([input], default));
    }

    [Fact]
    public async Task Marketplace_requires_current_confirmed_owner_and_selling_consent_even_with_active_snapshot()
    {
        var options = new DbContextOptionsBuilder<PromotionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        var campaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), null, "Platform",
            Now.AddHours(-1), null, Now.AddHours(-4), "IR");
        var fingerprint = new string('a', 64);
        var deadline = Now.AddHours(-2);
        var revision = CampaignContractRevision.CreateDraft(Guid.NewGuid(), campaign.CampaignId, 1, campaign.Name,
            null, "IR", "IRR", campaign.EffectiveFrom, null, deadline, fingerprint, Now.AddHours(-4));
        campaign.ConfirmContract(campaign.Revision, revision.RevisionNumber, deadline, fingerprint, Now.AddHours(-3));
        revision.TransitionTo("confirmed", Now.AddHours(-3));
        var root = Root();
        CampaignParticipationRequest Request(Guid seller, string role) =>
            CampaignParticipationRequest.Create(Guid.NewGuid(), campaign.CampaignId, revision.RevisionNumber,
                seller, [role], deadline, fingerprint, campaign.Name, campaign.EffectiveFrom, null, Now.AddHours(-3));
        var selling = Request(a.SellerId, PromotionParticipationRoles.Selling);
        var gift = Request(b.SellerId, PromotionParticipationRoles.GiftSupplier);
        selling.Accept(Now.AddHours(-3));
        gift.Accept(Now.AddHours(-3));
        await using var db = new PromotionDbContext(options);
        db.AddRange(campaign, revision, selling, gift, new EligibilityHeader
        {
            RevisionId = revision.RevisionId, TermsFingerprint = fingerprint, RuleCount = 1,
            Audience = JsonSerializer.Serialize(new { Format = 1, Definition = (string?)null, Sets = Array.Empty<object>() })
        }, new EligibilityRule
        {
            RevisionId = revision.RevisionId, PromotionId = Guid.NewGuid(), PromotionVersionId = version, VersionNumber = 1,
            Payload = JsonSerializer.Serialize(new
            {
                Format = 1, EffectiveFrom = campaign.EffectiveFrom, Nodes = new[] { root },
                Sets = Array.Empty<object>(), Quantities = Array.Empty<object>()
            })
        });
        await db.SaveChangesAsync();
        var reader = new CampaignEligibilitySnapshotReader(db, new RequestContext(), new Clock(), new NoTypedLeaves());
        Assert.Empty(await reader.DiscoverAndReadAsync(Facts(), "Marketplace", null, default));
        // Controlled inconsistent fixture only; never opens the S11 production publication gate.
        revision.TransitionTo("published", Now.AddHours(-2));
        revision.TransitionTo("active", Now.AddHours(-1));
        await db.SaveChangesAsync();
        Assert.Equal(a.LineId, Assert.Single(Assert.Single(await reader.DiscoverAndReadAsync(
            Facts(), "Marketplace", null, default)).Lines));
        // A second currency uses its own genuine contract. Revoking consent
        // after the first partition but before the second must invalidate only
        // the stale original partition at the final combined fence.
        var usdCampaign = CommercialCampaign.CreateDraft(Guid.NewGuid(), a.SellerId, "USD Campaign",
            Now.AddHours(-1), null, Now, "IR");
        var usdRevision = CampaignContractRevision.CreateDraft(Guid.NewGuid(), usdCampaign.CampaignId, 1,
            usdCampaign.Name, a.SellerId, "IR", "USD", usdCampaign.EffectiveFrom, null, null, fingerprint, Now);
        usdRevision.TransitionTo("confirmed", Now);
        usdRevision.TransitionTo("published", Now);
        usdRevision.TransitionTo("active", Now);
        var usdVersion = Guid.NewGuid();
        var usdRoot = PromotionConditionNode.CreateGroup(Guid.NewGuid(), usdVersion, null, 0, "all", Now);
        db.AddRange(usdCampaign, usdRevision, new EligibilityHeader
        {
            RevisionId = usdRevision.RevisionId, TermsFingerprint = fingerprint, RuleCount = 1,
            Audience = JsonSerializer.Serialize(new { Format = 1, Definition = (string?)null, Sets = Array.Empty<object>() })
        }, new EligibilityRule
        {
            RevisionId = usdRevision.RevisionId, PromotionId = Guid.NewGuid(), PromotionVersionId = usdVersion, VersionNumber = 1,
            Payload = JsonSerializer.Serialize(new
            {
                Format = 1, SellerPartyId = a.SellerId, EffectiveFrom = usdCampaign.EffectiveFrom, Nodes = new[] { usdRoot },
                Sets = Array.Empty<object>(), Quantities = Array.Empty<object>()
            })
        });
        await db.SaveChangesAsync();
        var first = await reader.PrepareDiscoveryBatchAsync([new(Guid.NewGuid(), Facts())], "Marketplace", null, default);
        Assert.NotNull(first);
        Assert.True(Assert.Single(first!.Decisions).Eligible);
        selling.Exclude(Now);
        await db.SaveChangesAsync();
        var second = await reader.PrepareDiscoveryBatchAsync([new(Guid.NewGuid(), Facts() with { Currency = "USD" })],
            "Marketplace", null, default);
        Assert.NotNull(second);
        Assert.True(Assert.Single(second!.Decisions).Eligible);
        var verified = await reader.VerifyPreparedBatchesAsync([first!, second!], default);
        var invalidated = Assert.Single(verified.Single(x => x.Currency == "IRR").Decisions);
        Assert.Null(invalidated.Eligible);
        Assert.Equal("STALE_REVISION", invalidated.Reason);
        Assert.Empty(invalidated.Lines);
        Assert.Empty(invalidated.Purchases);
        Assert.Empty(invalidated.Quantities);
        Assert.Empty(invalidated.SourceVersions);
        Assert.True(Assert.Single(verified.Single(x => x.Currency == "USD").Decisions).Eligible);
        var excluded = Assert.Single(await reader.DiscoverAndReadAsync(Facts(), "Marketplace", null, default));
        Assert.False(excluded.Eligible);
        Assert.Empty(excluded.Lines);
        campaign.AdvanceRevision(campaign.Revision, Now);
        await db.SaveChangesAsync();
        Assert.Empty(await reader.DiscoverAndReadAsync(Facts(), "Marketplace", null, default));
    }

    [Fact]
    public void Duplicate_sibling_order_is_invalid_even_when_both_predicates_match()
    {
        var root = Root();
        var first = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new("cart_quantity", "gte", Value: 1), Now);
        var second = PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
            new("cart_line_count", "gte", Value: 1), Now);
        Assert.Null(CampaignConditionEvaluator.Evaluate(version, [root, first, second], Facts()).Eligible);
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
