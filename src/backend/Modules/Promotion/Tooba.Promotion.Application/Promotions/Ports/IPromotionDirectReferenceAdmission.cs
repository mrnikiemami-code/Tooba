namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Checks direct reference identities through their owning modules.
/// Only a trusted authenticated use case may supply seller scope and locale.
/// Existence admission is not a durable Offer deletion lock.</summary>
public interface IPromotionDirectReferenceAdmission
{
    Task RequireEligibleAsync(string fact, string locale, Guid? sellerPartyId,
        IReadOnlyCollection<Guid> ids, CancellationToken token);
}
