using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Application.Admin.Customers;
using Tooba.Order.Contracts.Admin;
using Xunit;

namespace Tooba.Order.Tests.Architecture;

public sealed class AdminCustomerMatchingQueryPolicyTests
{
    [Fact]
    public void Fingerprint_ignores_page_sort_and_ui_condition_id_but_not_predicate()
    {
        var a = new GridQueryRequest(1, 20, " customer ", [], [],
            new GridAdvancedFilterExpression([new("ui-1", "orders", "greaterThan", "3", null, null)], []));
        var b = a with { Page = 3, PageSize = 100, Search = "customer",
            Sort = [new("activity", "asc")],
            AdvancedFilter = new GridAdvancedFilterExpression([a.AdvancedFilter!.Conditions[0] with { Id = "ui-2" }], []) };
        var first = AdminCustomerMatchingQueryPolicy.Prepare(a);
        Assert.Equal(first.Fingerprint, AdminCustomerMatchingQueryPolicy.Prepare(b).Fingerprint);
        Assert.NotEqual(first.Fingerprint, AdminCustomerMatchingQueryPolicy.Prepare(b with { Search = "other" }).Fingerprint);
        Assert.NotEqual(first.Fingerprint, AdminCustomerMatchingQueryPolicy.Prepare(b with
        {
            AdvancedFilter = new GridAdvancedFilterExpression([b.AdvancedFilter!.Conditions[0] with { Value = "4" }], [])
        }).Fingerprint);
        Assert.Equal(first.Fingerprint, AdminCustomerMatchingQueryPolicy.Prepare(first.Query).Fingerprint);
        Assert.Equal(64, first.Fingerprint.Length);
    }

    [Fact]
    public void Scope_is_part_of_fingerprint_and_seller_requires_market()
    {
        var query = new GridQueryRequest(1, 20, null, [], []);
        var seller = Guid.NewGuid();
        var scope = new AdminCustomerSelectionScope(seller, "IR");
        var hash = AdminCustomerMatchingQueryPolicy.Prepare(query, scope).Fingerprint;
        Assert.NotEqual(hash, AdminCustomerMatchingQueryPolicy.Prepare(query, scope with { Market = "TR" }).Fingerprint);
        Assert.NotEqual(hash, AdminCustomerMatchingQueryPolicy.Prepare(query, scope with { SellerPartyId = Guid.NewGuid() }).Fingerprint);
        Assert.NotEqual(hash, AdminCustomerMatchingQueryPolicy.Prepare(query).Fingerprint);
        Assert.Throws<ArgumentException>(() => AdminCustomerMatchingQueryPolicy.Prepare(query, scope with { Market = null }));
    }
}
