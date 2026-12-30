using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Canonical command intent hashes for receipt replay. Caller is the verified owner service,
/// optionally with buyer binding. OperationId, request trace, guest secret and current clock are excluded.</summary>
public static class CampaignClaimIntentHash
{
    /// <summary>اثر انگشت قطعی intent رزرو را محاسبه می‌کند.</summary>
    public static string Reserve(CampaignPolicyScope scope, string servicePrincipal, CampaignPlanSubject subject,
        ReservePromotionClaimRequest request, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var w = Begin("reserve", scope, servicePrincipal, subject, request.CheckoutId, request.OrderIntentId,
            request.ClaimId, budget, token);
        CampaignPlanFingerprint.RequiredIds(request.CartId);
        if (request.CartVersion <= 0 || request.IntentSchemaVersion <= 0 || request.PolicyVersion <= 0
            || !CampaignCanonicalWriter.IsFingerprint(request.AcceptedPlanFingerprint) || request.Selections is null)
            CampaignCanonicalWriter.Invalid();
        w.Id(request.CartId); w.Number(request.CartVersion); w.Number(request.IntentSchemaVersion);
        w.Text(request.AcceptedPlanFingerprint); w.Number(request.PolicyVersion);
        var s = request.Selections;
        if (s.Payment is { } payment)
        {
            if (payment.Currency is not { Length: 3 } || payment.Currency.Any(c => c is < 'A' or > 'Z')
                || payment.MethodId == Guid.Empty) CampaignCanonicalWriter.Invalid();
            w.Text(payment.Currency); w.Id(payment.MethodId);
        }
        else { w.Text(null); w.Id(null); }
        if (s.ShippingSelectionRevision is <= 0) CampaignCanonicalWriter.Invalid();
        w.Number(s.ShippingSelectionRevision); w.Id(s.ProtectedCouponReference);
        foreach (var g in w.SortedUnique(s.Gifts, x => (x.RevisionId, x.BenefitId), Comparer<(Guid, Guid)>.Default))
        {
            CampaignPlanFingerprint.RequiredIds(g.CampaignId, g.RevisionId, g.BenefitId, g.RowId, g.EffectiveCommitmentId);
            if (!CampaignCanonicalWriter.IsFingerprint(g.TermsFingerprint)
                || (g.CompositionFingerprint is not null && !CampaignCanonicalWriter.IsFingerprint(g.CompositionFingerprint)))
                CampaignCanonicalWriter.Invalid();
            w.Id(g.CampaignId); w.Id(g.RevisionId); w.Text(g.TermsFingerprint); w.Id(g.BenefitId);
            w.Id(g.RowId); w.Id(g.EffectiveCommitmentId); w.Text(g.CompositionFingerprint);
        }
        return w.Complete();
    }

    /// <summary>اثر انگشت قطعی intent مصرف را محاسبه می‌کند.</summary>
    public static string Commit(CampaignPolicyScope scope, string servicePrincipal, CampaignPlanSubject? subject,
        CommitPromotionClaimRequest request, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var w = Begin("commit", scope, servicePrincipal, subject, request.CheckoutId, request.OrderIntentId,
            request.ClaimId, budget, token);
        CampaignPlanFingerprint.RequiredIds(request.OrderId, request.FinalOrderEventId);
        if (request.ExpectedClaimVersion <= 0) CampaignCanonicalWriter.Invalid();
        w.Number(request.ExpectedClaimVersion); w.Id(request.OrderId); w.Id(request.FinalOrderEventId);
        return w.Complete();
    }

    /// <summary>اثر انگشت قطعی intent آزادسازی را محاسبه می‌کند.</summary>
    public static string Release(CampaignPolicyScope scope, string servicePrincipal, CampaignPlanSubject? subject,
        ReleasePromotionClaimRequest request, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var w = Begin("release", scope, servicePrincipal, subject, request.CheckoutId, request.OrderIntentId,
            request.ClaimId, budget, token);
        CampaignPlanFingerprint.RequiredIds(request.OrderEventId);
        if (request.ExpectedClaimVersion <= 0
            || request.Reason is not (PromotionClaimReleaseReason.CheckoutCancelled or PromotionClaimReleaseReason.OrderRejected
                or PromotionClaimReleaseReason.Compensation)
            || (request.Reason == PromotionClaimReleaseReason.Compensation && request.OrderId is null))
            CampaignCanonicalWriter.Invalid();
        w.Number(request.ExpectedClaimVersion); w.Id(request.OrderId); w.Id(request.OrderEventId); w.Number((int)request.Reason);
        return w.Complete();
    }

    /// <summary>Internal expiration intent; current clock and observed scan position are not command identity.</summary>
    public static string Expire(CampaignPolicyScope scope, string servicePrincipal, CampaignPlanSubject subject,
        Guid checkoutId, Guid orderIntentId, Guid claimId, long expectedVersion,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        using var w = Begin("expire", scope, servicePrincipal, subject, checkoutId, orderIntentId, claimId, budget, token);
        if (expectedVersion <= 0) CampaignCanonicalWriter.Invalid();
        w.Number(expectedVersion);
        return w.Complete();
    }

    /// <summary>Stable reaper operation per immutable claim/version and scope, not per retry, process or clock.</summary>
    public static Guid ExpireOperationId(CampaignPolicyScope scope, Guid claimId, long expectedVersion,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        CampaignPlanFingerprint.RequiredIds(claimId);
        if (expectedVersion <= 0) CampaignCanonicalWriter.Invalid();
        using var w = new CampaignCanonicalWriter("tooba.promotion.claim.expire-operation.v1", budget, token);
        w.Scope(scope); w.Id(claimId); w.Number(expectedVersion);
        var id = Guid.ParseExact(w.Complete()[..32], "N");
        CampaignPlanFingerprint.RequiredIds(id);
        return id;
    }

    private static CampaignCanonicalWriter Begin(string operation, CampaignPolicyScope scope, string servicePrincipal,
        CampaignPlanSubject? subject, Guid checkout, Guid orderIntent, Guid claim, ICampaignCompositionWorkBudget budget,
        CancellationToken token)
    {
        CampaignPlanFingerprint.RequiredIds(checkout, orderIntent, claim);
        CampaignPlanFingerprint.RequiredText(servicePrincipal);
        var w = new CampaignCanonicalWriter("tooba.promotion.intent", budget, token);
        try
        {
            w.Text(operation); w.Scope(scope); w.Text(servicePrincipal); w.Flag(subject is not null);
            if (subject is not null) CampaignPlanFingerprint.WriteSubject(w, subject);
            w.Id(checkout); w.Id(orderIntent); w.Id(claim);
            return w;
        }
        catch { w.Dispose(); throw; }
    }
}
