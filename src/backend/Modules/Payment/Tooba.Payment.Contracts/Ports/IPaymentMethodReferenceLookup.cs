namespace Tooba.Payment.Contracts.Ports;

/// <summary>Payment-owned active method identity lookup; one bounded exact-ID batch, no labels or execution.</summary>
public interface IPaymentMethodReferenceLookup
{
    Task<IReadOnlyList<Guid>> ResolveActiveAsync(Guid[] ids, CancellationToken cancellationToken);
}
