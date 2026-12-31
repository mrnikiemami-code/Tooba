using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Canonical plan identity and fingerprint. Hashes establish equality, not authorization or completeness
/// of owner evidence. Consumers must use fully verified immutable material from the composition input/selected plan.</summary>
public static class CampaignPlanFingerprint
{
    /// <summary>هویت و اثر انگشت قطعی طرح را محاسبه می‌کند.</summary>
    public static CampaignPlanHashes Compute(CampaignPlanMaterial material, ICampaignCompositionWorkBudget budget,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(material);
        material = Freeze(material, budget, token);
        using var id = new CampaignCanonicalWriter("tooba.promotion.plan-id", budget, token);
        WriteHeader(id, material.Header);
        var planId = id.Complete();
        using var w = new CampaignCanonicalWriter("tooba.promotion.plan", budget, token);
        WriteHeader(w, material.Header);
        w.Text(planId);
        WriteSources(w, material);
        WriteRevisions(w, material);
        WriteSelections(w, material);
        WriteEconomics(w, material);
        WriteGates(w, material);
        Nonnegative(material.MerchandiseNetMinor, material.ShippingNetMinor, material.DeferredCreditMinor, material.LoyaltyPoints);
        w.Number(material.MerchandiseNetMinor);
        w.Number(material.ShippingNetMinor);
        w.Number(material.DeferredCreditMinor);
        w.Number(material.LoyaltyPoints);
        return new(planId, w.Complete());
    }

    private static CampaignPlanMaterial Freeze(CampaignPlanMaterial m, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        T[] Copy<T>(IReadOnlyList<T> rows)
        {
            token.ThrowIfCancellationRequested();
            if (rows is null) CampaignCanonicalWriter.Invalid();
            var count = rows.Count;
            budget.ChargeWork(count);
            var copy = rows.Take(count == int.MaxValue ? int.MaxValue : count + 1).ToArray();
            if (copy.Length != count || copy.Any(x => x is null)) CampaignCanonicalWriter.Invalid();
            return copy;
        }
        return m with
        {
            Sources = Copy(m.Sources), PaidLines = Copy(m.PaidLines), Revisions = Copy(m.Revisions),
            Consents = Copy(m.Consents), Shipping = Copy(m.Shipping).Select(s => s with { LineIds = Copy(s.LineIds) }).ToArray(),
            Gifts = Copy(m.Gifts), Allocations = Copy(m.Allocations), Funding = Copy(m.Funding),
            Capacity = Copy(m.Capacity), Gates = Copy(m.Gates)
        };
    }

    /// <summary>Append the canonical owner subject binding to a module-owned fingerprint.</summary>
    public static void WriteSubject(CampaignCanonicalWriter w, CampaignPlanSubject subject)
    {
        if (subject is null || subject.ActorUserId.HasValue == subject.GuestBinding.HasValue) CampaignCanonicalWriter.Invalid();
        w.Id(subject.ActorUserId);
        w.Id(subject.CustomerId);
        w.Id(subject.GuestBinding);
    }

    internal static void WritePolicy(CampaignCanonicalWriter w, CampaignPolicyIdentity policy)
    {
        if (policy is null || policy.Version <= 0 || !CampaignCanonicalWriter.IsFingerprint(policy.Fingerprint))
            CampaignCanonicalWriter.Invalid();
        w.Number(policy.Version);
        w.Text(policy.Fingerprint);
    }

    internal static void WriteHeader(CampaignCanonicalWriter w, CampaignPlanHeader h)
    {
        if (h is null || h.CartVersion <= 0 || h.Generation <= 0
            || !CampaignRewardCurrency.TryCreate(h.Currency, h.CurrencyScale, out _)
            || h.AcceptedFrom >= h.AcceptedUntil) CampaignCanonicalWriter.Invalid();
        w.Scope(h.Scope);
        WriteSubject(w, h.Subject);
        RequiredIds(h.CartId, h.CheckoutId, h.OrderIntentId);
        w.Id(h.CartId); w.Number(h.CartVersion); w.Id(h.CheckoutId); w.Id(h.OrderIntentId);
        w.Text(h.Currency); w.Number(h.CurrencyScale);
        WritePolicy(w, h.Policy); w.Number(h.Generation);
        w.Time(h.AcceptedFrom); w.Time(h.AcceptedUntil);
    }

