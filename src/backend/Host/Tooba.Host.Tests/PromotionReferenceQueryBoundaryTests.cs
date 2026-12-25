using Tooba.Catalog.Application.References;
using Tooba.Catalog.Application.Bundles.Queries;
using Tooba.Party.Application.Admin.Sellers.Queries;
using Tooba.Offer.Application.Offers.Queries.References;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Host.Tests;

/// <summary>Reference query boundaries are checked before accessing any owner persistence.</summary>
public sealed class PromotionReferenceQueryBoundaryTests
{
    [Fact]
    public async Task Catalog_invalid_page_and_ids_never_reach_reader()
    {
        var reader = new CatalogReader();
        var handler = new CatalogReferenceHandler(reader);
        var valid = new CatalogReferenceQuery("brand", "fa-IR", null, 1, 20, null);
        foreach (var request in new[] { valid with { PageSize = 21 }, valid with { Page = 0 },
            valid with { Kind = "unknown" }, valid with { IncludeIds = [Guid.Empty] },
            valid with { IncludeIds = Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToArray() },
            valid with { IncludeIds = [Guid.NewGuid()], Search = "x" } })
            Assert.True((await handler.Handle(request, default)).IsFailure);
        Assert.Equal(0, reader.Calls);
        Assert.True((await handler.Handle(valid, default)).IsSuccess);
        Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task Seller_invalid_page_and_ids_never_reach_reader()
    {
        var reader = new SellerReader();
        var handler = new QuerySellerReferencesHandler(reader);
        var valid = new QuerySellerReferences(null, 1, 20, null);
        Assert.True((await handler.Handle(valid with { PageSize = 21 }, default)).IsFailure);
        Assert.True((await handler.Handle(valid with { Page = 2, IncludeIds = [Guid.NewGuid()] }, default)).IsFailure);
        Assert.Equal(0, reader.Calls);
        Assert.True((await handler.Handle(valid, default)).IsSuccess);
        Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task Effective_market_is_only_trusted_current_context_never_a_default()
    {
        var context = new StoreContext();
        var handler = new GetEffectiveMarketHandler(context);
        Assert.True((await handler.Handle(new(), default)).IsFailure);
        context.Current = new StoreCommerceContext(null, "USD", "Retail");
        Assert.True((await handler.Handle(new(), default)).IsFailure);
        context.Current = new StoreCommerceContext("  ", "USD", "Retail");
        Assert.True((await handler.Handle(new(), default)).IsFailure);
        context.Current = new StoreCommerceContext("TEST-MARKET", "USD", "Retail");
        Assert.Equal(new[] { "TEST-MARKET" }, (await handler.Handle(new(), default)).Value);
    }

    [Fact]
    public async Task Allowed_market_references_are_scoped_bounded_and_do_not_change_effective_market()
    {
        var context = new StoreContext();
        var handler = new GetAllowedMarketReferencesHandler(context);
        var request = new GetAllowedMarketReferencesQuery(null, 1, 20, null);
        Assert.True((await handler.Handle(request, default)).IsFailure);
        context.Current = new StoreCommerceContext("retail", "USD", "Retail");
        Assert.Equal("retail", Assert.Single((await handler.Handle(request, default)).Value.Items).Id);
        context.Current = context.Current with { AllowedMarkets = ["retail", "wholesale"] };
        Assert.Equal(2, (await handler.Handle(request, default)).Value.TotalCount);
        Assert.Equal("wholesale", Assert.Single((await handler.Handle(request with { Search = "WHOLE" }, default)).Value.Items).Id);
        Assert.Empty((await handler.Handle(request with { IncludeCodes = ["other-tenant"] }, default)).Value.Items);
        Assert.Equal("wholesale", Assert.Single((await handler.Handle(request with { Page = 2, PageSize = 1 }, default)).Value.Items).Id);
        Assert.True((await handler.Handle(request with { PageSize = 21 }, default)).IsFailure);
        Assert.Equal("retail", context.Current.Market);
        context.Current = context.Current with { AllowedMarkets = ["wholesale"] };
        Assert.True((await handler.Handle(request, default)).IsFailure);
    }

    [Fact]
    public async Task Bundle_exact_reference_keys_are_validated_before_catalog_reader()
    {
        var reader = new BundleReader();
        var handler = new SearchBundleReferencesHandler(reader);
        var id = Guid.NewGuid();
        var key = new BundleReferenceRevisionKey(id, 1);
        var valid = new BundleReferenceQuery(null, 1, 20, null, Guid.NewGuid(), [key, new(id, 2)]);
        foreach (var request in new[] { valid with { IncludeRevisions = [key, key] },
            valid with { Page = 2 }, valid with { PageSize = 1 }, valid with { SellerPartyId = Guid.Empty },
            valid with { IncludeRevisions = [BundleReferenceQuery.ParseRevisionKey("invalid")] },
            valid with { IncludeIds = [id] }, valid with { Search = "x" },
            valid with { IncludeRevisions = Enumerable.Range(1, 21).Select(i => new BundleReferenceRevisionKey(id, i)).ToArray() },
            valid with { IncludeRevisions = null, IncludeIds = [id, id] } })
            Assert.True((await handler.Handle(request, default)).IsFailure);
        Assert.Equal(0, reader.Calls);
        Assert.True((await handler.Handle(valid, default)).IsSuccess);
        Assert.Equal(1, reader.Calls);
        Assert.Equal(valid, reader.Last);
    }

    private sealed class BundleReader : IBundleReferencesReader
    {
        public int Calls { get; private set; }
        public BundleReferenceQuery? Last { get; private set; }
        public Task<BundleReferencePage> QueryAsync(BundleReferenceQuery request, CancellationToken token)
        {
            Calls++;
            Last = request;
            return Task.FromResult(new BundleReferencePage([], 0));
        }
    }

    private sealed class CatalogReader : ICatalogReferenceReader
    {
        public int Calls { get; private set; }
        public Task<CatalogReferencePage> QueryAsync(CatalogReferenceQuery request, CancellationToken token)
        { Calls++; return Task.FromResult(new CatalogReferencePage([], 0)); }
    }
    private sealed class SellerReader : ISellerReferenceReader
    {
        public int Calls { get; private set; }
        public Task<SellerReferencePage> QueryAsync(QuerySellerReferences request, CancellationToken token)
        { Calls++; return Task.FromResult(new SellerReferencePage([], 0)); }
    }
    private sealed class StoreContext : ICurrentStoreCommerceContext
    {
        public StoreCommerceContext? Current { get; set; }
    }
}
