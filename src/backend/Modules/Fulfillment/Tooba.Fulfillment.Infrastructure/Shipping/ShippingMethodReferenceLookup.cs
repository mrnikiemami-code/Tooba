using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tooba.Fulfillment.Contracts.Shipping;
using Tooba.Fulfillment.Domain.Aggregates;
using Tooba.Fulfillment.Infrastructure.Persistence;

namespace Tooba.Fulfillment.Infrastructure.Shipping;

internal sealed class ShippingMethodReferenceLookup(FulfillmentDbContext db,
    IOptions<ShippingOneLevelCatalogOptions> options) : IShippingMethodReferenceLookup
{
    public async Task<IReadOnlyList<string>> ResolveActiveAsync(string[] codes, CancellationToken cancellationToken)
    {
        if (ShippingOneLevelCatalogPolicy.Evaluate(options.Value) != ShippingOneLevelCatalogGate.Enabled
            || codes is null || codes.Length is < 1 or > 20
            || codes.Any(x => ShippingMethod.TryNormalizeCode(x) is not string canonical || canonical != x)
            || codes.Distinct(StringComparer.Ordinal).Count() != codes.Length) return [];
        return await db.ShippingMethods.AsNoTracking().Where(x => x.IsActive && codes.Contains(x.MethodCode))
            .Select(x => x.MethodCode).ToArrayAsync(cancellationToken);
    }
}
