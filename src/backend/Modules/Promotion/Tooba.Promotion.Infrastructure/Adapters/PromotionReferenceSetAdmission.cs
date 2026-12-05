using Tooba.BuildingBlocks;
using Tooba.Fulfillment.Contracts.Shipping;
using Tooba.Party.Contracts.Ports;
using Tooba.Payment.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Adapters;

/// <summary>Small reference admission through canonical owner contracts, not foreign persistence.</summary>
internal sealed class PromotionReferenceSetAdmission(ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, ISellerReferenceLookup sellers, ICurrencyReferenceReader currencies,
    IShippingMethodReferenceLookup shipping, IPaymentMethodReferenceLookup payment) : IPromotionReferenceSetAdmission
{
/// <summary>Promotion infrastructure public member.</summary>
    public async Task RequireEligibleAsync(PromotionReferenceSetOperands operands, Guid? actualOwnerSellerId, CancellationToken token)
    {
        operands.RequireValid();
        var edition = commerce.Current?.Edition.Edition;
        if (edition is not (ToobaEdition.Marketplace or ToobaEdition.SingleStore)) Reject();
        if (operands.SellerId is Guid seller)
        {
            if (edition != ToobaEdition.Marketplace || (actualOwnerSellerId is Guid owner && seller != owner)) Reject();
            var found = await sellers.ResolveAsync([seller], token);
            if (found.IsFailure) throw new SemanticException(found.FirstError);
            if (found.Value.Count != 1 || found.Value[0] != seller) Reject();
        }
        switch (operands.Fact)
        {
            case "market":
                var current = storeCommerce.Current;
                if (string.IsNullOrWhiteSpace(current?.Market)) Reject();
                var allowed = current!.AllowedMarkets ?? [current.Market!];
                if (allowed.Count is < 1 or > 200 || !allowed.Contains(current.Market!, StringComparer.Ordinal)
                    || allowed.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 16)
                    || allowed.Distinct(StringComparer.Ordinal).Count() != allowed.Count
                    || operands.Codes!.Any(x => !allowed.Contains(x, StringComparer.Ordinal))) Reject();
                break;
            case "currency":
                var active = await currencies.ListActiveAsync(token);
                var known = active.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);
                if (operands.Codes!.Any(x => !known.Contains(x))) Reject();
                break;
            case "shipping_method":
                foreach (var batch in operands.Codes!.Chunk(20))
                    if (!batch.ToHashSet(StringComparer.Ordinal).SetEquals(await shipping.ResolveActiveAsync(batch, token))) Reject();
                break;
            case "payment_method":
                foreach (var batch in operands.PaymentMethodIds!.Chunk(20))
                    if (!batch.ToHashSet().SetEquals(await payment.ResolveActiveAsync(batch, token))) Reject();
                break;
            case "weekday":
                break;
            default:
                Reject();
                break;
        }
    }

    private static void Reject() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
