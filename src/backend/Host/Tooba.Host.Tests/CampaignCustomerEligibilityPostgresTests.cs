using System.Text.Json;
using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.CustomerAudience.Domain.Aggregates;
using Tooba.CustomerAudience.Infrastructure.Directories;
using Tooba.Catalog.Infrastructure.Persistence;
using Tooba.CustomerAudience.Infrastructure.Persistence;
using Tooba.Localization.Infrastructure.Persistence;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Pricing.Infrastructure.Persistence;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;
using Xunit;
using Xunit.Abstractions;

namespace Tooba.Host.Tests;

/// <summary>
/// B07: the real eligibility as assembled by Host DI — the campaign-owned persisted tree read by the
/// real Promotion directory and the real CustomerAudience owner probe over persisted membership rows.
/// One hosted composition per edition; no population enumeration, no schema-1 economic execution.
/// </summary>
[Collection("PostgresSerial")]
public sealed class CampaignCustomerEligibilityPostgresTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Typed_eligibility_uses_the_real_tree_and_owner_membership_in_both_editions(bool marketplace)
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S08_HTTP_OPT_IN") != "CONFIRMED_DEV",
            "Requires explicit existing DEV fixture opt-in.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var dbName = marketplace ? "tooba_marketplace" : "tooba_alpha";
        var connection = await VerifyTargetAsync(dbName);
        var market = Env("TOOBA_S08_HTTP_MARKET");
        Assert.True(market.Length <= 16 && market == market.Trim());
        var otherMarket = market == "IR" ? "TR" : "IR";
        var tenant = marketplace ? null : "store-alpha";
        var seller = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var tag = "S08B-E" + Guid.NewGuid().ToString("N")[..8];
        var now = DateTimeOffset.UtcNow;

        var typedCampaign = Guid.NewGuid();
        var untypedCampaign = Guid.NewGuid();
        var typedRule = Guid.NewGuid();
        var untypedRule = Guid.NewGuid();
        var includeRoot = Guid.NewGuid();
        var excludeRoot = Guid.NewGuid();
        var directCriterion = Guid.NewGuid();
        var level = Guid.NewGuid();
        var group = Guid.NewGuid();
        var includeSet = Guid.NewGuid();
        var buyer = Guid.NewGuid();
        var excludedBuyer = Guid.NewGuid();
        var bystander = Guid.NewGuid();
        var foreignPartyId = Guid.NewGuid();

        await using var factory = new EligibilityFactory(marketplace, connection);
        var journal = Path.Combine(Path.GetTempPath(), "tooba-s08b-eligibility-" + dbName + ".json");
        Assert.False(File.Exists(journal), "Prior fixture journal exists; recover only these exact IDs first.");
        var publish = new
        {
            dbName, market, seller, actor,
            typedCampaign, untypedCampaign, typedRule, untypedRule, includeSet,
            trees = new[] { typedCampaign },
            masters = new[] { level, group },
            customers = new[] { buyer, excludedBuyer, bystander }
        };
        await using (var file = new FileStream(journal, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            await JsonSerializer.SerializeAsync(file, publish);
            await file.FlushAsync();
            file.Flush(true);
        }
        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var provider = scope.ServiceProvider;
            // The same trusted context a Host evaluation scope receives.
            provider.GetRequiredService<ICommerceContextAssigner>().Assign(marketplace
                ? new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "s08b-eligibility"), null,
                    new ConnectionReference("marketplace"), "s08b-eligibility")
                : OutboxTestContextFactory.SingleStore("store-alpha", "tenant-alpha", "s08b-eligibility"));
            provider.GetRequiredService<IStoreCommerceContextAssigner>().Assign(
                new StoreCommerceContext(market, "IRR", "Marketplace") { AllowedMarkets = [market] });

            Guid defaultLanguage;
            await using (var locale = Db<LocalizationDbContext>(connection, LocalizationDbContext.Schema, x => new(x)))
                defaultLanguage = await locale.Languages.Where(x => x.IsActive && x.IsDefault).Select(x => x.LanguageId).SingleAsync();

            var audienceScope = marketplace ? new AudienceScope(null, market, seller) : new AudienceScope(tenant, market, null);
            var audience = provider.GetRequiredService<CustomerAudienceDbContext>();
            var levelMaster = AudienceMaster.Create(level, audienceScope, AudienceReferenceKind.MembershipLevel,
                tag + "L", [new(defaultLanguage, tag + " level")], now);
            var groupMaster = AudienceMaster.Create(group, audienceScope, AudienceReferenceKind.CustomerGroup,
                tag + "G", [new(defaultLanguage, tag + " group")], now);
            audience.Masters.AddRange(levelMaster, groupMaster);
            // Persisted membership: buyer/bystander hold the level; excludedBuyer additionally holds the group.
            // One customer state per buyer; both kinds hang off the same state row.
            var states = new Dictionary<Guid, AudienceCustomerState>();
            foreach (var member in new[] { buyer, bystander, excludedBuyer })
            {
                var state = AudienceCustomerState.Create(audienceScope, member);
                state.Advance(0);
                states[member] = state;
                audience.Add(state);
                audience.Add(AudienceAssignmentPeriod.Start(Guid.NewGuid(), state, levelMaster, actor, now));
            }
            audience.Add(AudienceAssignmentPeriod.Start(Guid.NewGuid(), states[excludedBuyer], groupMaster, actor, now));
            await audience.SaveChangesAsync();

            var promotion = provider.GetRequiredService<PromotionDbContext>();
            var typed = CommercialCampaign.CreateDraft(typedCampaign, seller, tag + "-T", now.AddDays(-2), null, now, market);
            var typedDefinition = typed.CreateRuleDraft(typedRule, tag + "-TR", now.AddDays(-2));
            var untyped = CommercialCampaign.CreateDraft(untypedCampaign, seller, tag + "-U", now.AddDays(-2), null, now, market);
            var untypedDefinition = untyped.CreateRuleDraft(untypedRule, tag + "-UR", now.AddDays(-2));
            // Direct customers live only in the committed selection set, never in the tree.
            var set = CampaignCustomerSelectionSet.Create(includeSet, typed, "include", directCriterion, now);
            set.ApplyCommittedDelta(1, added: 2, removed: 0);
            static CampaignCustomerTreeDefinition Definition(
                IEnumerable<(Guid Id, Guid? Parent, string Side, int Order, string Kind, string Op)> nodes) =>
                new("selected", nodes.Select(n => new CampaignCustomerTreeNode(n.Id, n.Parent, n.Side, n.Order, n.Kind, n.Op)).ToArray());
            var originalDefinition = Definition([
                (includeRoot, null, "include", 0, "group", "all"),
                (excludeRoot, null, "exclude", 0, "group", "any"),
                (directCriterion, includeRoot, "include", 0, "direct_customer", "in"),
                (level, includeRoot, "include", 1, "membership_level", "in"),
                (group, excludeRoot, "exclude", 0, "customer_group", "in")]);
            var authored = CampaignCustomerTargetTree.Create(typedCampaign, originalDefinition);
            promotion.Add(typed); promotion.Add(typedDefinition); promotion.Add(untyped); promotion.Add(untypedDefinition);
            promotion.Add(set);
            promotion.Add(CampaignCustomerSelectionMember.Create(set, buyer));
            promotion.Add(CampaignCustomerSelectionMember.Create(set, excludedBuyer));
            promotion.Add(authored);
            await promotion.SaveChangesAsync();

            var eligibilityFactory = provider.GetRequiredService<ICampaignCustomerEligibilityFactory>();
            PromotionEligibilityFacts Facts(Guid customerParty = default) => new(Guid.NewGuid(), Guid.NewGuid(), null,
                seller, market, "Marketplace", "IRR", customerParty == default ? foreignPartyId : customerParty,
                null, 1m, 1_000_000m, null);

            // Schema-0 regression: an untyped campaign with no authored tree keeps eligibility unchanged (null policy).
            Assert.Null(await eligibilityFactory.CreateAsync([untypedDefinition], market, seller, CancellationToken.None));

            var policy = await eligibilityFactory.CreateAsync([typedDefinition], market, seller, CancellationToken.None);
            Assert.NotNull(policy);
            Assert.Equal(typedCampaign, policy!.CampaignFor(typedRule));

            var control = factory.Control;
            var before = control.Probes;
            // Eligible: the level is held, the direct set contains the trusted CustomerUserId, no exclusion applies.
            Assert.True(await policy.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));
            // One buyer, one probe per typed leaf: the level and the group. No population is enumerated.
            Assert.Equal(2, control.Probes - before);
            Assert.Equal(new[] { level, group }.OrderBy(x => x), control.ProbedReferences.Distinct().OrderBy(x => x));
            Assert.All(control.ProbedBuyers.Distinct(), id => Assert.Equal(buyer, id));
            // Exclusion has priority over an otherwise satisfied include side.
            Assert.False(await policy.MatchesCustomerAsync(typedCampaign, excludedBuyer, Facts(), CancellationToken.None));
            // The include root is "all": the level alone is not sufficient without the direct membership.
            Assert.False(await policy.MatchesCustomerAsync(typedCampaign, bystander, Facts(), CancellationToken.None));
            // A Party ID substituted for the trusted CustomerUserId cannot prove membership.
            Assert.False(await policy.MatchesCustomerAsync(typedCampaign, foreignPartyId, Facts(), CancellationToken.None));

            // The economic Party-ID path stays gated for typed campaigns (schema-1 activation is out of scope).
            var gated = await Assert.ThrowsAsync<ContractOperationException>(() =>
                policy.MatchesAsync(typedCampaign, Facts(buyer), CancellationToken.None));
            Assert.Equal(PromotionErrorCodes.CampaignValidation, gated.Code);

            // The real owner outage fails closed as a typed fault, never as a silent match.
            control.Fault = true;
            try
            {
                var outage = await Assert.ThrowsAsync<ContractOperationException>(() =>
                    policy.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));
                Assert.Equal(PromotionErrorCodes.CampaignValidation, outage.Code);
            }
            finally { control.Fault = false; }

            // Wrong trusted market or seller cannot re-scope the persisted campaign.
            await Assert.ThrowsAsync<ContractOperationException>(() =>
                eligibilityFactory.CreateAsync([typedDefinition], otherMarket, seller, CancellationToken.None));
            await Assert.ThrowsAsync<ContractOperationException>(() =>
                eligibilityFactory.CreateAsync([typedDefinition], market, Guid.NewGuid(), CancellationToken.None));

            // A negative exclusion leaf over an unknown reference must not widen eligibility.
            var unknownNegative = Guid.NewGuid();
            authored.Replace(Definition([
                (includeRoot, null, "include", 0, "group", "all"),
                (excludeRoot, null, "exclude", 0, "group", "any"),
                (directCriterion, includeRoot, "include", 0, "direct_customer", "in"),
                (level, includeRoot, "include", 1, "membership_level", "in"),
                (unknownNegative, excludeRoot, "exclude", 0, "customer_group", "not_in")]));
            await promotion.SaveChangesAsync();
            var negativePolicy = await eligibilityFactory.CreateAsync([typedDefinition], market, seller, CancellationToken.None);
            Assert.False(await negativePolicy!.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));

            // Restore the authored tree: a retired include reference stops admitting anyone.
            authored.Replace(originalDefinition);
            await promotion.SaveChangesAsync();
            var master = await audience.Masters.SingleAsync(x => x.Id == level);
            master.Retire(1, DateTimeOffset.UtcNow);
            await audience.SaveChangesAsync();
            var retiredPolicy = await eligibilityFactory.CreateAsync([typedDefinition], market, seller, CancellationToken.None);
            Assert.False(await retiredPolicy!.MatchesCustomerAsync(typedCampaign, buyer, Facts(), CancellationToken.None));
            output.WriteLine("Real owner probe, exclusion priority, negative/retired fail-closed, wrong scope and outage verified.");
        }
        finally
        {
            var errors = new List<Exception>();
            async Task Clean(Func<Task> work) { try { await work(); } catch (Exception ex) { errors.Add(ex); } }
            await Clean(async () =>
            {
                await using var db = Db<PromotionDbContext>(connection, PromotionDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                Guid[] campaigns = [typedCampaign, untypedCampaign], rules = [typedRule, untypedRule];
                await db.Set<CampaignCustomerSelectionMember>().Where(x => x.SelectionSetId == includeSet).ExecuteDeleteAsync();
                await db.Set<CampaignCustomerSelectionSet>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
                await db.Set<CampaignCustomerTargetTree>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
                await db.Promotions.Where(x => rules.Contains(x.PromotionId)).ExecuteDeleteAsync();
                await db.Set<CommercialCampaign>().Where(x => campaigns.Contains(x.CampaignId)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Set<CommercialCampaign>().AnyAsync(x => campaigns.Contains(x.CampaignId)));
            });
            await Clean(async () =>
            {
                await using var db = Db<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema, x => new(x));
                await using var tx = await db.Database.BeginTransactionAsync();
                Guid[] masters = [level, group], customers = [buyer, excludedBuyer, bystander];
                await db.Set<AudienceAssignmentPeriod>().Where(x => masters.Contains(x.ReferenceId)).ExecuteDeleteAsync();
                await db.Set<AudienceCustomerState>().Where(x => customers.Contains(x.CustomerUserId)).ExecuteDeleteAsync();
                await db.Set<AudienceMasterLabel>().Where(x => masters.Contains(x.MasterId)).ExecuteDeleteAsync();
                await db.Masters.Where(x => masters.Contains(x.Id)).ExecuteDeleteAsync();
                await tx.CommitAsync();
                Assert.False(await db.Masters.AnyAsync(x => masters.Contains(x.Id)));
                Assert.False(await db.Set<AudienceAssignmentPeriod>().AnyAsync(x => masters.Contains(x.ReferenceId)));
            });
            if (errors.Count != 0) throw new AggregateException("Fixture cleanup incomplete; journal retained.", errors);
            File.Delete(journal);
            output.WriteLine("Independent eligibility fixture cleanup verified.");
        }
    }


    // S12 specifically exercises the frozen snapshot reader through the real cart/card adapter
    // and the real batched CustomerAudience owner. Unlike S08 this is not the old tree reader.
    // All generated rows are uncommitted and rolled back together. Alpha reads existing
    // owner-approved Offers; Marketplace creates 40 synthetic published catalog/offer/price
    // rows inside the same rollback-only transaction, leaving committed data untouched.
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task S12_Dynamic_audience_at_500k_uses_real_Postgres_and_card_reader(bool marketplace)
    {
        Skip.If(Environment.GetEnvironmentVariable("TOOBA_S12_POSTGRES_OPT_IN") != "CONFIRMED_DEV",
            "Requires owner-approved rollback-only S12 DEV fixture.");
        Assert.Equal("1", Environment.GetEnvironmentVariable("TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP"));
        Assert.NotEqual("1", Environment.GetEnvironmentVariable("TOOBA_DUAL_EDITION_SWITCH"));
        var dbName = marketplace ? "tooba_marketplace" : "tooba_alpha";
        var connection = await VerifyTargetAsync(dbName);
        var market = Env("TOOBA_S08_HTTP_MARKET");
        static Guid FixtureId(long value) => Guid.Parse($"5a120000-0000-4000-8000-{value:x12}");
        var offers = marketplace
            ? Enumerable.Range(0, 40).Select(i => FixtureId(420000000000L + i)).ToArray()
            : Env("TOOBA_S12_ALPHA_OFFER_IDS").Split(',', StringSplitOptions.TrimEntries).Select(Guid.Parse).ToArray();
        Assert.InRange(offers.Length, 1, 40);
        Assert.DoesNotContain(Guid.Empty, offers);
        Assert.Equal(offers.Length, offers.Distinct().Count());
        if (marketplace) Assert.Equal(40, offers.Length);
        var productId = FixtureId(400100000000L);
        var variants = Enumerable.Range(0, 40).Select(i => FixtureId(410000000000L + i)).ToArray();
        var priceIds = Enumerable.Range(0, 40).Select(i => FixtureId(430000000000L + i)).ToArray();

        await using var factory = new EligibilityFactory(marketplace, connection);
        await using var scope = factory.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ICommerceContextAssigner>().Assign(marketplace
            ? new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "s12-eligibility"), null,
                new ConnectionReference("marketplace"), "s12-eligibility")
            : OutboxTestContextFactory.SingleStore("store-alpha", "tenant-alpha", "s12-eligibility"));
        provider.GetRequiredService<IStoreCommerceContextAssigner>().Assign(
            new StoreCommerceContext(market, "IRR", "Marketplace") { AllowedMarkets = [market] });

        Guid seller;
        if (marketplace)
        {
            seller = Guid.NewGuid();
            Assert.NotEqual(Guid.Empty, seller);
        }
        else
        {
            var identities = await provider.GetRequiredService<IOfferLookupGateway>().FindOffersBatchAsync(offers, default);
            Assert.Equal(offers.Length, identities.Count);
            seller = identities[offers[0]].SellerPartyId;
            Assert.NotEqual(Guid.Empty, seller);
            Assert.All(offers, id => Assert.Equal(seller, identities[id].SellerPartyId));
        }
        var groupId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var buyer = Guid.NewGuid();
        var nonmember = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var seed = groupId.ToString("N");
        var now = DateTimeOffset.UtcNow;
        var from = now.AddDays(-1);
        var tenantKey = marketplace ? "" : "store-alpha";
        var sellerKey = marketplace ? seller : Guid.Empty;
        var audienceScope = new AudienceScope(marketplace ? null : tenantKey, market, marketplace ? seller : null);

        Guid language;
        await using (var locale = Db<LocalizationDbContext>(connection, LocalizationDbContext.Schema, x => new(x)))
            language = await locale.Languages.Where(x => x.IsActive && x.IsDefault).Select(x => x.LanguageId).SingleAsync();

        var promotion = provider.GetRequiredService<PromotionDbContext>();
        var audience = provider.GetRequiredService<CustomerAudienceDbContext>();
        OfferDbContext? offerDb = marketplace ? provider.GetRequiredService<OfferDbContext>() : null;
        CatalogDbContext? catalogDb = marketplace ? provider.GetRequiredService<CatalogDbContext>() : null;
        PricingDbContext? pricingDb = marketplace ? provider.GetRequiredService<PricingDbContext>() : null;
        using var observed = new S12SqlCapture(promotion, audience);
        // Same verified physical DEV connection and transaction for the fixture owners.
        // Marketplace cards read a synthetic published catalog/offer/price fixture inside
        // this rollback-only transaction; no committed owner row is changed.
        var fixtureConnection = promotion.Database.GetDbConnection();
        audience.Database.SetDbConnection(fixtureConnection, contextOwnsConnection: false);
        if (offerDb is not null) offerDb.Database.SetDbConnection(fixtureConnection, contextOwnsConnection: false);
        if (catalogDb is not null) catalogDb.Database.SetDbConnection(fixtureConnection, contextOwnsConnection: false);
        if (pricingDb is not null) pricingDb.Database.SetDbConnection(fixtureConnection, contextOwnsConnection: false);
        await using (var tx = await promotion.Database.BeginTransactionAsync())
        {
            await audience.Database.UseTransactionAsync(tx.GetDbTransaction());
            if (offerDb is not null) await offerDb.Database.UseTransactionAsync(tx.GetDbTransaction());
            if (catalogDb is not null) await catalogDb.Database.UseTransactionAsync(tx.GetDbTransaction());
            if (pricingDb is not null) await pricingDb.Database.UseTransactionAsync(tx.GetDbTransaction());
            try
            {
                if (marketplace)
                {
                    Assert.Equal(1, await promotion.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO catalog.products
                            (product_id, kind, status, created_at, updated_at)
                        VALUES ({productId}, 'PhysicalGood', 'Published', {now}, {now})
                        """));
                    for (var index = 0; index < offers.Length; index++)
                    {
                        var variantId = variants[index];
                        var offerId = offers[index];
                        var priceId = priceIds[index];
                        var variantFingerprint = "s12-" + productId.ToString("N") + ":" + index;
                        var sku = "S12-" + offerId.ToString("N");
                        Assert.Equal(1, await promotion.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT INTO catalog.variants
                                (variant_id, product_id, combination_fingerprint, status, created_at, updated_at)
                            VALUES ({variantId}, {productId}, {variantFingerprint}, 'Published', {now}, {now})
                            """));
                        Assert.Equal(1, await promotion.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT INTO offer.offers
                                (offer_id, catalog_variant_id, seller_party_id, seller_sku, status, channel, created_at, updated_at, sale_capable, gift_capable)
                            VALUES ({offerId}, {variantId}, {seller}, {sku}, 'Active', 'Marketplace', {now}, {now}, true, false)
                            """));
                        Assert.Equal(1, await promotion.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT INTO pricing.prices
                                (price_id, offer_id, market, channel, currency, amount, valid_from, valid_to, status, qualifier_kind, qualifier_key, created_at, updated_at)
                            VALUES ({priceId}, {offerId}, {market}, 'Marketplace', 'IRR', {1_000_000m}, {from}, NULL, 'Active', 'Base', NULL, {now}, {now})
                            """));
                    }
                    var identities = await provider.GetRequiredService<IOfferLookupGateway>().FindOffersBatchAsync(offers, default);
                    Assert.Equal(offers.Length, identities.Count);
                    Assert.All(offers, id => Assert.Equal(seller, identities[id].SellerPartyId));
                }
                var master = AudienceMaster.Create(groupId, audienceScope, AudienceReferenceKind.CustomerGroup,
                    "S12-" + seed, [new(language, "S12 test group")], now);
                audience.Masters.Add(master);
                await audience.SaveChangesAsync();

                // Real PostgreSQL rows, not an advertised count or an in-memory stub. The UUIDs and
                // group are isolated to this transaction; no customer identity table is modified.
                const int population = 500_000;
                var states = await audience.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO customer_audience.audience_customer_states
                        (tenant_key, market, seller_key, customer_user_id, revision)
                    SELECT {tenantKey}, {market}, {sellerKey}, members.id, 1
                    FROM (SELECT {buyer}::uuid AS id
                        UNION ALL SELECT md5({seed} || ':' || n::text)::uuid
                        FROM generate_series(1, {population - 1}) AS n) AS members
                    """);
                Assert.Equal(population, states);
                var periods = await audience.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO customer_audience.audience_assignment_periods
                        (id, tenant_key, market, seller_key, customer_user_id, reference_id, kind, "from", assigned_by)
                    SELECT md5({seed} || ':period:' || members.id::text)::uuid,
                        {tenantKey}, {market}, {sellerKey}, members.id, {groupId}, 2, {from}, {actor}
                    FROM (SELECT {buyer}::uuid AS id
                        UNION ALL SELECT md5({seed} || ':' || n::text)::uuid
                        FROM generate_series(1, {population - 1}) AS n) AS members
                    """);
                Assert.Equal(population, periods);
                Assert.Equal(population, await audience.Set<AudienceAssignmentPeriod>()
                    .CountAsync(p => p.ReferenceId == groupId && p.To == null));

                // A test-only frozen seller-owned revision; the real platform publish gate is untouched.
                var name = "S12-" + seed;
                var campaign = CommercialCampaign.CreateDraft(campaignId, seller, name, from, null, from, market);
                var rule = campaign.CreateRuleDraft(Guid.NewGuid(), name, from);
                var version = PromotionVersion.CreateDraft(Guid.NewGuid(), rule.PromotionId, 1, from);
                var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version.PromotionVersionId, null, 0, "all", from);
                var leaf = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version.PromotionVersionId, root, 0,
                    "offer_id", "in", false, from);
                leaf.ApplyMembershipDelta(offers.Length, 0);
                var selection = PromotionConditionSelectionSet.Create(Guid.NewGuid(), leaf, from);
                var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(campaignId.ToByteArray())).ToLowerInvariant();
                var revision = CampaignContractRevision.CreateDraft(revisionId, campaignId, 1, name, seller, market,
                    "IRR", from, null, null, fingerprint, from);
                var includeRoot = Guid.NewGuid();
                var target = CampaignCustomerTargetTree.Create(campaignId, new CampaignCustomerTreeDefinition("selected", [
                    new(includeRoot, null, "include", 0, "group", "all"),
                    new(Guid.NewGuid(), null, "exclude", 0, "group", "any"),
                    new(groupId, includeRoot, "include", 0, "customer_group", "in")]));
                promotion.AddRange(campaign, rule, version, root, leaf, selection, revision, target);
                promotion.AddRange(offers.Select(id => PromotionConditionMember.Create(selection, id)));
                await promotion.SaveChangesAsync();
                revision.TransitionTo("confirmed", from);
                await promotion.SaveChangesAsync();
                revision.TransitionTo("published", from);
                await promotion.SaveChangesAsync();
                revision.TransitionTo("active", from);
                await promotion.SaveChangesAsync();
                var frozenAudience = JsonSerializer.Serialize(new
                {
                    Format = 1, Definition = target.DefinitionJson, Sets = Array.Empty<object>()
                });
                var frozenRule = JsonSerializer.Serialize(new
                {
                    Format = 1, SellerPartyId = seller, Market = market, Currency = "IRR", SalesChannel = "Marketplace",
                    EffectiveFrom = from, Nodes = new[] { root, leaf }, Sets = new[] { selection }, Quantities = Array.Empty<object>()
                });
                // Snapshot rows are internal to Promotion, so the Host test seeds the fixture with
                // parameterized inserts rather than adding an internal visibility or public API.
                Assert.Equal(1, await promotion.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO promotion.eligibility_headers
                        (revision_id, terms_fingerprint, audience, rule_count, requires_purchase_key)
                    VALUES ({revisionId}, {fingerprint}, CAST({frozenAudience} AS jsonb), 1, true)
                    """));
                Assert.Equal(1, await promotion.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO promotion.eligibility_rules
                        (revision_id, promotion_id, promotion_version_id, version_number, payload)
                    VALUES ({revisionId}, {rule.PromotionId}, {version.PromotionVersionId}, 1, CAST({frozenRule} AS jsonb))
                    """));
                Assert.Equal(offers.Length, await promotion.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO promotion.eligibility_members (revision_id, kind, selection_set_id, reference_id)
                    SELECT {revisionId}, 'condition', selection_set_id, reference_id
                    FROM promotion.promotion_condition_members WHERE selection_set_id = {selection.SelectionSetId}
                    """));

                var read = provider.GetRequiredService<ICampaignCartEligibilityReader>();
                async Task<(int Promotion, int Audience)> Check(Guid customer, bool? expected, Guid[] requested)
                {
                    observed.Reset();
                    var started = Stopwatch.StartNew();
                    var result = await read.ReadCardsAsync(requested, customer, default);
                    Assert.Equal(requested, result.Cards.Select(c => c.OfferId));
                    foreach (var card in result.Cards)
                    {
                        Assert.Null(card.Reason);
                        var decision = Assert.Single(card.Decisions.Where(d => d.RevisionId == revisionId));
                        Assert.Equal(expected, decision.Eligible);
                        Assert.Equal(version.PromotionVersionId, decision.VersionId);
                        Assert.Empty(decision.Purchases); // cards are not economic purchase lines
                    }
                    output.WriteLine($"S12 {dbName}: {requested.Length} cards, result={expected?.ToString() ?? "UNKNOWN"}, {started.ElapsedMilliseconds} ms; Promotion={observed.PromotionCount}, Audience={observed.AudienceCount} SQL commands.");
                    return (observed.PromotionCount, observed.AudienceCount);
                }

                await Check(buyer, true, [offers[0]]); // cold
                var single = await Check(buyer, true, [offers[0]]); // warm
                Assert.True(single.Promotion > 0 && single.Audience > 0);
                var batch = await Check(buyer, true, offers);
                Assert.Equal(single.Audience, batch.Audience);
                Assert.True(batch.Promotion <= single.Promotion);
                if (offers.Length != 40)
                    output.WriteLine("S12 40-card bound NOT_RUN: fewer than 40 authorized Offer references.");
                // Explain the exact EF statements actually executed, with their bound parameters,
                // inside the same fixture transaction. No fabricated example SQL or global ANALYZE.
                await observed.ExplainAsync((NpgsqlConnection)promotion.Database.GetDbConnection(),
                    (NpgsqlTransaction)tx.GetDbTransaction(), output);
                await Check(nonmember, false, [offers[0]]);
                var membership = await audience.Set<AudienceAssignmentPeriod>()
                    .SingleAsync(p => p.ReferenceId == groupId && p.CustomerUserId == buyer && p.To == null);
                membership.End(actor, now);
                await audience.SaveChangesAsync();
                await Check(buyer, false, [offers[0]]);
                master.Retire(1, now);
                await audience.SaveChangesAsync();
                await Check(buyer, null, [offers[0]]);
            }
            finally
            {
                // Never commit generated customers, active snapshot, membership or synthetic cards.
                // Roll back on the owning connection even when an assertion failed.
                try { await tx.RollbackAsync(); }
                finally
                {
                    await audience.Database.UseTransactionAsync(null);
                    if (offerDb is not null) await offerDb.Database.UseTransactionAsync(null);
                    if (catalogDb is not null) await catalogDb.Database.UseTransactionAsync(null);
                    if (pricingDb is not null) await pricingDb.Database.UseTransactionAsync(null);
                }
            }
        }
        // Independent connections verify rollback, not EF tracked state.
        await using var verifyAudience = Db<CustomerAudienceDbContext>(connection, CustomerAudienceDbContext.Schema, x => new(x));
        await using var verifyPromotion = Db<PromotionDbContext>(connection, PromotionDbContext.Schema, x => new(x));
        Assert.False(await verifyAudience.Masters.AnyAsync(x => x.Id == groupId));
        Assert.False(await verifyAudience.Set<AudienceAssignmentPeriod>().AnyAsync(x => x.ReferenceId == groupId));
        Assert.False(await verifyPromotion.Set<CommercialCampaign>().AnyAsync(x => x.CampaignId == campaignId));
        Assert.False(await verifyPromotion.Set<CampaignContractRevision>().AnyAsync(x => x.RevisionId == revisionId));
        if (marketplace)
        {
            await using var verifyOffer = Db<OfferDbContext>(connection, OfferDbContext.Schema, x => new(x));
            await using var verifyCatalog = Db<CatalogDbContext>(connection, CatalogDbContext.Schema, x => new(x));
            await using var verifyPricing = Db<PricingDbContext>(connection, PricingDbContext.Schema, x => new(x));
            Assert.False(await verifyOffer.Offers.AnyAsync(x => offers.Contains(x.OfferId)));
            Assert.False(await verifyCatalog.Products.AnyAsync(x => x.ProductId == productId));
            Assert.False(await verifyCatalog.Variants.AnyAsync(x => variants.Contains(x.VariantId)));
            Assert.False(await verifyPricing.Prices.AnyAsync(x => priceIds.Contains(x.PriceId)));
            await using var fenceConnection = new NpgsqlConnection(connection);
            await fenceConnection.OpenAsync();
            await using var fence = new NpgsqlCommand(
                "SELECT count(*)::int FROM offer.reference_fences WHERE offer_id = ANY(@ids)", fenceConnection);
            fence.Parameters.Add(new NpgsqlParameter("ids", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid)
                { Value = offers });
            Assert.Equal(0, (int)(await fence.ExecuteScalarAsync())!);
        }
        output.WriteLine($"S12 {dbName}: 500000 real dynamic assignments; verified fixture rollback.");
    }


    // Observe only the two scoped EF contexts in the S12 fixture. No application logging,
    // configuration changes, or interception of unrelated Host/owner commands.
    private sealed class S12SqlCapture : IObserver<DiagnosticListener>,
        IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly DbContext promotion;
        private readonly DbContext audience;
        private readonly IDisposable all;
        private readonly List<IDisposable> listeners = [];
        private readonly Dictionary<string, NpgsqlParameter[]> statements = new();
        public int PromotionCount { get; private set; }
        public int AudienceCount { get; private set; }

        public S12SqlCapture(DbContext promotion, DbContext audience)
        {
            this.promotion = promotion;
            this.audience = audience;
            all = DiagnosticListener.AllListeners.Subscribe(this);
        }

        public void Reset()
        {
            PromotionCount = 0;
            AudienceCount = 0;
            statements.Clear();
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.EntityFrameworkCore")
                listeners.Add(listener.Subscribe(this));
        }

        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Value is not CommandExecutedEventData executed) return;
            if (ReferenceEquals(executed.Context, promotion)) PromotionCount++;
            else if (ReferenceEquals(executed.Context, audience)) AudienceCount++;
            else return;

            if (executed.Command is not NpgsqlCommand command
                || !command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                || !(command.CommandText.Contains("eligibility_members", StringComparison.Ordinal)
                    || command.CommandText.Contains("audience_assignment_periods", StringComparison.Ordinal))) return;
            statements.TryAdd(command.CommandText, command.Parameters.Cast<NpgsqlParameter>()
                .Select(p => new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value }).ToArray());
        }

        public async Task ExplainAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, ITestOutputHelper output)
        {
            Assert.Contains(statements.Keys, sql => sql.Contains("audience_assignment_periods", StringComparison.Ordinal));
            Assert.Contains(statements.Keys, sql => sql.Contains("eligibility_members", StringComparison.Ordinal));
            foreach (var (sql, parameters) in statements)
            {
                await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS) " + sql, connection, transaction);
                explain.Parameters.AddRange(parameters);
                await using var rows = await explain.ExecuteReaderAsync();
                while (await rows.ReadAsync()) output.WriteLine(rows.GetString(0));
            }
        }

        public void OnCompleted() { }
        public void OnError(Exception error) { }
        public void Dispose()
        {
            all.Dispose();
            foreach (var listener in listeners) listener.Dispose();
        }
    }

    private static T Db<T>(string connection, string schema, Func<DbContextOptions<T>, T> create) where T : DbContext
    {
        var builder = new DbContextOptionsBuilder<T>();
        ToobaNpgsql.ConfigureModuleContext(builder, connection, schema, typeof(T));
        return create(builder.Options);
    }

    private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value :
        throw new InvalidOperationException("Missing explicit DEV setting: " + name);

    private static async Task<string> VerifyTargetAsync(string database)
    {
        var prefix = database == "tooba_alpha" ? "TOOBA_S06_AUTH_ALPHA" : "TOOBA_S06_AUTH_MARKETPLACE";
        var cs = new NpgsqlConnectionStringBuilder(Env(prefix + "_CONNECTION"));
        Assert.Equal(database, cs.Database);
        Assert.Equal(int.Parse(Env("TOOBA_S06_AUTH_PG_PORT")), cs.Port);
        Assert.True(cs.Host is "127.0.0.1" or "localhost" or "::1");
        cs.Pooling = false; cs.ApplicationName = "tooba-s08b-eligibility-fixture";
        await using var connection = new NpgsqlConnection(cs.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT current_database(), current_setting('transaction_read_only'), system_identifier::text FROM pg_control_system()", connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(database, reader.GetString(0)); Assert.Equal("off", reader.GetString(1));
        Assert.Equal(Env("TOOBA_S06_AUTH_PG_SYSTEM_ID"), reader.GetString(2));
        return cs.ConnectionString;
    }

    /// <summary>Test-only observer over the real owner probe; state is shared across scopes via the host.</summary>
    public sealed class EligibilityControl
    {
        public volatile bool Fault;
        public int Probes;
        public List<Guid> ProbedReferences { get; } = [];
        public List<Guid> ProbedBuyers { get; } = [];
    }

    private sealed class EligibilityProbe(AudienceMembershipDirectory inner, EligibilityControl control)
        : ICustomerAudienceMembershipEligibility
    {
        public async Task<bool> IsMemberAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId,
            Guid customerUserId, CancellationToken token) =>
            await ProbeAsync(scope, kind, referenceId, customerUserId, token) == true;

        public Task<bool?> ProbeAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId,
            Guid customerUserId, CancellationToken token)
        {
            Interlocked.Increment(ref control.Probes);
            lock (control) { control.ProbedReferences.Add(referenceId); control.ProbedBuyers.Add(customerUserId); }
            if (control.Fault) throw new ContractOperationException(CustomerAudienceErrorCodes.Unavailable);
            return inner.ProbeAsync(scope, kind, referenceId, customerUserId, token);
        }
    }

    private sealed class EligibilityFactory(bool marketplace, string connection) : WebApplicationFactory<Program>
    {
        public EligibilityControl Control { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tooba:Edition"] = marketplace ? "Marketplace" : "SingleStore",
                ["Tooba:DeploymentId"] = "s08b-eligibility",
                ["Tooba:Marketplace:ConnectionReference"] = "marketplace",
                ["Tooba:SingleStore:Tenants:0:TenantId"] = "store-alpha",
                ["Tooba:SingleStore:Tenants:0:Status"] = "Active",
                ["Tooba:SingleStore:Tenants:0:ConnectionReference"] = "tenant-alpha",
                ["Tooba:SingleStore:Tenants:0:Hosts:0"] = "alpha.localhost",
                ["Tooba:PostgreSQL:ConnectionReferences:" + (marketplace ? "marketplace" : "tenant-alpha")] = connection,
                ["Tooba:StoreCommerce:Market"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:StoreCommerce:AllowedMarkets:0"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:Market"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:AllowedMarkets:0"] = Env("TOOBA_S08_HTTP_MARKET"),
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:DefaultCurrency"] = "IRR",
                ["Tooba:SingleStore:Tenants:0:StoreCommerce:SalesChannel"] = "Marketplace",
                ["Tooba:Authorization:Mode"] = "InMemory",
                ["Tooba:Authorization:ApplySchemaOnStartup"] = "false",
                ["Tooba:Outbox:Enabled"] = "false", ["Tooba:Messaging:Enabled"] = "false",
                ["Tooba:CartExpiry:Enabled"] = "false", ["Tooba:PaymentReconciliation:Enabled"] = "false",
                ["CustomerAudience:Bulk:Maintenance:Enabled"] = "false", ["Payment:Mode"] = "Sandbox"
            }));
            builder.ConfigureTestServices(services =>
            {
                foreach (var registration in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.FullName != "Microsoft.AspNetCore.Hosting.GenericWebHostService").ToArray())
                    services.Remove(registration);
                services.RemoveAll<ICustomerAudienceMembershipEligibility>();
                services.AddScoped<ICustomerAudienceMembershipEligibility>(sp => new EligibilityProbe(
                    new AudienceMembershipDirectory(sp.GetRequiredService<CustomerAudienceDbContext>(),
                        sp.GetRequiredService<AudienceScopeGuard>()), Control));
            });
        }
    }
}
