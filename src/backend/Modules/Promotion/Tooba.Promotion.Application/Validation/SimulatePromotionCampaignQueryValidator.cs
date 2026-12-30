using FluentValidation;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Validation;

/// <summary>Transport shape only. The handler and owner reader independently enforce authority,
/// current persisted revision, bounded choices and verified economics.</summary>
public sealed class SimulatePromotionCampaignQueryValidator : AbstractValidator<SimulatePromotionCampaignQuery>
{
    public SimulatePromotionCampaignQueryValidator()
    {
        RuleFor(x => x.Input).Must(ValidInput).WithErrorCode(PromotionErrorCodes.CheckoutV2Invalid);
    }

    internal static bool ValidInput(CampaignSimulatorRequest? input)
    {
        if (input is null || input.RevisionId == Guid.Empty || input.CampaignRevision <= 0
            || input.TermsFingerprint is not { Length: 64 }
            || !input.TermsFingerprint.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')) return false;

        return input.Mode switch
        {
            "actual-cart" => input.Scenario is null && input.Cart is { GuestSecret: null } cart && cart.CartId != Guid.Empty
                && cart.ExpectedCartVersion > 0 && PromotionCheckoutV2Validation.ValidPayment(cart.Payment)
                && cart.ShippingSelectionRevision is not <= 0 && cart.ProtectedCouponReference != Guid.Empty,
            "hypothetical" => input.Cart is null && input.Scenario is { } scenario
                && scenario.ScenarioId != Guid.Empty && scenario.EvaluatedAt != default
                && scenario.EvaluatedAt.Offset == TimeSpan.Zero && scenario.EvaluatedAt.UtcTicks % 10 == 0,
            _ => false
        };
    }
}
