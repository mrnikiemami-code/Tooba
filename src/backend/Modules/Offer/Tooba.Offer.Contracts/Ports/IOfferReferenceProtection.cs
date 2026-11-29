namespace Tooba.Offer.Contracts.Ports;

/// <summary>
/// Durable Offer-owned reference admission. A participant must receive true before
/// persisting a non-disposable external reference. The admission is conservative and
/// permanent even if a later participant operation fails. It is not proof of a sale.
/// No foreign DbContext, cross-context transaction or caller-controlled reset.
/// </summary>
public interface IOfferReferenceProtection
{
    Task<bool> ProtectAsync(Guid offerId, CancellationToken cancellationToken);
}
