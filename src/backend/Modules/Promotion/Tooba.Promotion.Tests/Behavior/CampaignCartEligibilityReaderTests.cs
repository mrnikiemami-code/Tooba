using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Cart.Contracts.Errors;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.Aggregates;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCartEligibilityReaderTests
{
    private static CartEligibilityLine Line(string? currency) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1.25m, currency, null);

    private static CartEligibilitySnapshot Cart(params CartEligibilityLine[] lines) =>
        new(Guid.NewGuid(), 1, Guid.NewGuid(), "IR", SalesChannel.Marketplace, lines);

    [Fact]
    public void Reward_discovery_budget_rejects_the_sentinel_instead_of_returning_a_prefix()
    {
        var budget = new CampaignRewardWorkBudget(new(11, 100));
        budget.ChargeWork(2);
        Assert.Equal(4, budget.BoundedTake(3));
        Assert.Throws<CampaignRewardResourceLimitException>(() => budget.ChargeProduct(4, 3));
        Assert.Equal(9L, budget.RemainingWork);
        budget.ChargeProduct(3, 3);
        Assert.Equal(1, budget.BoundedTake());
        Assert.Throws<CampaignRewardResourceLimitException>(() => budget.ChargeWork(1));
    }

    [Fact]
    public void Currency_partitions_preserve_all_authoritative_lines_and_merchandising_identity()
    {
        var first = Line("IRR");
        var second = Line("USD") with { MerchandisingCampaignId = Guid.NewGuid() };
        var third = Line("IRR");
        var groups = CampaignCartEligibilityReader.Partition(Cart(first, second, third));
        Assert.Equal(2, groups.Count);
        Assert.Equal(new[] { first.LineId, third.LineId }, groups["IRR"].Offers.Select(x => x.LineId));
        var usd = Assert.Single(groups["USD"].Offers);
        Assert.Equal(second.LineId, usd.LineId);
        Assert.Equal(second.MerchandisingCampaignId, usd.MerchandisingCampaignId);
        Assert.Equal(second.Quantity, usd.Quantity);
        Assert.Equal(second.SellerId, usd.SellerId);
    }

    [Fact]
    public void Mixed_bundle_and_offer_partitions_preserve_types_and_reject_cross_type_duplicate_line_ids()
    {
        var offer = Line("IRR");
        var bundle = new CartEligibilityBundleLine(Guid.NewGuid(), new(Guid.NewGuid(), 2),
            offer.SellerId, 3, "USD", new string('a', 64));
        var cart = Cart(offer) with { BundleLines = [bundle] };
        var partitions = CampaignCartEligibilityReader.Partition(cart);
        Assert.Equal(2, partitions.Count);
        Assert.Equal(offer.LineId, Assert.Single(partitions["IRR"].Offers).LineId);
        Assert.Empty(partitions["IRR"].Bundles);
        Assert.Empty(partitions["USD"].Offers);
        Assert.Equal(bundle, Assert.Single(partitions["USD"].Bundles));
        Assert.Throws<SemanticException>(() => CampaignCartEligibilityReader.Partition(
            cart with { BundleLines = [bundle with { LineId = offer.LineId }] }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart,
            cart with { BundleLines = [bundle with { Key = bundle.Key with { BundleRevision = 3 } }] }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart,
            cart with { BundleLines = [bundle with { CompositionFingerprint = new string('b', 64) }] }));
        Assert.True(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { BundleLines = [bundle] }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("irr")]
    public void Missing_or_invalid_currency_is_not_replaced_or_dropped(string? currency)
    {
        var ex = Assert.Throws<SemanticException>(() =>
            CampaignCartEligibilityReader.Partition(Cart(Line("IRR"), Line(currency))));
        Assert.Equal(CartErrorCodes.LineCurrencyMissing, ex.Error.Code);
    }

    [Fact]
    public void Reward_cache_identity_separates_same_ids_in_different_trusted_scopes()
    {
        var connectionA = new ConnectionReference("tenant-db-a");
        var connectionB = new ConnectionReference("tenant-db-b");
        CommerceContext Store(string id, ConnectionReference connection) =>
            new(new EditionContext(ToobaEdition.SingleStore, "test-deployment"),
                new TenantContext(new TenantId(id), TenantStatus.Active, connection, null, null, null, "test.local", null),
                connection, "test");
        var a = Store("tenant-a", connectionA);
        var b = Store("tenant-b", connectionB);
        var market = new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "test-deployment"),
            null, new ConnectionReference("marketplace-db"), "test");
        var builder = new CanonicalCacheKeyBuilder();
        var campaign = Guid.NewGuid();
        var seller = Guid.NewGuid();
        var rule = new EligibilityRuleIdentity(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1);
        CacheKey? Key(CommerceContext scope, Guid owner, string currency = "IRR") =>
            CampaignEligibilitySnapshotReader.TryImmutableKey(rule, campaign, owner, new string('a', 64),
                scope, "IR", currency, "Marketplace", builder, "promotion-reward", "snapshot", 1, 1);
        var key = Key(a, seller);
        Assert.NotNull(key);
        Assert.NotNull(Key(b, seller));
        Assert.NotNull(Key(market, seller));
        Assert.NotEqual(key, Key(b, seller));
        Assert.NotEqual(key, Key(a with { Edition = a.Edition with { DeploymentId = "other-deployment" } }, seller));
        Assert.NotEqual(key, Key(market, seller));
        Assert.NotEqual(key, Key(a, Guid.NewGuid()));
        Assert.NotEqual(key, Key(a, seller, "USD"));
        Assert.NotEqual(key, Key(Store("tenant-a", connectionB), seller));
        Assert.Null(Key(a with { DatabaseConnectionReference = connectionB }, seller));
        Assert.Null(Key(market with { Tenant = a.Tenant }, seller));
    }

    [Fact]
    public void Reward_candidate_must_match_exact_cart_and_authoritative_paid_line()
    {
        var cart = Guid.NewGuid();
        var line = new EligibilityPurchase(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 2m, 10m, 20m, null, PriceId: Guid.NewGuid());
        var decision = new EligibilityDecision(cart, Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid(),
            Guid.NewGuid(), 1, new string('a', 64), true, "MATCH", [line.LineId], [line], [], [],
            CampaignSellerId: line.SellerId, RuleCount: 1);
        var paid = new Dictionary<Guid, EligibilityPurchase> { [line.LineId] = line };
        Assert.True(CampaignRewardSnapshotReader.MatchesPaidCart(cart, decision, paid));
        var platformDecision = decision with { CampaignSellerId = null };
        var none = new HashSet<(Guid Revision, Guid Seller)>();
        Assert.False(CampaignRewardSnapshotReader.HasSellingConsent(platformDecision, true, none));
        Assert.True(CampaignRewardSnapshotReader.HasSellingConsent(platformDecision, false, none));
        Assert.True(CampaignRewardSnapshotReader.HasSellingConsent(decision, true, none));
        Assert.False(CampaignRewardSnapshotReader.HasSellingConsent(platformDecision, true,
            new HashSet<(Guid, Guid)> { (Guid.NewGuid(), line.SellerId), (decision.RevisionId, Guid.NewGuid()) }));
        Assert.True(CampaignRewardSnapshotReader.HasSellingConsent(platformDecision, true,
            new HashSet<(Guid, Guid)> { (decision.RevisionId, line.SellerId) }));
        Assert.False(CampaignRewardSnapshotReader.MatchesPaidCart(Guid.NewGuid(), decision, paid));
        Assert.False(CampaignRewardSnapshotReader.MatchesPaidCart(cart, decision, new Dictionary<Guid, EligibilityPurchase>()));
        Assert.False(CampaignRewardSnapshotReader.MatchesPaidCart(cart,
            decision with { Purchases = [line with { SalePrice = 1m, MerchandiseAmount = 2m }] }, paid));
        Assert.False(CampaignRewardSnapshotReader.MatchesPaidCart(cart,
            decision with { Purchases = [line with { PriceId = Guid.NewGuid() }] }, paid));
        Assert.False(CampaignRewardSnapshotReader.MatchesPaidCart(cart,
            decision with { Purchases = [line with { SellerId = Guid.NewGuid() }] }, paid));
        Assert.False(CampaignRewardSnapshotReader.MatchesPaidCart(cart,
            decision with { Lines = [line.LineId, line.LineId], Purchases = [line, line] }, paid));
    }

    [Fact]
    public void Selling_consent_requires_actual_response_before_deadline_and_exact_role()
    {
        var deadline = DateTimeOffset.UnixEpoch.AddDays(1);
        var selling = PromotionParticipationRoles.Selling;
        Assert.True(CampaignEligibilitySnapshotReader.IsTimelySellingConsent(selling, deadline.AddTicks(-1), deadline));
        Assert.False(CampaignEligibilitySnapshotReader.IsTimelySellingConsent(selling, null, deadline));
        Assert.False(CampaignEligibilitySnapshotReader.IsTimelySellingConsent(selling, deadline, deadline));
        Assert.False(CampaignEligibilitySnapshotReader.IsTimelySellingConsent(selling, deadline.AddTicks(1), deadline));
        Assert.False(CampaignEligibilitySnapshotReader.IsTimelySellingConsent(PromotionParticipationRoles.GiftSupplier, deadline.AddTicks(-1), deadline));
    }

    [Fact]
    public void Reward_query_diagnostic_string_does_not_expose_cart_or_guest_secret()
    {
        var query = new EvaluateCampaignRewardBatchQuery(Guid.NewGuid(), "guest-secret-test");
        Assert.Equal(nameof(EvaluateCampaignRewardBatchQuery), query.ToString());
    }

    [Fact]
    public void Version_owner_currency_or_quantity_change_invalidates_preview()
    {
        var line = Line("IRR");
        var cart = Cart(line);
        Assert.True(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line } }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, null));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = null! }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { BundleLines = null! }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Version = 2 }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { CustomerUserId = Guid.NewGuid() }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line with { Currency = "USD" } } }));
        Assert.False(CampaignCartEligibilityReader.SameSnapshot(cart, cart with { Lines = new[] { line with { Quantity = 3m } } }));
    }
}
