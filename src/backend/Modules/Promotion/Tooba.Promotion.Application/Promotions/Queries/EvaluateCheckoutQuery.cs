using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>بررسی داخلی سبد بدون انتخاب برنده و بدون نوشتن در دفتر مصرف.</summary>
public sealed record EvaluateCheckoutQuery(CheckoutAssessmentRequest Input) : IRequest<Result<CheckoutAssessment>>
{
    /// <inheritdoc />
    public override string ToString() => nameof(EvaluateCheckoutQuery);
}

/// <summary>احراز از مسیر مشترک سبد و تقلیل پاسخ به وضعیت قابل‌انتقال.</summary>
public sealed class EvaluateCheckoutQueryHandler(ICampaignFullRewardBatchReader reader, ICurrentAuthenticatedUser user)
    : IRequestHandler<EvaluateCheckoutQuery, Result<CheckoutAssessment>>
{
    /// <inheritdoc />
    public Task<Result<CheckoutAssessment>> Handle(EvaluateCheckoutQuery request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync<CheckoutAssessment>(async () =>
        {
            token.ThrowIfCancellationRequested();
            var input = request.Input;
            var authenticated = user.IsAuthenticated;
            var buyer = user.UserId;
            if (input is null || input.CartId == Guid.Empty || input.ExpectedCartVersion <= 0
                || input.GuestSecret is { Length: > 256 } || !PromotionCheckoutV2Validation.ValidPayment(input.Payment)
                || input.ShippingSelectionRevision is <= 0 || input.ProtectedCouponReference == Guid.Empty)
                throw InvalidRequest();
            if (authenticated != buyer.HasValue || buyer == Guid.Empty
                || (!authenticated && string.IsNullOrWhiteSpace(input.GuestSecret)))
                throw Unavailable();

            var payment = input.Payment is { } choice
                ? new CampaignSelectedPaymentMethod(input.CartId, input.ExpectedCartVersion, choice.Currency, choice.MethodId)
                : null;
            var batch = await reader.ReadCompleteAsync(input.CartId, input.ExpectedCartVersion, buyer,
                input.GuestSecret, payment, input.GiftSelections, token,
                input.ShippingSelectionRevision, input.ProtectedCouponReference);
            token.ThrowIfCancellationRequested();
            if (authenticated != user.IsAuthenticated || buyer != user.UserId || batch.Eligibility.CartId != input.CartId)
                throw Unavailable();
            var status = Assess(input, batch, token);
            return new CheckoutAssessment(status, status == CheckoutAssessmentStatus.ChoiceRequired ? batch.ChoiceRequirements : null);
        });

    private static ContractOperationException InvalidRequest() =>
        new(PromotionErrorCodes.CheckoutV2Invalid);

    private static ContractOperationException Unavailable() =>
        new(PromotionErrorCodes.CheckoutV2Unavailable);

    private static CheckoutAssessmentStatus Assess(CheckoutAssessmentRequest input,
        CampaignRewardBatchPreparation batch, CancellationToken token)
    {
        if (batch.Eligibility.CartVersion != input.ExpectedCartVersion)
            return CheckoutAssessmentStatus.RepriceRequired;
        if (batch.RequestStatus == "EVALUATION_RESOURCE_LIMIT")
            return CheckoutAssessmentStatus.ResourceLimit;
        var decisions = batch.Eligibility.Decisions;
        if (batch.RequestStatus is not null || batch.GiftChoiceRequestStatus is not null
            || batch.Composition is not { Complete: true, Selections: { } selections } composition
            || batch.ChoiceRequirements is null || decisions.Count != batch.Candidates.Count
            || input.ProtectedCouponReference.HasValue || selections.ShippingGroups is null || selections.CartId != input.CartId
            || selections.CartVersion != input.ExpectedCartVersion || selections.ShippingSelectionRevision != input.ShippingSelectionRevision
            || (input.ShippingSelectionRevision.HasValue ? selections.ShippingGroups.Count == 0 : selections.ShippingGroups.Count != 0)
            || selections.Payment != (input.Payment is { } payment
                ? new CampaignSelectedPaymentMethod(input.CartId, input.ExpectedCartVersion, payment.Currency, payment.MethodId) : null)
            || input.Payment is { } method && !composition.Currencies.Contains(method.Currency))
            return CheckoutAssessmentStatus.IncompleteFacts;

        // The full S13 batch maps each verified decision in order. A targeted or
        // truncated projection cannot establish that no campaign is eligible.
        var seen = new HashSet<(string Currency, Guid RevisionId)>();
        var positive = false;
        for (var i = 0; i < decisions.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var candidate = batch.Candidates[i];
            var decision = decisions[i];
            if (decision != candidate.Eligibility || decision.Eligible is null || decision.CampaignId == Guid.Empty
                || decision.RevisionId == Guid.Empty || decision.CampaignRevision <= 0
                || decision.Currency is not { Length: 3 } || decision.Currency.Any(c => c is < 'A' or > 'Z')
                || !seen.Add((decision.Currency, decision.RevisionId)))
                return CheckoutAssessmentStatus.IncompleteFacts;
            if (decision.Eligible == false)
            {
                if (candidate.Status != "NOT_ELIGIBLE") return CheckoutAssessmentStatus.IncompleteFacts;
                continue;
            }
            if (candidate.Terms is null || candidate.PayloadHash is null || candidate.Facts is null
                || candidate.Facts.UnresolvedGates.Count != 0 || candidate.Terms.HasCoupon
                || candidate.Terms.Document.Limits?.ClaimPolicy == "code")
                return CheckoutAssessmentStatus.IncompleteFacts;
            positive = true;
        }
        // Explicit owner choices were verified independently of rule stamps. Never
        // return choice identities for a foreign cart or a negative/unknown batch.
        if (batch.ChoiceRequirements.Count > 0)
            return positive && batch.ChoiceRequirements.All(c => c.CartId == input.CartId
                && c.CartVersion == input.ExpectedCartVersion && composition.Currencies.Contains(c.Currency)
                && c.Options.Count is >= 1 and <= 20)
                ? CheckoutAssessmentStatus.ChoiceRequired : CheckoutAssessmentStatus.IncompleteFacts;
        return positive ? CheckoutAssessmentStatus.PolicyBlocked : CheckoutAssessmentStatus.NoEligible;
    }
}
