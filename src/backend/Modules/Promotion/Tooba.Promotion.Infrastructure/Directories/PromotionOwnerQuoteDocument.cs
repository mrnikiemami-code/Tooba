using System.Globalization;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// The actual authorized owner signs quote-facts using the existing verified mount.
// No issuer, new signing secret, fallback to accepted-facts, or capture fabricated by Promotion.
internal sealed record PromotionOwnerQuoteDocument(string Purpose, CampaignQuoteOwnerEvidence Owner,
    CampaignOwnerSelectionCapture Selection, CampaignLegacyQuoteShadowCapture? LegacyShadow = null)
{
    public override string ToString() => "[owner quote facts]";
}

internal static class PromotionOwnerQuoteCapture
{
    internal static string Fingerprint(CampaignPolicyScope scope, Guid actor, int channel,
        CheckoutAssessmentRequest request, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        using var w = new CampaignCanonicalWriter("tooba.promotion.owner.quote-facts.v1", budget, ct);
        w.Scope(scope); w.Id(actor); w.Number(channel); w.Id(request.CartId); w.Number(request.ExpectedCartVersion);
        w.Text(request.Payment?.Currency); w.Id(request.Payment?.MethodId);
        w.Number(request.ShippingSelectionRevision); w.Id(request.ProtectedCouponReference);
        foreach (var g in w.SortedUnique(request.GiftSelections!, g => (g.CampaignId, g.RevisionId, g.BenefitId, g.RowId),
            Comparer<(Guid, Guid, Guid, Guid)>.Default))
        {
            w.Id(g.CampaignId); w.Id(g.RevisionId); w.Text(g.TermsFingerprint); w.Id(g.BenefitId);
            w.Id(g.RowId); w.Id(g.EffectiveCommitmentId); w.Text(g.CompositionFingerprint);
        }
        return w.Complete();
    }

    internal static bool Matches(PromotionOwnerQuoteDocument? document, CampaignPolicyScope scope, Guid actor, int channel,
        CheckoutAssessmentRequest request, string key, DateTimeOffset now)
    {
        if (document is not { Purpose: "quote-facts", Owner: { Complete: true, Window: not null, Subject: not null,
                Proofs: not null, Publications: not null, Consents: not null, Reversals: not null, Ttl: not null, Payment: not null },
                Selection: { Authority: not null, Capacity: not null } c })
            return false;
        var owner = document.Owner; var h = owner.Window; var a = c.Authority;
        return owner.RequestFingerprint == key && CampaignCanonicalWriter.IsFingerprint(key)
            && CampaignCanonicalWriter.IsFingerprint(c.PartitionVersion) && owner.PartitionVersion == c.PartitionVersion
            && CampaignCanonicalWriter.IsFingerprint(c.PaidMaterialFingerprint)
            && CampaignCanonicalWriter.IsFingerprint(owner.InvocationBaselineFingerprint)
            && PromotionOwnerApprovalProjection.Window(owner.ApprovalReference, h.ValidFrom, h.ValidUntil, now)
            && c.CapturedAt.Offset == TimeSpan.Zero && c.CapturedAt.UtcTicks % 10 == 0
            && c.CapturedAt >= h.ValidFrom && c.CapturedAt < h.ValidUntil && c.CapturedAt <= now
            && h.Scope == scope && h.CartId == request.CartId && h.CartVersion == request.ExpectedCartVersion
            && h.Generation > 0 && h.Policy is { Version: > 0 } && CampaignCanonicalWriter.IsFingerprint(h.Policy.Fingerprint)
            && owner.Subject is { ActorUserId: Guid buyer, CustomerId: Guid customer, GuestBinding: null }
            && buyer == actor && actor != Guid.Empty && customer != Guid.Empty
            && owner.ProtectedCouponReference == request.ProtectedCouponReference
            && owner.Payment.MethodId == request.Payment?.MethodId
            && a is { Complete: true, Resources: not null } && a.Scope == scope && a.CartId == h.CartId
            && a.CartVersion == h.CartVersion && a.EvaluatedAt == c.CapturedAt && a.SalesChannel == channel
            && a.Currency.IsValid && (request.Payment is null || request.Payment.Currency == a.Currency.Code)
            && a.ShippingSelectionRevision == request.ShippingSelectionRevision && a.CurrentApprovedPolicy == h.Policy
            && a.BaselineFingerprint == owner.InvocationBaselineFingerprint
            && c.Capacity is { Complete: true, Entries: not null } && c.Capacity.Currency == a.Currency
            && c.Capacity.BaselineFingerprint == a.BaselineFingerprint;
    }

    internal static bool SubjectMatches(CampaignQuoteOwnerEvidence owner, PromotionFinancialSubjectDocument subject,
        CampaignRewardWorkBudget budget)
    {
        var h = owner.Window;
        if (subject.Scope != h.Scope || owner.Subject != new CampaignPlanSubject(subject.ActorUserId, subject.CustomerId, null)
            || subject.ValidFrom > h.ValidFrom || subject.ValidUntil < h.ValidUntil) return false;
        budget.ChargeWork(owner.Proofs.Count);
        var proofs = owner.Proofs.Where(p => p is not null && p.Kind == CampaignAcceptedProofKind.Customer
            && p.Key == subject.CustomerId.ToString("N")).Take(2).ToArray();
        return proofs.Length == 1 && proofs[0].Reference == subject.ApprovalReference
            && proofs[0].Version == subject.Version.ToString(CultureInfo.InvariantCulture);
    }
}
