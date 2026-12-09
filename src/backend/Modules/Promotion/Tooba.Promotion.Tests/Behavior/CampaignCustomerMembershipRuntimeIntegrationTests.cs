using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Promotion.Application.Promotions;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.CustomerAudience;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>
/// Runtime integration of the CampaignCustomerMembershipDirectory against the real persisted Promotion
/// tree. Membership is answered by a controlled CustomerAudience owner; the directory decides the
/// campaign audience scope and an unproven buyer is dropped by the owner, never silently widened.
///
/// Schema-1 checkout execution is an intentionally gated architectural dependency: the decision engine
/// only admits schema-0 (legacy) promotions, so the engine-level pins below prove that a schema-1 campaign
/// rule carrying a typed tree is NOT executed — irrelevant of the tree — while the targeting evaluation
/// primitives (CampaignFor / MatchesAsync) are fully exercised and owner-fail-closed on that same rule.
/// </summary>
public sealed class CampaignCustomerMembershipRuntimeIntegrationTests
{
    private static readonly Guid Seller = Guid.Parse("01a030d1-40cb-7000-8abe-6d31739956c5");
    private static readonly Guid Buyer = Guid.Parse("01a030d1-40cb-7000-b000-6d31739956c5");
    private static readonly Guid Level = Guid.Parse("01a030d1-40cb-7000-1000-6d31739956c5");
    private static readonly Guid Group = Guid.Parse("01a030d1-40cb-7000-2000-6d31739956c5");
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Persisted_typed_tree_is_active_and_owner_resolved_but_schema1_execution_stays_gated()
    {
        await using var db = new PromotionDbContext(Db());
        var campaign = Guid.NewGuid();
        var owner = new Owner();
        owner.Set(Level, true);
        owner.Set(Group, false);
        var directory = Directory(db, owner);
        var (rule, _) = await Seed(db, campaign, market: "IR", typed: true);

        Assert.Equal(1, rule.RuleSchemaVersion);
        Assert.Equal(campaign, rule.CampaignId);

        // The runtime source still anchors the surviving tree to its campaign and scope.
        var prepared = await directory.CreateAsync([rule], "IR", Seller, default);
        Assert.NotNull(prepared);
        Assert.Equal(campaign, prepared!.CampaignFor(rule.PromotionId));
        Assert.True(await prepared.MatchesCustomerAsync(campaign, Buyer, Facts(), default));

        // Exclude is evaluated before include: membership of the excluded group drops the buyer.
        owner.Set(Group, true);
        Assert.False(await prepared.MatchesCustomerAsync(campaign, Buyer, Facts(), default));
        owner.Set(Group, false);
        // Include requires the authored membership level.
        owner.Set(Level, false);
        Assert.False(await prepared.MatchesCustomerAsync(campaign, Buyer, Facts(), default));
        owner.Set(Level, true);
        Assert.True(await prepared.MatchesCustomerAsync(campaign, Buyer, Facts(), default));

        // But the evaluation boundary keeps the schema-1 rule inert regardless of the audience answer.
        var result = await PromotionDecisionEngine.EvaluateAsync([rule], Request("IR", Seller, Buyer), Redeemable,
            await directory.CreateAsync([rule], "IR", Seller, default), default);
        Assert.Empty(result.Applied);
        Assert.Equal(0m, result.DiscountAmount);
    }

    [Fact]
    public async Task Schema1_campaign_rule_is_never_even_exposed_to_the_owner_during_evaluation()
    {
        await using var db = new PromotionDbContext(Db());
        var campaign = Guid.NewGuid();
        var owner = new Owner { Outage = true };
        owner.Set(Group, true);
        var directory = Directory(db, owner);
        var (rule, _) = await Seed(db, campaign, market: "IR", typed: true);

        // An owner outage is fail-closed: the targeting primitives surface a typed CampaignValidation.
        var prepared = await directory.CreateAsync([rule], "IR", Seller, default);
        Assert.NotNull(prepared);
        var fault = await Assert.ThrowsAsync<ContractOperationException>(() => prepared!.MatchesCustomerAsync(campaign, Buyer, Facts(), default));
        Assert.Equal(PromotionErrorCodes.CampaignValidation, fault.Code);

        // The decision engine never reaches the audience owner because the schema-1 rule is filtered first,
        // so the same outage cannot leak through evaluation and the result stays empty, not a fault.
        var anonymous = await PromotionDecisionEngine.EvaluateAsync([rule], Request("IR", Seller, Buyer), Redeemable,
            prepared, default);
        Assert.Empty(anonymous.Applied);
        Assert.Equal(0m, anonymous.DiscountAmount);
    }

