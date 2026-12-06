using System.Security.Cryptography;
using System.Text.Json;
using Tooba.BuildingBlocks.Grid;
using Tooba.Order.Contracts.Admin;

namespace Tooba.Order.Application.Admin.Customers;

/// <summary>Canonical identity of the exact normalized Order matching predicate, not of a page.</summary>
public static class AdminCustomerMatchingQueryPolicy
{
    /// <summary>Normalizes through the existing grid policy and freezes all filter values.</summary>
    public static AdminCustomerMatchingQuery Prepare(GridQueryRequest request, AdminCustomerSelectionScope? scope = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        scope = AdminCustomerSelectionScopePolicy.Validate(scope);
        var query = AdminCustomersGridPolicy.Normalize(request with { Page = 1, PageSize = 20, Sort = [] });
        var advanced = query.AdvancedFilter;
        query = query with
        {
            Sort = [],
            Filters = query.Filters.Select(f => f with { Values = f.Values?.ToArray() }).ToArray(),
            AdvancedFilter = advanced is null ? null : new GridAdvancedFilterExpression(
                advanced.Conditions.Select((c, i) => c with
                {
                    Id = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Values = c.Values?.ToArray()
                }).ToArray(), advanced.Connectors.ToArray())
        };
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Version = 2, scope.SellerPartyId, scope.Market, query.Search, query.Filters, query.AdvancedFilter
        });
        return new AdminCustomerMatchingQuery(query, Convert.ToHexString(SHA256.HashData(canonical)));
    }
}
