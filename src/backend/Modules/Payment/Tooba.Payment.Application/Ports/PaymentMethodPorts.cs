using Tooba.Payment.Domain.Aggregates;

namespace Tooba.Payment.Application.Ports;

/// <summary>Persistence seam for the central payment-method reference.</summary>
public interface IPaymentMethodStore
{
    /// <summary>Lists methods ordered by sort order then code.</summary>
    Task<IReadOnlyList<PaymentMethod>> ListAsync(bool activeOnly, CancellationToken cancellationToken);

    /// <summary>Loads one method with its translations.</summary>
    Task<PaymentMethod?> FindByIdAsync(Guid paymentMethodId, CancellationToken cancellationToken);

    /// <summary>Checks code uniqueness, optionally excluding one row.</summary>
    Task<bool> CodeExistsAsync(string code, Guid? excludingPaymentMethodId, CancellationToken cancellationToken);

    /// <summary>True when historical/operational payment rows or hold overrides depend on the stable code.</summary>
    Task<bool> HasDependenciesAsync(string code, CancellationToken cancellationToken);

    /// <summary>Adds a new reference row.</summary>
    void Add(PaymentMethod method);

    /// <summary>Removes a reference row (dependency check must happen first).</summary>
    void Remove(PaymentMethod method);

    /// <summary>Persists the current unit of work and maps concurrency conflicts to a typed code.</summary>
    Task SaveAsync(CancellationToken cancellationToken);
}
