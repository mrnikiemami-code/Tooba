using Microsoft.EntityFrameworkCore;
using Tooba.Tax.Contracts.Ports;
using Tooba.Tax.Infrastructure.Persistence;

namespace Tooba.Tax.Infrastructure.Adapters;

/// <summary>Positive evidence from Tax's own classifications.</summary>
public sealed class OfferTaxReferenceReader(TaxDbContext db) : IOfferTaxReferenceReader
{
    /// <inheritdoc />
    public Task<bool> HasTaxReferenceAsync(Guid offerId, CancellationToken cancellationToken) =>
        db.OfferClassifications.AsNoTracking().AnyAsync(row => row.OfferId == offerId, cancellationToken);
}
