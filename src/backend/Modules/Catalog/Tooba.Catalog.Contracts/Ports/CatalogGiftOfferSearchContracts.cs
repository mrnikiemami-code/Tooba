namespace Tooba.Catalog.Contracts.Ports;

/// <summary>Bounded Catalog-owned variant search for the Offer gift-capability picker.</summary>
public interface ICatalogGiftOfferSearchLookup
{
    /// <summary>Maximum number of identities exchanged across the owner boundary. No partial set
    /// can be represented as a complete match; a null result requires a narrower search.</summary>
    public const int MaximumMatches = 2000;

    /// <summary>Finds exact matching variant identities by actual product title, variant code or attribute label.
    /// An optional owner-provided variant scope restricts the query before the bounded result.</summary>
    Task<IReadOnlyList<Guid>?> FindMatchingVariantIdsAsync(string search,
        IReadOnlyCollection<Guid>? scopedVariantIds, CancellationToken cancellationToken);
}
