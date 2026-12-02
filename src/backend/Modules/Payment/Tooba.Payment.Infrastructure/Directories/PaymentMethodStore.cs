using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Payment.Application.Ports;
using Tooba.Payment.Contracts.Errors;
using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Infrastructure.Persistence;

namespace Tooba.Payment.Infrastructure.Directories;

/// <summary>EF implementation of the central payment-method persistence seam.</summary>
public sealed class PaymentMethodStore(PaymentDbContext db) : IPaymentMethodStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<PaymentMethod>> ListAsync(bool activeOnly, CancellationToken cancellationToken)
    {
        var query = db.Methods.AsNoTracking().Include(x => x.Translations).AsQueryable();
        if (activeOnly)
        {
            query = query.Where(x => x.IsActive);
        }

        return await query
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<PaymentMethod?> FindByIdAsync(Guid paymentMethodId, CancellationToken cancellationToken) =>
        db.Methods
            .Include(x => x.Translations)
            .SingleOrDefaultAsync(x => x.PaymentMethodId == paymentMethodId, cancellationToken);

    /// <inheritdoc />
    public Task<bool> CodeExistsAsync(string code, Guid? excludingPaymentMethodId, CancellationToken cancellationToken)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return db.Methods.AnyAsync(
            x => x.Code == normalized && (excludingPaymentMethodId == null || x.PaymentMethodId != excludingPaymentMethodId),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> HasDependenciesAsync(string code, CancellationToken cancellationToken)
    {
        var normalized = code.Trim().ToLowerInvariant();
        var hasPayment = await db.Payments.AnyAsync(x => x.ProviderCode == normalized, cancellationToken).ConfigureAwait(false);
        var hasAttempt = await db.Attempts.AnyAsync(x => x.ProviderCode == normalized, cancellationToken).ConfigureAwait(false);
        var hasHoldOverride = await db.MethodHoldOverrides.AnyAsync(x => x.ProviderCode == normalized, cancellationToken).ConfigureAwait(false);
        return hasPayment || hasAttempt || hasHoldOverride;
    }

    /// <inheritdoc />
    public void Add(PaymentMethod method) => db.Methods.Add(method);

    /// <inheritdoc />
    public void Remove(PaymentMethod method) => db.Methods.Remove(method);

    /// <inheritdoc />
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ContractOperationException(PaymentErrorCodes.MethodConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_payment_methods_code" })
        {
            throw new ContractOperationException(PaymentErrorCodes.MethodCodeDuplicate);
        }
    }
}


