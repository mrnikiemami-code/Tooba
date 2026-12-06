using Tooba.Order.Contracts.Admin;

namespace Tooba.Order.Application.Admin.Customers;

/// <summary>Validates the trusted population scope independently of persistence.</summary>
public static class AdminCustomerSelectionScopePolicy
{
    /// <summary>Rejects malformed or incomplete restricted scopes.</summary>
    public static AdminCustomerSelectionScope Validate(AdminCustomerSelectionScope? scope)
    {
        scope ??= new AdminCustomerSelectionScope(null, null);
        if (scope.SellerPartyId == Guid.Empty
            || (scope.Market is not null && (string.IsNullOrWhiteSpace(scope.Market)
                || scope.Market.Length > 16 || scope.Market != scope.Market.Trim()))
            || (scope.SellerPartyId is not null && scope.Market is null))
            throw new ArgumentException("Invalid authorized customer population.", nameof(scope));
        return scope;
    }

}
