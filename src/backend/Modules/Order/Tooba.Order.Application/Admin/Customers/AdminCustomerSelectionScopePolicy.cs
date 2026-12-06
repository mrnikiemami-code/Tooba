using Tooba.Order.Contracts.Admin;
using Tooba.Order.Domain.Aggregates;

namespace Tooba.Order.Application.Admin.Customers;

/// <summary>One checkout population boundary for all customer directory search, count, hydration and admission.</summary>
internal static class AdminCustomerSelectionScopePolicy
{
    internal static AdminCustomerSelectionScope Validate(AdminCustomerSelectionScope? scope)
    {
        scope ??= new AdminCustomerSelectionScope(null, null);
        if (scope.SellerPartyId == Guid.Empty
            || (scope.Market is not null && (string.IsNullOrWhiteSpace(scope.Market)
                || scope.Market.Length > 16 || scope.Market != scope.Market.Trim()))
            || (scope.SellerPartyId is not null && scope.Market is null))
            throw new ArgumentException("Invalid authorized customer population.", nameof(scope));
        return scope;
    }

    internal static IQueryable<CheckoutGroup> Restrict(IQueryable<CheckoutGroup> checkouts, AdminCustomerSelectionScope? scope)
    {
        var resolved = Validate(scope);
        if (resolved.Market is { } market)
            checkouts = checkouts.Where(c => c.Market == market);
        if (resolved.SellerPartyId is { } seller)
            checkouts = checkouts.Where(c => c.SellerOrders.Any(s => s.SellerPartyId == seller));
        return checkouts;
    }
}
