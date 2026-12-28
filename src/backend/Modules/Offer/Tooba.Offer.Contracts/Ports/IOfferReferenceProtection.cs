namespace Tooba.Offer.Contracts.Ports;

/// <summary>
/// Durable Offer-owned reference admission. A participant must receive true before
/// persisting a non-disposable external reference. The admission is conservative and
/// permanent even if a later participant operation fails. It is not proof of a sale.
/// No foreign DbContext, cross-context transaction or caller-controlled reset.
/// </summary>
public interface IOfferReferenceProtection
{
    /// <summary>
    /// Admits a non-disposable reference to the Offer. Returns false when the identity is already deleted or
    /// being deleted; the caller must then refuse its own write.
    /// </summary>
    Task<bool> ProtectAsync(Guid offerId, CancellationToken cancellationToken);

    /// <summary>
    /// Admits a set of durable references. Returns true only if every distinct identity is admitted;
    /// partial admissions may remain protected on failure. Production owners should batch the write.
    /// </summary>
    async Task<bool> ProtectManyAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken cancellationToken)
    {
        if (offerIds.Any(id => id == Guid.Empty)) return false;
        foreach (var id in offerIds.Distinct().OrderBy(id => id))
            if (!await ProtectAsync(id, cancellationToken).ConfigureAwait(false)) return false;
        return true;
    }
}
