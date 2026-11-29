using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Offer.Contracts.ReturnPolicy;

namespace Tooba.Offer.Application.Offers.Queries.GetOfferReturnPolicy;

/// <summary>Read the same effective governance used by Offer creation and checkout.</summary>
public sealed record GetOfferReturnPolicyQuery : IRequest<Result<OfferReturnPolicyReference>>;

/// <summary>Read-only policy projection for a new Offer, never a client-owned default.</summary>
public sealed record OfferReturnPolicyReference(
    int DefaultReturnWindowDays,
    bool SellerCanOverrideReturnPolicy,
    int MinReturnWindowDays,
    int MaxReturnWindowDays,
    bool AllowNonReturnableOffers);

internal sealed class GetOfferReturnPolicyHandler(IReturnPolicyResolver resolver)
    : IRequestHandler<GetOfferReturnPolicyQuery, Result<OfferReturnPolicyReference>>
{
    public Task<Result<OfferReturnPolicyReference>> Handle(
        GetOfferReturnPolicyQuery request, CancellationToken cancellationToken)
    {
        var options = resolver.Options;
        return Task.FromResult(Result.Success(new OfferReturnPolicyReference(
            options.DefaultReturnWindowDays, options.SellerCanOverrideReturnPolicy,
            options.MinReturnWindowDays, options.MaxReturnWindowDays, options.AllowNonReturnableOffers)));
    }
}