    private static void WriteSources(CampaignCanonicalWriter w, CampaignPlanMaterial m)
    {
        foreach (var s in w.SortedUnique(m.Sources, x => (x.Authority, x.Reference), TextPairComparer))
        {
            RequiredText(s.Authority, s.Reference, s.Version);
            ValidWindow(s.EffectiveFrom, s.EffectiveTo, m.Header);
            w.Text(s.Authority); w.Text(s.Reference); w.Text(s.Version);
            w.Time(s.EffectiveFrom); w.Time(s.EffectiveTo);
        }
        foreach (var l in w.SortedUnique(m.PaidLines, x => x.LineId, Comparer<Guid>.Default))
        {
            RequiredIds(l.LineId, l.SellerId, l.PriceId);
            RequiredText(l.PriceAuthority, l.PriceVersion);
            ValidWindow(l.PriceValidFrom, l.PriceValidTo, m.Header);
            if (l.Quantity <= 0 || (l.OfferId.HasValue == l.BundleId.HasValue)) CampaignCanonicalWriter.Invalid();
            if (l.BundleId.HasValue)
            {
                if (l.BundleRevision is null or <= 0 || !CampaignCanonicalWriter.IsFingerprint(l.BundleFingerprint)
                    || l.VariantId.HasValue || l.ProductId.HasValue) CampaignCanonicalWriter.Invalid();
            }
            else if (l.VariantId is null || l.ProductId is null || l.BundleRevision is not null || l.BundleFingerprint is not null)
                CampaignCanonicalWriter.Invalid();
            Nonnegative(l.UnitPriceMinor, l.OriginalMinor);
            w.Id(l.LineId); w.Id(l.SellerId); w.Id(l.OfferId); w.Id(l.VariantId); w.Id(l.ProductId);
            w.Id(l.BundleId); w.Number(l.BundleRevision); w.Text(l.BundleFingerprint);
            w.Quantity(l.Quantity, l.QuantityPrecision);
            w.Id(l.PriceId); w.Text(l.PriceAuthority); w.Text(l.PriceVersion); w.Time(l.PriceValidFrom); w.Time(l.PriceValidTo);
            w.Id(l.MerchandisingCampaignId); w.Number(l.UnitPriceMinor); w.Number(l.OriginalMinor);
        }
    }

    private static void WriteRevisions(CampaignCanonicalWriter w, CampaignPlanMaterial m)
    {
        foreach (var r in w.SortedUnique(m.Revisions, x => x.RevisionId, Comparer<Guid>.Default))
        {
            RequiredIds(r.CampaignId, r.RevisionId, r.PromotionId, r.PromotionVersionId);
            if (r.CommercialRevision <= 0 || r.RuleVersion <= 0 || r.PublicationVersion <= 0 || r.Epoch <= 0
                || !CampaignCanonicalWriter.IsFingerprint(r.TermsFingerprint) || !CampaignCanonicalWriter.IsFingerprint(r.PayloadHash))
                CampaignCanonicalWriter.Invalid();
            w.Id(r.CampaignId); w.Id(r.RevisionId); w.Number(r.CommercialRevision);
            w.Id(r.PromotionId); w.Id(r.PromotionVersionId); w.Number(r.RuleVersion);
            w.Text(r.TermsFingerprint); w.Text(r.PayloadHash); w.Id(r.SellerId);
            w.Number(r.PublicationVersion); w.Number(r.Epoch); w.Flag(r.Selected);
        }
        foreach (var c in w.SortedUnique(m.Consents, x => (x.RevisionId, x.SellerId, x.Role), ConsentComparer))
        {
            RequiredIds(c.RevisionId, c.SellerId);
            RequiredText(c.Role, c.ProofReference);
            if (!CampaignCanonicalWriter.IsFingerprint(c.TermsFingerprint)) CampaignCanonicalWriter.Invalid();
            ValidWindow(c.AcceptedAt, c.ValidUntil, m.Header);
            w.Id(c.RevisionId); w.Id(c.SellerId); w.Text(c.Role); w.Text(c.ProofReference);
            w.Text(c.TermsFingerprint); w.Time(c.AcceptedAt); w.Time(c.ValidUntil);
        }
    }

