using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Payment.Contracts.Errors;
using Tooba.Payment.Contracts.Ports;
using Tooba.Payment.Infrastructure.Persistence;

namespace Tooba.Payment.Infrastructure.Adapters;

internal sealed class PaymentMethodReferenceLookup(PaymentDbContext db) : IPaymentMethodReferenceLookup
{
    public async Task<IReadOnlyList<Guid>> ResolveActiveAsync(Guid[] ids, CancellationToken cancellationToken)
    {
        if (ids is null || ids.Length is < 1 or > 20 || ids.Any(x => x == Guid.Empty)
            || ids.Distinct().Count() != ids.Length)
            throw new ContractOperationException(PaymentErrorCodes.MethodNotFound);
        return await db.Methods.AsNoTracking().Where(x => x.IsActive && ids.Contains(x.PaymentMethodId))
            .Select(x => x.PaymentMethodId).ToArrayAsync(cancellationToken);
    }
}
