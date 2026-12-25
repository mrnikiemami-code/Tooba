using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Domain.Aggregates;
using Tooba.Offer.Domain.ValueObjects;
using Tooba.Offer.Infrastructure.Adapters;
using Tooba.Offer.Infrastructure.Persistence;
using Xunit;
using ContractStatus = Tooba.Offer.Contracts.Dtos.OfferStatus;
using DomainChannel = Tooba.Offer.Domain.ValueObjects.SalesChannel;
using DomainStatus = Tooba.Offer.Domain.ValueObjects.OfferStatus;

namespace Tooba.Offer.Tests.Infrastructure;

public sealed class OfferQueryGatewayTests
{
    [Fact]
    public async Task Query_gateway_covers_active_counts_sellers_variants_and_batch_refs()
    {
        await using var db = CreateDb();
        var sellerA = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1");
        var sellerB = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1");
        var variant1 = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var variant2 = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var now = DateTimeOffset.Parse("2026-09-21T00:00:00Z");

        var activeA = SellerOffer.Create(Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa2"), variant1, sellerA, DomainChannel.Marketplace, "A-1", now);
        Assert.True(activeA.Activate(now).IsSuccess);
        var draftA = SellerOffer.Create(Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa3"), variant1, sellerA, DomainChannel.Marketplace, "A-2", now);
        var activeB = SellerOffer.Create(Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2"), variant2, sellerB, DomainChannel.Marketplace, "B-1", now);
        Assert.True(activeB.Activate(now).IsSuccess);
        var archived = SellerOffer.Create(Guid.Parse("cccccccc-cccc-4ccc-8ccc-ccccccccccc1"), variant2, sellerB, DomainChannel.Marketplace, "B-2", now);
        Assert.True(archived.Activate(now).IsSuccess);
        archived.Archive(now.AddMinutes(1));

        db.Offers.AddRange(activeA, draftA, activeB, archived);
        await db.SaveChangesAsync();

        IOfferQueryGateway gateway = new OfferStore(db);

        Assert.Equal(2, await gateway.CountActiveOffersAsync(CancellationToken.None));
        var sellers = await gateway.ListDistinctSellerPartyIdsAsync(CancellationToken.None);
        Assert.Equal(2, sellers.Count);
        Assert.Contains(sellerA, sellers);
        Assert.Contains(sellerB, sellers);

        var bySeller = await gateway.CountActiveOffersBySellerAsync(CancellationToken.None);
        Assert.Equal(1, bySeller[sellerA]);
        Assert.Equal(1, bySeller[sellerB]);

        var statusRows = await gateway.ListSellerStatusRowsAsync(CancellationToken.None);
        Assert.Equal(4, statusRows.Count);
        Assert.Equal(1, statusRows.Count(x => x.SellerPartyId == sellerA && x.Status == ContractStatus.Active));

        var nonArchivedCounts = await gateway.CountOffersByCatalogVariantIdsAsync([variant1, variant2], CancellationToken.None);
        Assert.Equal(2, nonArchivedCounts[variant1]);
        Assert.Equal(1, nonArchivedCounts[variant2]);

        var allCounts = await gateway.CountAllOffersGroupedByCatalogVariantAsync(CancellationToken.None);
        Assert.Equal(2, allCounts[variant1]);
        Assert.Equal(2, allCounts[variant2]);

        var map = await gateway.MapAllOfferIdsToCatalogVariantIdsAsync(CancellationToken.None);
        Assert.Equal(4, map.Count);
        Assert.Equal(variant1, map[activeA.OfferId]);

        var byVariant = await gateway.ListOffersByCatalogVariantIdsAsync([variant1], CancellationToken.None);
        Assert.Equal(2, byVariant.Count);
        var activeByVariant = await gateway.ListActiveOffersByCatalogVariantIdsAsync([variant1, variant2], CancellationToken.None);
        Assert.Equal(2, activeByVariant.Count);
        Assert.All(activeByVariant, x => Assert.Equal(ContractStatus.Active, x.Status));

        Assert.True(await gateway.AnyOffersForCatalogVariantIdsAsync([variant1], CancellationToken.None));
        Assert.False(await gateway.AnyOffersForCatalogVariantIdsAsync([Guid.NewGuid()], CancellationToken.None));

        var batch = await gateway.FindOffersBatchAsync([activeA.OfferId, activeB.OfferId], CancellationToken.None);
        Assert.Equal(2, batch.Count);
        Assert.Equal(sellerA, batch[activeA.OfferId].SellerPartyId);

        var recent = await gateway.ListRecentActiveOffersAsync(10, CancellationToken.None);
        Assert.Equal(2, recent.Count);
        Assert.All(recent, x => Assert.Equal(ContractStatus.Active, x.Status));

        var latest = await gateway.FindLatestBySellerAndVariantAsync(sellerA, variant1, CancellationToken.None);
        Assert.NotNull(latest);
        Assert.True(await gateway.ExistsBySellerSkuAsync(sellerA, "A-1", CancellationToken.None));
        Assert.False(await gateway.ExistsBySellerSkuAsync(sellerA, "missing", CancellationToken.None));
        Assert.Equal(activeA.OfferId, (await gateway.FindBySellerSkuAsync("A-1", CancellationToken.None))!.OfferId);
        var prefixed = await gateway.ListOfferIdsBySellerSkuPrefixAsync("A-", CancellationToken.None);
        Assert.Equal(2, prefixed.Count);
    }

    [Fact]
    public async Task Gift_search_combines_catalog_title_and_sku_before_scoped_count_and_page()
    {
        await using var db = CreateDb();
        var now = DateTimeOffset.Parse("2026-09-21T00:00:00Z");
        var owner = Guid.NewGuid(); var foreign = Guid.NewGuid();
        var productVariant = Guid.NewGuid(); var skuVariant = Guid.NewGuid();
        SellerOffer Make(Guid variant, Guid seller, string sku, bool gift)
        {
            var offer = SellerOffer.Create(Guid.NewGuid(), variant, seller, DomainChannel.Marketplace, sku, now);
            Assert.True(offer.SetGiftCapability(!gift, gift, now).IsSuccess);
            Assert.True(offer.Activate(now).IsSuccess);
            return offer;
        }
        var byTitle = Make(productVariant, owner, "not-the-query", true);
        var bySku = Make(skuVariant, owner, "matching-sku", true);
        var wrongOwner = Make(productVariant, foreign, "matching", true);
        var saleOnly = Make(Guid.NewGuid(), owner, "matching-sale", false);
        db.Offers.AddRange(byTitle, bySku, wrongOwner, saleOnly);
        await db.SaveChangesAsync();
        var search = new GiftSearch(productVariant);
        var store = new OfferStore(db, search);
        var criteria = new OfferListCriteria(owner, "matching", null, 1, 1, null, false, GiftCapableOnly: true);
        var first = await store.QueryAsync(criteria, default);
        var second = await store.QueryAsync(criteria with { Page = 2 }, default);
        Assert.Equal(2, first.TotalCount);
        Assert.Equal(2, second.TotalCount);
        Assert.Equal(new[] { byTitle.OfferId, bySku.OfferId }.OrderBy(id => id),
            first.Items.Concat(second.Items).Select(row => row.OfferId).OrderBy(id => id));
        Assert.Equal(2, search.LastScope!.Count);
        Assert.Contains(productVariant, search.LastScope);
        Assert.Contains(skuVariant, search.LastScope);
    }

    private sealed class GiftSearch(Guid variant) : ICatalogGiftOfferSearchLookup
    {
        public IReadOnlyCollection<Guid>? LastScope { get; private set; }
        public Task<IReadOnlyList<Guid>?> FindMatchingVariantIdsAsync(string search,
            IReadOnlyCollection<Guid>? scopedVariantIds, CancellationToken cancellationToken)
        {
            LastScope = scopedVariantIds;
            return Task.FromResult<IReadOnlyList<Guid>?>([variant]);
        }
    }

    [Fact]
    public async Task Development_seed_gateway_clones_active_template()
    {
        await using var db = CreateDb();
        var now = DateTimeOffset.Parse("2026-09-21T00:00:00Z");
        var template = SellerOffer.Create(
            Guid.Parse("dddddddd-dddd-4ddd-8ddd-ddddddddddd1"),
            Guid.Parse("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1"),
            Guid.Parse("ffffffff-ffff-4fff-8fff-fffffffffff1"),
            DomainChannel.Marketplace,
            "TEMPLATE",
            now);
        Assert.True(template.Activate(now).IsSuccess);
        db.Offers.Add(template);
        await db.SaveChangesAsync();

        var seed = new OfferDevelopmentSeedGateway(
            db,
            new FixedIds(Guid.Parse("99999999-9999-4999-8999-999999999999")),
            new FixedClock(now),
            new SeedLookup());
        var seller = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa9");
        var created = await seed.EnsureActiveCloneFromAnyActiveAsync("OOS-SKU", seller, CancellationToken.None);
        Assert.NotNull(created);
        var row = await db.Offers.SingleAsync(x => x.OfferId == created);
        Assert.Equal(DomainStatus.Active, row.Status);
        Assert.Equal(template.CatalogVariantId, row.CatalogVariantId);
        Assert.Equal(seller, row.SellerPartyId);
    }

    private static OfferDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<OfferDbContext>()
            .UseInMemoryDatabase("offer-query-" + Guid.NewGuid().ToString("N"))
            .Options;
        return new OfferDbContext(options);
    }

    private sealed class FixedIds(Guid id) : IIdGenerator
    {
        public Guid NewId() => id;
    }

    private sealed class SeedLookup : Tooba.Catalog.Contracts.Ports.ICatalogVariantLookup
    {
        public Task<Tooba.Catalog.Contracts.Ports.CatalogVariantLookupResult?> FindVariantAsync(Guid variantId, CancellationToken cancellationToken) =>
            Task.FromResult<Tooba.Catalog.Contracts.Ports.CatalogVariantLookupResult?>(
                new Tooba.Catalog.Contracts.Ports.CatalogVariantLookupResult(variantId, variantId));

        public Task<IReadOnlyDictionary<Guid, Guid?>> GetPrimaryCategoryIdsByVariantIdsAsync(IReadOnlyList<Guid> variantIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Guid?>>(new Dictionary<Guid, Guid?>());

        public Task<IReadOnlyDictionary<Guid, string>> GetVariantTitlesAsync(IReadOnlyList<Guid> variantIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());

        public Task<IReadOnlyList<Guid>> GetPublishedVariantIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());
    }
}