    private static void WriteSelections(CampaignCanonicalWriter w, CampaignPlanMaterial m)
    {
        w.Id(m.PaymentMethodId); w.Id(m.ProtectedCouponReference);
        foreach (var s in w.SortedUnique(m.Shipping, x => x.GroupId, Comparer<Guid>.Default))
        {
            RequiredIds(s.GroupId, s.SellerId);
            RequiredText(s.MethodCode);
            if (s.SelectionRevision <= 0 || s.LineIds.Count == 0) CampaignCanonicalWriter.Invalid();
            Nonnegative(s.OriginalMinor);
            w.Id(s.GroupId); w.Id(s.SellerId); w.Number(s.SelectionRevision); w.Text(s.MethodCode); w.Number(s.OriginalMinor);
            foreach (var line in w.SortedUnique(s.LineIds, x => x, Comparer<Guid>.Default)) { RequiredIds(line); w.Id(line); }
        }
        foreach (var g in w.SortedUnique(m.Gifts, x => (x.RevisionId, x.BenefitId, x.RowId), Comparer<(Guid, Guid, Guid)>.Default))
        {
            RequiredIds(g.RevisionId, g.BenefitId, g.RowId, g.OriginalCommitmentId, g.EffectiveCommitmentId, g.SupplierId);
            RequiredText(g.SupplyVersion);
            if (g.Quantity <= 0 || g.OfferId.HasValue == g.BundleId.HasValue
                || (g.BundleId.HasValue && (g.BundleRevision is null or <= 0 || !CampaignCanonicalWriter.IsFingerprint(g.CompositionFingerprint)))
                || (!g.BundleId.HasValue && (g.BundleRevision is not null || g.CompositionFingerprint is not null))
                || (g.OriginalCommitmentId != g.EffectiveCommitmentId && string.IsNullOrWhiteSpace(g.ReplacementProof)))
                CampaignCanonicalWriter.Invalid();
            Nonnegative(g.CostMinor);
            w.Id(g.RevisionId); w.Id(g.BenefitId); w.Id(g.RowId); w.Id(g.OriginalCommitmentId); w.Id(g.EffectiveCommitmentId);
            w.Id(g.SupplierId); w.Id(g.OfferId); w.Id(g.BundleId); w.Number(g.BundleRevision); w.Text(g.CompositionFingerprint);
            w.Text(g.ReplacementProof); w.Quantity(g.Quantity, g.QuantityPrecision); w.Number(g.CostMinor); w.Text(g.SupplyVersion);
        }
    }

    private static void WriteEconomics(CampaignCanonicalWriter w, CampaignPlanMaterial m)
    {
        // Sequence is part of the selected calculation. Never reorder economic allocations or funding rows.
        w.OrderedCount(m.Allocations.Count);
        var allocations = new HashSet<Guid>();
        foreach (var a in m.Allocations)
        {
            RequiredIds(a.RevisionId, a.BenefitId, a.AllocationId, a.SellerId);
            if (!allocations.Add(a.AllocationId) || !Enum.IsDefined(a.Dimension) || a.Award < 0
                || a.Original is < 0 || a.Remaining is < 0 || a.Quantity.HasValue != a.QuantityPrecision.HasValue)
                CampaignCanonicalWriter.Invalid();
            w.Id(a.RevisionId); w.Id(a.BenefitId); w.Id(a.AllocationId); w.Number((int)a.Dimension);
            w.Id(a.SellerId); w.Id(a.LineId); w.Id(a.GroupId); w.Id(a.GiftRowId);
            if (a.Quantity is decimal q) w.Quantity(q, a.QuantityPrecision!.Value);
            else { w.Number(null); w.Number(null); }
            w.Number(a.Original); w.Number(a.Award); w.Number(a.Remaining);
        }
        w.OrderedCount(m.Funding.Count);
        var funding = new HashSet<(Guid, Guid, Guid, Guid, CampaignPlanDimension, Guid, Guid?)>();
        foreach (var f in m.Funding)
        {
            RequiredIds(f.RevisionId, f.BenefitId, f.PlanId, f.AllocationId, f.AttributedSellerId);
            RequiredText(f.PartyType, f.ReversalReference);
            if (!funding.Add((f.RevisionId, f.BenefitId, f.PlanId, f.AllocationId, f.Dimension, f.AttributedSellerId, f.GiftRowId))
                || !Enum.IsDefined(f.Dimension) || f.AllocationOrder < 0 || f.ShareBps is < 0 or > 10000
                || f.PolicyVersion != m.Header.Policy.Version) CampaignCanonicalWriter.Invalid();
            Nonnegative(f.Minor, f.ResidualMinor);
            w.Id(f.RevisionId); w.Id(f.BenefitId); w.Id(f.PlanId); w.Id(f.AllocationId); w.Number(f.AllocationOrder);
            w.Number((int)f.Dimension); w.Text(f.PartyType); w.Id(f.ProviderId); w.Id(f.AttributedSellerId);
            w.Id(f.GiftRowId); w.Number(f.ShareBps); w.Number(f.Minor); w.Number(f.ResidualMinor);
            w.Number(f.PolicyVersion); w.Text(f.ReversalReference);
        }
        foreach (var c in w.SortedUnique(m.Capacity, x => x.BucketKey, StringComparer.Ordinal))
        {
            RequiredText(c.BucketKey);
            Nonnegative(c.Version, c.Available, c.Demand);
            w.Text(c.BucketKey); w.Number(c.Version); w.Number(c.Available); w.Number(c.Demand);
        }
    }