    [Fact]
    public async Task Typed_campaign_rejects_other_market_and_seller()
    {
        await using var db = new PromotionDbContext(Db());
        var owner = new Owner();
        var directory = Directory(db, owner);
        var (rule, _) = await Seed(db, Guid.NewGuid(), market: "IR", typed: true);
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            directory.CreateAsync([rule], "US", Seller, default));
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            directory.CreateAsync([rule], "IR", Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ContractOperationException>(() =>
            directory.ReadAsync(rule.CampaignId!.Value, "IR", Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Untyped_campaign_rule_and_legacy_schema0_promotion_keep_unconstrained_eligibility()
    {
        await using var db = new PromotionDbContext(Db());
        var campaign = Guid.NewGuid();
        var owner = new Owner();
        var directory = Directory(db, owner);
        var seeded = await Seed(db, campaign, market: "IR", typed: false);

        Assert.Null(seeded.Tree);
        Assert.Null(await directory.CreateAsync([seeded.Rule], "IR", Seller, default));

        // A schema-0 (legacy) promotion carries no campaign identity: the targeting source is a no-op and
        // the engine applies it exactly as before.
        var legacy = PromotionDefinition.Create(Guid.NewGuid(), "legacy", 100, Now.AddDays(-1), null,
            PromotionStackingPolicy.Exclusive, PromotionDiscountKind.PercentageOff, 0.1m, 0m, null, null, null,
            null, null, Seller, null, null, null, null, null, null, null, Now.AddDays(-2));
        legacy.Activate(Now.AddDays(-1));
        db.Add(legacy);
        await db.SaveChangesAsync();

        Assert.Equal(0, legacy.RuleSchemaVersion);
        Assert.Null(await directory.CreateAsync([legacy], "IR", Seller, default));
        var result = await PromotionDecisionEngine.EvaluateAsync([legacy], Request("IR", Seller, Buyer), Redeemable,
            await directory.CreateAsync([legacy], "IR", Seller, default), default);
        Assert.Single(result.Applied);
        Assert.Equal(100_000m, result.DiscountAmount);
    }

    private static CampaignCustomerMembershipDirectory Directory(PromotionDbContext db, Owner owner) =>
        new(db, new UnusedAudienceDirectory(), owner,
            new Edition(new CommerceContext(new(ToobaEdition.Marketplace, "fixture"), null, new ConnectionReference("fixture"), "fixture")),
            new Commerce(new CommerceContext(new(ToobaEdition.Marketplace, "fixture"), null, new ConnectionReference("fixture"), "fixture")),
            new Store(new("IR", "IRR", "web")));

    /// <summary>
    /// Authors a schema-1 campaign rule carrying its CampaignId, the matching CommercialCampaign row and,
    /// when typed, a persisted include(membership_level)/exclude(customer_group) target tree — exactly the
    /// shape authoring would produce for a targeted campaign.
    /// </summary>
    private static async Task<(PromotionDefinition Rule, CampaignCustomerTargetTree? Tree)> Seed(
        PromotionDbContext db, Guid campaign, string? market, bool typed)
    {
        var authoring = CommercialCampaign.CreateDraft(campaign, Seller, "RUNTIME-" + campaign.ToString("N")[..8],
            Now.AddDays(-2), null, Now, market);
        var rule = authoring.CreateRuleDraft(Guid.NewGuid(), "runtime-" + campaign.ToString("N")[..6], Now.AddDays(-2));
        db.Add(authoring);
        db.Add(rule);
        CampaignCustomerTargetTree? tree = null;
        if (typed)
        {
            var include = Guid.NewGuid();
            var exclude = Guid.NewGuid();
            tree = CampaignCustomerTargetTree.Create(campaign, new CampaignCustomerTreeDefinition("selected",
            [
                new(include, null, "include", 0, "group", "all"),
                new(exclude, null, "exclude", 0, "group", "any"),
                new(Level, include, "include", 0, "membership_level", "in"),
                new(Group, exclude, "exclude", 0, "customer_group", "in")
            ]));
            db.Add(tree);
        }

        await db.SaveChangesAsync();
        return (rule, tree);
    }

    private static PromotionEligibilityFacts Facts() =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, Seller, "IR", "Marketplace", "IRR", Buyer, null, 1m, 1_000_000m, null);

    private static PromotionEvaluationRequest Request(string market, Guid seller, Guid? buyer)
    {
        return new(Guid.NewGuid(), Guid.NewGuid(), null, seller, market, "Marketplace", "IRR", 1m, 1_000_000m,
            buyer, null, null, Now);
    }

    private static Task<bool> Redeemable(Guid _, CancellationToken __) => Task.FromResult(true);

    private static DbContextOptions<PromotionDbContext> Db() =>
        new DbContextOptionsBuilder<PromotionDbContext>()
            .UseInMemoryDatabase(DatabaseName).Options;

    private static readonly string DatabaseName = "membership-" + Guid.NewGuid().ToString("N");

    private sealed class Owner : ICustomerAudienceMembershipEligibility
    {
        public Dictionary<Guid, bool> Member { get; } = [];
        public bool Outage { get; set; }
        public void Set(Guid id, bool value) => Member[id] = value;
        public Task<bool?> ProbeAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId, Guid customerUserId,
            CancellationToken token)
        {
            if (Outage) throw new ContractOperationException(CustomerAudienceErrorCodes.Unavailable);
            Assert.Equal("IR", scope.Market);
            Assert.Equal(Seller, scope.SellerPartyId);
            Assert.Equal(Buyer, customerUserId);
            return Task.FromResult<bool?>(Member.TryGetValue(referenceId, out var value) && value);
        }
    }

    private sealed class UnusedAudienceDirectory : ICustomerAudienceDirectory
    {
        public Task<AudienceReferencePage> ListAsync(AudienceScope scope, AudienceReferenceKind kind, bool activeOnly,
            string? search, int page, int pageSize, CancellationToken token) =>
            throw new NotSupportedException("runtime reads the persisted tree");

        public Task<IReadOnlyList<AudienceReference>> ResolveAsync(AudienceScope scope, AudienceReferenceKind kind,
            IReadOnlyList<Guid> ids, bool activeOnly, CancellationToken token) =>
            throw new NotSupportedException("runtime reads the persisted tree");
    }

    private sealed class Edition(CommerceContext context) : ICurrentEdition
    {
        public EditionContext? Current { get; } = context.Edition;
    }

    private sealed class Store(StoreCommerceContext context) : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; } = context;
    }

    private sealed class Commerce(CommerceContext context) : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; } = context;
    }
}
