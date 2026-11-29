namespace Tooba.Tax.Contracts.Ports;

/// <summary>Tax-owned positive reference evidence; Offer never reads Tax storage directly.</summary>
public interface IOfferTaxReferenceReader
{
    /// <summary>Returns true for a persisted Offer tax classification.</summary>
    Task<bool> HasTaxReferenceAsync(Guid offerId, CancellationToken cancellationToken);
}
