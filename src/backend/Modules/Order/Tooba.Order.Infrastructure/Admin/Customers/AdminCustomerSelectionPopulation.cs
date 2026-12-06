using Tooba.Order.Application.Admin.Customers;
using Tooba.Order.Contracts.Admin;
using Tooba.Order.Domain.Aggregates;

namespace Tooba.Order.Infrastructure.Admin.Customers;

/// <summary>One persistence-owned checkout restriction reused by every customer directory query.</summary>
internal static class AdminCustomerSelectionPopulation
{
    internal static IQueryable<CheckoutGroup> Restrict(IQueryable<CheckoutGroup> checkouts, AdminCustomerSelectionScope? scope)
    {
        var resolved = AdminCustomerSelectionScopePolicy.Validate(scope);
        if (resolved.Market is { } market)
            checkouts = checkouts.Where(c => c.Market == market);
        if (resolved.SellerPartyId is { } seller)
            checkouts = checkouts.Where(c => c.SellerOrders.Any(s => s.SellerPartyId == seller));
        return checkouts;
    }
}
