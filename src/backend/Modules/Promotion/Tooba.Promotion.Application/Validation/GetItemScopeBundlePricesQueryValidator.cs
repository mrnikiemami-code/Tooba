using FluentValidation;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Application.Validation;

/// <summary>Reject untrusted malformed or oversized exact-key requests before any owner reads.</summary>
public sealed class GetItemScopeBundlePricesQueryValidator : AbstractValidator<GetItemScopeBundlePricesQuery>
{
    public GetItemScopeBundlePricesQueryValidator()
    {
        RuleFor(x => x.Request).Must(r => r is not null && r.OwnerSellerId != Guid.Empty
            && r.Currency is { Length: 3 } && r.Currency.All(c => c is >= 'A' and <= 'Z')
            && r.BundleRevisions is { Count: >= 1 and <= CampaignScopedPriceMatrix.MaximumOffers }
            && r.BundleRevisions.All(k => k is not null && k.BundleId != Guid.Empty && k.BundleRevision > 0)
            && r.BundleRevisions.Distinct().Count() == r.BundleRevisions.Count)
            .WithErrorCode(PromotionErrorCodes.BenefitSelectionInvalid);
    }
}
