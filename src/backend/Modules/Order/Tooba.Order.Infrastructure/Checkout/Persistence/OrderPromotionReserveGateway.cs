using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Contracts-only adapter. No owner database, fabricated approval, price interpretation or
/// terminal claim calls. Unknown/error without durable receipt is never a rejected operation.</summary>
internal sealed class OrderPromotionReserveGateway(IEnumerable<IPromotionAcceptedReserveV2> promotions) : IOrderPromotionReserveGateway
{
    public async Task<OrderVerifiedPromotionPlan?> VerifyAcceptedAsync(AcceptOrderPromotionIntent input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null || input is null) return null;
        var providers = promotions.Take(2).ToArray();
        if (providers.Length != 1) return null;
        var request = Request(input.Key, input.CartVersion, input.IntentSchemaVersion, input.AcceptedPlanFingerprint,
            input.PolicyVersion, input.Material);
        var verified = await providers[0].VerifyAcceptedAsync(request, Identity(input.Material), token);
        return verified is not null && verified.ActorUserId != Guid.Empty && verified.CustomerId != Guid.Empty
            ? new(input.Key, input.CartVersion, input.IntentSchemaVersion, verified.ActorUserId, verified.CustomerId,
                input.AcceptedPlanFingerprint, input.PolicyVersion, input.Material) : null;
    }

    public async Task<OrderPromotionReserveResult> ReserveAsync(OrderPromotionReserveAuthority authority, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (System.Transactions.Transaction.Current is not null || authority is null) return new(OrderPromotionReserveOutcome.UnknownOutcome);
        var providers = promotions.Take(2).ToArray();
        if (providers.Length != 1) return new(OrderPromotionReserveOutcome.UnknownOutcome);
        var key = new OrderPromotionReserveLookup(authority.OperationId, authority.IntentId, authority.ClaimId,
            authority.CheckoutId, authority.CartId);
        var request = Request(key, authority.CartVersion, authority.IntentSchemaVersion, authority.AcceptedPlanFingerprint,
            authority.PolicyVersion, authority.Material);
        var result = await providers[0].ReserveAcceptedAsync(request, Identity(authority.Material), authority.CustomerId, token);
        if (result?.Receipt is not { } receipt || receipt.OperationId != authority.OperationId || receipt.ClaimId != authority.ClaimId)
            return new(OrderPromotionReserveOutcome.UnknownOutcome);
        if (receipt.Claim is { Status: PromotionClaimStatus.Reserved, Version: 1 } claim
            && claim.ClaimId == receipt.ClaimId && claim.CheckoutId == authority.CheckoutId
            && claim.ExpiresAt == authority.Material.ValidUntil && receipt.EventId is Guid evt && evt != Guid.Empty
            && receipt.RejectionCode is null && result.ErrorCode is null)
            return new(OrderPromotionReserveOutcome.Reserved, new(receipt.OperationId, receipt.ClaimId,
                claim.CheckoutId, claim.Version, claim.ExpiresAt, evt, null));
        if (receipt.Claim is null && receipt.EventId is null && receipt.RejectionCode is { } code
            && code is (PromotionErrorCodes.CheckoutV2Stale or PromotionErrorCodes.CheckoutV2Capacity or PromotionErrorCodes.CheckoutV2Conflict)
            && result.ErrorCode == code)
            return new(OrderPromotionReserveOutcome.Rejected, new(receipt.OperationId, receipt.ClaimId, null, null, null, null, code));
        return new(OrderPromotionReserveOutcome.UnknownOutcome);
    }

    private static PromotionAcceptedReserveIdentity Identity(OrderPromotionAcceptedMaterial material) =>
        new(material.Scope.DeploymentId, material.Scope.Edition, material.Scope.TenantId, material.Scope.StoreId,
            material.Scope.Market, material.PolicyFingerprint, material.PlanId, material.Generation, material.Currency,
            material.CurrencyScale, material.ValidFrom, material.ValidUntil, material.AcceptanceReference);

    private static ReservePromotionClaimRequest Request(OrderPromotionReserveLookup key, int cartVersion,
        int schemaVersion, string planFingerprint, long policyVersion, OrderPromotionAcceptedMaterial material)
    {
        var choices = material.Selections;
        return new(key.OperationId, key.ClaimId, key.CheckoutId, key.IntentId, key.CartId, cartVersion, schemaVersion,
            planFingerprint, policyVersion, new(choices.Payment is { } p ? new(p.Currency, p.MethodId) : null,
                choices.ShippingSelectionRevision, choices.Gifts.Select(x => new CheckoutGiftSelection(x.CampaignId,
                    x.RevisionId, x.TermsFingerprint, x.BenefitId, x.RowId, x.EffectiveCommitmentId, x.CompositionFingerprint)).ToArray(),
                choices.ProtectedCouponReference));
    }
}
