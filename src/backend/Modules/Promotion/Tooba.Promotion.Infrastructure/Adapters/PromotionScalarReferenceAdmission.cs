using Tooba.BuildingBlocks;
using Tooba.Party.Contracts.Ports;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Adapters;

/// <summary>Checks configured currency precision and seller scope without querying foreign schemas.</summary>
internal sealed class PromotionScalarReferenceAdmission(ICurrentCommerceContext commerce, ISellerReferenceLookup sellers,
    ICurrencyReferenceReader currencies) : IPromotionScalarReferenceAdmission
{
/// <summary>Promotion infrastructure public member.</summary>
    public async Task RequireEligibleAsync(PromotionScalarOperands operands, Guid? actualOwnerSellerId, CancellationToken token)
    {
        operands.RequireValid();
        var edition = commerce.Current?.Edition.Edition;
        if (edition is not (ToobaEdition.Marketplace or ToobaEdition.SingleStore)) Reject();
        if (operands.SellerId is Guid seller)
        {
            if (edition != ToobaEdition.Marketplace || (actualOwnerSellerId is Guid owner && owner != seller)) Reject();
            var result = await sellers.ResolveAsync([seller], token);
            if (result.IsFailure) throw new SemanticException(result.FirstError);
            if (result.Value.Count != 1 || result.Value[0] != seller) Reject();
        }
        if (operands.Currency is string code)
        {
            var active = await currencies.ListActiveAsync(token);
            var row = active.SingleOrDefault(x => x.Code == code);
            if (row is null || row.DecimalPlaces is < 0 or > 4) Reject();
            var scale = row!.DecimalPlaces;
            if ((operands.Value is decimal value && decimal.Round(value, scale) != value)
                || (operands.UpperValue is decimal upper && decimal.Round(upper, scale) != upper)) Reject();
        }
    }

    private static void Reject() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
