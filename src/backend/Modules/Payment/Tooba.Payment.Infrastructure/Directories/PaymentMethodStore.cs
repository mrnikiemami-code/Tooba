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
        var methodIds = db.Methods.Where(x => x.Code == normalized).Select(x => x.PaymentMethodId);
        return await db.Payments.AnyAsync(x => methodIds.Contains(EF.Property<Guid>(x, "PaymentMethodId")), cancellationToken).ConfigureAwait(false)
            || await db.Attempts.AnyAsync(x => methodIds.Contains(EF.Property<Guid>(x, "PaymentMethodId")), cancellationToken).ConfigureAwait(false)
            || await db.MethodHoldOverrides.AnyAsync(x => methodIds.Contains(EF.Property<Guid>(x, "PaymentMethodId")), cancellationToken).ConfigureAwait(false);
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
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
            ConstraintName: "fk_payments_method_reference" or "fk_attempts_method_reference" or "fk_payment_method_hold_overrides_method_reference"
        })
        {
            // The restrictive FK, not the advisory read, arbitrates concurrent inserts and deletes.
            throw new ContractOperationException(PaymentErrorCodes.MethodHasDependencies);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_payment_methods_code" })
        {
            throw new ContractOperationException(PaymentErrorCodes.MethodCodeDuplicate);
        }
    }
}


