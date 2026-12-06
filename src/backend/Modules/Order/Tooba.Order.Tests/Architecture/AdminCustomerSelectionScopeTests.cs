using Tooba.Offer.Contracts.Dtos;
using Tooba.Order.Application.Admin.Customers;
using Tooba.Order.Contracts.Admin;
using Tooba.Order.Domain.Aggregates;
using Tooba.Order.Domain.Enums;
using Xunit;

namespace Tooba.Order.Tests.Architecture;

public sealed class AdminCustomerSelectionScopeTests
{
    [Fact]
    public void Seller_and_market_intersect_before_identity_grouping_and_search()
    {
        var seller = Guid.NewGuid();
        var otherSeller = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var otherCustomer = Guid.NewGuid();
        var rows = new[]
        {
            Checkout(customer, seller, "IR", "Visible"),
            Checkout(customer, otherSeller, "IR", "OtherSellerSecret"),
            Checkout(customer, seller, "TR", "OtherMarketSecret"),
            Checkout(otherCustomer, otherSeller, "IR", "OtherCustomer")
        }.AsQueryable();

        var scoped = AdminCustomerSelectionScopePolicy.Restrict(rows, new AdminCustomerSelectionScope(seller, "IR"));
        Assert.Equal(customer, Assert.Single(scoped.Select(x => x.PlacedByUserId)));
        Assert.Equal("Visible", Assert.Single(scoped.Select(x => x.RecipientName)));
        Assert.Empty(scoped.Where(x => x.RecipientName.Contains("Secret")));
        Assert.Equal(3, AdminCustomerSelectionScopePolicy.Restrict(rows, new AdminCustomerSelectionScope(null, "IR")).Count());
        Assert.Equal(4, AdminCustomerSelectionScopePolicy.Restrict(rows, null).Count());
        Assert.Throws<ArgumentException>(() => AdminCustomerSelectionScopePolicy.Restrict(rows, new AdminCustomerSelectionScope(seller, null)));
    }

    private static CheckoutGroup Checkout(Guid user, Guid seller, string market, string name)
    {
        var checkoutId = Guid.NewGuid();
        var line = OrderLine.FromCheckout(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), seller,
            1m, 100m, "IRR", true, Guid.NewGuid(), null, "none", 0m, 0m, 100m, null);
        var order = SellerOrder.Open(checkoutId, seller, "test", OrderMode.OnlinePurchase, "IRR", [line]);
        return CheckoutGroup.Submit(checkoutId, checkoutId.ToString(), Guid.NewGuid(), OrderMode.OnlinePurchase,
            null, user, market, "IRR", SalesChannel.Direct, [order], DateTimeOffset.UtcNow, recipientName: name);
    }
}
