using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Validation;

/// <summary>In-process V2 request-shape validation. Authority, policy and economic verification are separate.</summary>
public static class PromotionCheckoutV2Validation
{
    public static bool ValidPayment(CheckoutPaymentSelection? choice) => choice is null
        || (choice.MethodId != Guid.Empty && choice.Currency is { Length: 3 }
            && choice.Currency.All(c => c is >= 'A' and <= 'Z'));

    /// <summary>Freeze exactly the pre-acceptance selections, without creating intent or acceptance identifiers.</summary>
    public static CheckoutAssessmentRequest FreezeQuote(CheckoutAssessmentRequest input, int maxGiftSelections)
    {
        if (input is null || maxGiftSelections <= 0 || input.CartId == Guid.Empty || input.ExpectedCartVersion <= 0
            || input.GuestSecret is { Length: > 256 } || !ValidPayment(input.Payment)
            || input.ShippingSelectionRevision is <= 0 || input.ProtectedCouponReference == Guid.Empty
            || input.GiftSelections?.Count > maxGiftSelections)
            throw Invalid();

        var rows = input.GiftSelections ?? [];
        var gifts = rows.Take(maxGiftSelections == int.MaxValue ? int.MaxValue : maxGiftSelections + 1).ToArray();
        if (gifts.Length != rows.Count || gifts.Length > maxGiftSelections) throw Invalid();
        var keys = new HashSet<(Guid RevisionId, Guid BenefitId)>();
        foreach (var gift in gifts)
        {
            if (gift is null || gift.CampaignId == Guid.Empty || gift.RevisionId == Guid.Empty
                || gift.BenefitId == Guid.Empty || gift.RowId == Guid.Empty || gift.EffectiveCommitmentId == Guid.Empty
                || !Fingerprint(gift.TermsFingerprint) || (gift.CompositionFingerprint is not null
                    && !Fingerprint(gift.CompositionFingerprint)) || !keys.Add((gift.RevisionId, gift.BenefitId)))
                throw Invalid();
        }
        return input with { GiftSelections = Array.AsReadOnly(gifts) };
    }

    /// <summary>Freeze selections before I/O. The gift bound must come from the server's technical work budget.</summary>
    public static ReservePromotionClaimRequest FreezeReserve(ReservePromotionClaimRequest input, int maxGiftSelections)
    {
        if (input is null || maxGiftSelections <= 0 || input.OperationId == Guid.Empty || input.ClaimId == Guid.Empty
            || input.CheckoutId == Guid.Empty || input.OrderIntentId == Guid.Empty || input.CartId == Guid.Empty
            || input.CartVersion <= 0 || input.IntentSchemaVersion <= 0 || input.PolicyVersion <= 0
            || !Fingerprint(input.AcceptedPlanFingerprint) || input.GuestSecret is { Length: > 256 }
            || input.Selections is not { } selection || !ValidPayment(selection.Payment)
            || selection.ShippingSelectionRevision is <= 0 || selection.ProtectedCouponReference == Guid.Empty
            || selection.Gifts is null || selection.Gifts.Count > maxGiftSelections)
            throw Invalid();

        var count = selection.Gifts.Count;
        var gifts = selection.Gifts.Take(maxGiftSelections == int.MaxValue ? int.MaxValue : maxGiftSelections + 1).ToArray();
        if (gifts.Length != count || gifts.Length > maxGiftSelections) throw Invalid();
        var keys = new HashSet<(Guid RevisionId, Guid BenefitId)>();
        foreach (var gift in gifts)
        {
            if (gift is null || gift.CampaignId == Guid.Empty || gift.RevisionId == Guid.Empty
                || gift.BenefitId == Guid.Empty || gift.RowId == Guid.Empty || gift.EffectiveCommitmentId == Guid.Empty
                || !Fingerprint(gift.TermsFingerprint) || (gift.CompositionFingerprint is not null
                    && !Fingerprint(gift.CompositionFingerprint)) || !keys.Add((gift.RevisionId, gift.BenefitId)))
                throw Invalid();
        }
        return input with { Selections = selection with { Gifts = Array.AsReadOnly(gifts) } };
    }

    public static void RequireCommit(CommitPromotionClaimRequest input)
    {
        if (input is null || !ValidOperation(input.OperationId, input.ClaimId, input.CheckoutId, input.ExpectedClaimVersion)
            || input.OrderIntentId == Guid.Empty || input.OrderId == Guid.Empty || input.FinalOrderEventId == Guid.Empty)
            throw Invalid();
    }

    public static void RequireRelease(ReleasePromotionClaimRequest input)
    {
        if (input is null || !ValidOperation(input.OperationId, input.ClaimId, input.CheckoutId, input.ExpectedClaimVersion)
            || input.OrderIntentId == Guid.Empty || input.OrderId == Guid.Empty || input.OrderEventId == Guid.Empty
            || input.Reason is not (PromotionClaimReleaseReason.CheckoutCancelled or PromotionClaimReleaseReason.OrderRejected
                or PromotionClaimReleaseReason.Compensation)
            || (input.Reason == PromotionClaimReleaseReason.Compensation && input.OrderId is null))
            throw Invalid();
    }

    public static void RequireRecovery(GetPromotionClaimRequest input)
    {
        if (input is null || input.CheckoutId == Guid.Empty || input.CartId == Guid.Empty
            || input.ClaimId.HasValue == input.OperationId.HasValue
            || input.ClaimId == Guid.Empty || input.OperationId == Guid.Empty || input.GuestSecret is { Length: > 256 })
            throw Invalid();
    }

    private static bool ValidOperation(Guid operation, Guid claim, Guid checkout, long version) =>
        operation != Guid.Empty && claim != Guid.Empty && checkout != Guid.Empty && version > 0;

    private static bool Fingerprint(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static ContractOperationException Invalid() => new(PromotionErrorCodes.CheckoutV2Invalid);
}