    private static void WriteGates(CampaignCanonicalWriter w, CampaignPlanMaterial m)
    {
        w.ChargeRows(m.Revisions.Count, m.Gates.Count);
        var revisions = new Dictionary<Guid, CampaignPlanRevision>();
        foreach (var revision in m.Revisions)
            if (!revisions.TryAdd(revision.RevisionId, revision)) CampaignCanonicalWriter.Invalid();
        var mandatory = CampaignExecutionGateCatalog.AlwaysRequired;
        var seen = new HashSet<(Guid, string)>();
        foreach (var g in w.SortedUnique(m.Gates, x => (x.RevisionId, x.GateId), GateComparer))
        {
            if (!revisions.TryGetValue(g.RevisionId, out var revision) || revision.CampaignId != g.CampaignId
                || revision.CommercialRevision != g.CommercialRevision || g.Scope != m.Header.Scope || g.Policy != m.Header.Policy
                || !CampaignExecutionGateCatalog.IsKnown(g.GateId)
                || g.Status != CampaignGateStatus.SatisfiedByApprovedEvidence || g.Reason != CampaignGateReason.Verified
                || g.EffectiveFrom is null || g.EffectiveTo is null)
                CampaignCanonicalWriter.Invalid();
            RequiredIds(g.CampaignId, g.RevisionId);
            RequiredText(g.ProofReference);
            seen.Add((g.RevisionId, g.GateId));
            var from = g.EffectiveFrom!.Value;
            var to = g.EffectiveTo!.Value;
            ValidWindow(from, to, m.Header);
            w.Id(g.CampaignId); w.Id(g.RevisionId); w.Number(g.CommercialRevision); w.Text(g.GateId);
            w.Number((int)g.Status); w.Text(g.ProofReference); w.Time(from); w.Time(to);
        }
        var selected = revisions.Values.Where(r => r.Selected).ToArray();
        w.ChargeProductRows(selected.Length, mandatory.Count);
        if (selected.Length == 0 || m.PaidLines.Count == 0 || m.Allocations.Count == 0
            || selected.Any(r => mandatory.Any(id => !seen.Contains((r.RevisionId, id)))))
            CampaignCanonicalWriter.Invalid();
    }

    private static void ValidWindow(DateTimeOffset from, DateTimeOffset? to, CampaignPlanHeader h)
    {
        if (from > h.AcceptedFrom || (to is { } end && (end < h.AcceptedUntil || end <= from)))
            CampaignCanonicalWriter.Invalid();
    }

    internal static void RequiredIds(params Guid[] ids)
    {
        if (ids.Contains(Guid.Empty)) CampaignCanonicalWriter.Invalid();
    }

    internal static void RequiredText(params string?[] fields)
    {
        if (fields.Any(string.IsNullOrWhiteSpace)) CampaignCanonicalWriter.Invalid();
    }

    private static void Nonnegative(params long[] values)
    {
        if (values.Any(x => x < 0)) CampaignCanonicalWriter.Invalid();
    }

    private static readonly IComparer<(string, string)> TextPairComparer = Comparer<(string, string)>.Create((a, b) =>
    {
        var cmp = StringComparer.Ordinal.Compare(a.Item1, b.Item1);
        return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Item2, b.Item2);
    });
    private static readonly IComparer<(Guid, Guid, string)> ConsentComparer = Comparer<(Guid, Guid, string)>.Create((a, b) =>
    {
        var cmp = a.Item1.CompareTo(b.Item1);
        if (cmp != 0) return cmp;
        cmp = a.Item2.CompareTo(b.Item2);
        return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Item3, b.Item3);
    });
    private static readonly IComparer<(Guid, string)> GateComparer = Comparer<(Guid, string)>.Create((a, b) =>
    {
        var cmp = a.Item1.CompareTo(b.Item1);
        return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Item2, b.Item2);
    });
}
