using Microsoft.EntityFrameworkCore;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Application.Offers.Mappings;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Domain.Aggregates;
using Tooba.Offer.Infrastructure.Persistence;

namespace Tooba.Offer.Infrastructure.Adapters;

/// <summary>
/// Offer-owned authoritatively persisted gift capability facts and Inventory-backed availability.
/// Unknown identities and missing stock fail closed; nothing is fabricated.
/// </summary>
public sealed class OfferGiftEligibilityLookup(
    OfferDbContext db,
    IInventoryAvailabilityGateway inventory) : IOfferGiftEligibilityLookup
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, OfferIdentityCapabilityFact>?> GetOfferFactsBatchAsync(
        IReadOnlyCollection<Guid> offerIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, OfferIdentityCapabilityFact>();
        foreach (var chunk in offerIds.Where(id => id != Guid.Empty).Distinct().Chunk(200))
        {
            var rows = await db.Offers.AsNoTracking().Where(o => chunk.Contains(o.OfferId)).ToListAsync(cancellationToken);
            foreach (var row in rows)
                result.Add(row.OfferId, new(row.ToReference(), Fact(row.OfferId, row.Status, row.SaleCapable, row.GiftCapable)));
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<OfferGiftEligibilityFact> GetOfferGiftEligibilityAsync(
        Guid offerId,
        CancellationToken cancellationToken)
    {
        if (offerId == Guid.Empty)
        {
            return Missing(offerId);
        }

        var row = await db.Offers.AsNoTracking()
            .Where(o => o.OfferId == offerId)
            .Select(o => new { o.OfferId, o.Status, o.SaleCapable, o.GiftCapable })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null
            ? Missing(offerId)
            : Fact(row.OfferId, row.Status, row.SaleCapable, row.GiftCapable);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, OfferGiftEligibilityFact>> GetOfferGiftEligibilityBatchAsync(
        IReadOnlyCollection<Guid> offerIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, OfferGiftEligibilityFact>();
        if (offerIds is null || offerIds.Count == 0)
        {
            return result;
        }

        var ids = offerIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        foreach (var id in offerIds.Where(id => id == Guid.Empty).Distinct())
        {
            result[id] = Missing(id);
        }

        if (ids.Length == 0)
        {
            return result;
        }

        var rows = await db.Offers.AsNoTracking()
            .Where(o => ids.Contains(o.OfferId))
            .Select(o => new { o.OfferId, o.Status, o.SaleCapable, o.GiftCapable })
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            result[row.OfferId] = Fact(row.OfferId, row.Status, row.SaleCapable, row.GiftCapable);
        }

        foreach (var id in ids.Where(id => !result.ContainsKey(id)))
        {
            result[id] = Missing(id);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<OfferGiftAvailabilityFact> GetOfferGiftAvailabilityAsync(
        Guid offerId,
        CancellationToken cancellationToken)
    {
        if (offerId == Guid.Empty)
        {
            return new OfferGiftAvailabilityFact(offerId, false, false, false, 0m,
                OfferBundleContractReasons.OfferNotFound);
        }

        var row = await db.Offers.AsNoTracking()
            .Where(o => o.OfferId == offerId)
            .Select(o => new { o.OfferId, o.Status, o.GiftCapable })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return new OfferGiftAvailabilityFact(offerId, false, false, false, 0m,
                OfferBundleContractReasons.OfferNotFound);
        }

        if (!row.GiftCapable || row.Status != Domain.ValueObjects.OfferStatus.Active)
        {
            return new OfferGiftAvailabilityFact(offerId, true, row.GiftCapable, false, 0m,
                OfferBundleContractReasons.GiftNotEligible);
        }

        InventoryAvailability? availability;
        try
        {
            availability = await inventory.GetAvailabilityAsync(offerId, cancellationToken);
        }
        catch (Exception)
        {
            return new OfferGiftAvailabilityFact(offerId, true, true, false, 0m,
                OfferBundleContractReasons.SourceUnavailable);
        }

        if (availability is null || availability.Available <= 0m)
        {
            return new OfferGiftAvailabilityFact(offerId, true, true, false, 0m,
                OfferBundleContractReasons.GiftUnavailable);
        }

        return new OfferGiftAvailabilityFact(offerId, true, true, true, availability.Available, null);
    }

    private static OfferGiftEligibilityFact Missing(Guid offerId) =>
        new(offerId, false, false, false, false, OfferBundleContractReasons.OfferNotFound);

    private static OfferGiftEligibilityFact Fact(
        Guid offerId,
        Domain.ValueObjects.OfferStatus status,
        bool saleCapable,
        bool giftCapable)
    {
        var eligible = giftCapable && status == Domain.ValueObjects.OfferStatus.Active;
        var reason = eligible ? null
            : !giftCapable ? OfferBundleContractReasons.GiftNotEligible
            : OfferBundleContractReasons.GiftNotEligible;
        return new OfferGiftEligibilityFact(offerId, true, saleCapable, giftCapable, eligible, reason);
    }
}
