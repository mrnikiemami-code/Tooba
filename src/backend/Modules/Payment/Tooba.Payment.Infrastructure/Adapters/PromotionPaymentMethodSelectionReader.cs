using Microsoft.EntityFrameworkCore;
using Tooba.Payment.Application.Ports;
using Tooba.Payment.Application.Storefront.Orchestration;
using Tooba.Payment.Contracts.Ports;
using Tooba.Payment.Infrastructure.Persistence;

namespace Tooba.Payment.Infrastructure.Adapters;

internal sealed class PromotionPaymentMethodSelectionReader(PaymentDbContext db, IPaymentGatewayCatalogPort catalog)
    : IPromotionPaymentMethodSelectionReader
{
    public async Task<IReadOnlyList<Guid>> ResolveSelectableAsync(IReadOnlyList<Guid> methodIds, CancellationToken token)
    {
        if (methodIds.Count is < 1 or > 40 || methodIds.Contains(Guid.Empty)
            || methodIds.Distinct().Count() != methodIds.Count) return [];
        var ids = methodIds.ToArray();
        var methods = await db.Methods.AsNoTracking()
            .Where(m => m.IsActive && ids.Contains(m.PaymentMethodId)).ToArrayAsync(token);
        return methods.Where(m => PaymentMethodAvailability.IsSelectable(m, catalog))
            .Select(m => m.PaymentMethodId).ToArray();
    }
}
