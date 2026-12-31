using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure acceptance and revalidation boundary for the owning Promotion module.</summary>
public static partial class CampaignAcceptedPlanPolicy
{
    private static void Need([DoesNotReturnIf(false)] bool valid)
    {
        if (!valid) CampaignCanonicalWriter.Invalid();
    }

    private static void Required(string? value) => Need(!string.IsNullOrWhiteSpace(value));
    private static string Version(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Window(CampaignPlanHeader h, DateTimeOffset? from, DateTimeOffset? until) =>
        Window(CampaignEconomicReadWindow.FromAccepted(h), from, until);

    private static void Window(CampaignEconomicReadWindow h, DateTimeOffset? from, DateTimeOffset? until)
    {
        Need(from.HasValue && from <= h.ValidFrom && (!until.HasValue || until >= h.ValidUntil));
        Need(from.Value.UtcTicks % 10 == 0 && (!until.HasValue || until.Value.UtcTicks % 10 == 0));
    }

    private static void WriteIds(CampaignCanonicalWriter w, IReadOnlyList<Guid> ids)
    {
        foreach (var id in w.SortedUnique(ids, x => x, Comparer<Guid>.Default)) w.Id(id);
    }

    private sealed class ProofIndex
    {
        private readonly Dictionary<(CampaignAcceptedProofKind, string), CampaignAcceptedProof> rows = new();

        internal ProofIndex(CampaignCanonicalWriter w, CampaignAcceptedOwnerEvidence owner)
            : this(w, CampaignEconomicReadWindow.FromAccepted(owner.Header), owner.Proofs) { }

        internal ProofIndex(CampaignCanonicalWriter w, CampaignEconomicReadWindow window,
            IReadOnlyList<CampaignAcceptedProof> proofs)
        {
            foreach (var p in w.SortedUnique(proofs, x => (x.Kind, x.Key),
                Comparer<(CampaignAcceptedProofKind, string)>.Create((a, b) =>
                    a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : StringComparer.Ordinal.Compare(a.Item2, b.Item2))))
            {
                Need(Enum.IsDefined(p.Kind)); Required(p.Key); Required(p.Reference); Required(p.Version);
                Window(window, p.ValidFrom, p.ValidUntil);
                w.Number((int)p.Kind); w.Text(p.Key); w.Text(p.Reference); w.Text(p.Version);
                w.Time(p.ValidFrom); w.Time(p.ValidUntil);
                rows.Add((p.Kind, p.Key), p);
            }
        }

        internal void Require(CampaignAcceptedProofKind kind, string key, string? reference = null, string? version = null)
        {
            Need(rows.TryGetValue((kind, key), out var row) && (reference is null || row.Reference == reference)
                && (version is null || row.Version == version));
        }
    }

    private static ProofIndex WriteOwnerHeader(CampaignCanonicalWriter w, CampaignAcceptedOwnerEvidence owner,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionPolicySnapshot policy,
        CampaignSelectedCompositionEvidence evidence)
    {
        var h = owner.Header;
        Need(policy.Scope == h.Scope && authority.CurrentApprovedPolicy == h.Policy
            && policy.IsCurrent(authority.CurrentApprovedPolicy, h.Scope, authority.EvaluatedAt));
        Window(h, policy.EffectiveFrom, policy.EffectiveTo);
        w.Time(policy.EffectiveFrom); w.Time(policy.EffectiveTo); w.Text(policy.ApprovalReference);
        var ttl = owner.Ttl;
        Need(ttl is not null && ttl.Scope == h.Scope && ttl.Policy == h.Policy && ttl.Version > 0
            && ttl.MaximumSeconds > 0 && (Int128)(h.AcceptedUntil - h.AcceptedFrom).Ticks <= (Int128)ttl.MaximumSeconds * TimeSpan.TicksPerSecond);
        Required(ttl.ApprovalReference); Window(h, ttl.ValidFrom, ttl.ValidUntil);
        w.Number(ttl.Version); w.Text(ttl.ApprovalReference); w.Number(ttl.MaximumSeconds);
        w.Time(ttl.ValidFrom); w.Time(ttl.ValidUntil);

        var index = new ProofIndex(w, owner);
        index.Require(CampaignAcceptedProofKind.Checkout, h.CheckoutId.ToString("N"));
        index.Require(CampaignAcceptedProofKind.Partition, h.CartId.ToString("N"));
        var payment = owner.Payment;
        Need(payment is not null && payment.NoPaymentRequired == !payment.MethodId.HasValue && payment.MethodId != Guid.Empty);
        Required(payment.Reference); Required(payment.Version);
        index.Require(CampaignAcceptedProofKind.Payment, h.CheckoutId.ToString("N"), payment.Reference, payment.Version);
        w.Id(payment.MethodId); w.Flag(payment.NoPaymentRequired); w.Text(payment.Reference); w.Text(payment.Version);
        w.Id(owner.ProtectedCouponReference);
        if (owner.ProtectedCouponReference.HasValue)
        {
            var binding = evidence.Sources[0].Coupon!;
            // Additional coupon-only material; noncoupon accepted fingerprints remain byte-identical.
            w.Id(binding.TokenId); w.Id(binding.CampaignId); w.Id(binding.RevisionId);
            w.Number(binding.CommercialRevision); w.Time(binding.ValidFrom); w.Time(binding.ValidUntil);
        }
        Need(evidence.CapacityOwner is not null && evidence.CapacityOwner.CustomerId == h.Subject.CustomerId);
        if (h.Subject.CustomerId.HasValue)
        {
            Required(evidence.CapacityOwner.CustomerProofReference);
            index.Require(CampaignAcceptedProofKind.Customer, h.Subject.CustomerId.Value.ToString("N"),
                evidence.CapacityOwner.CustomerProofReference);
        }
        w.Text(evidence.CapacityOwner.CustomerProofReference); w.Number(authority.SalesChannel);
        return index;
    }

    private static CampaignAcceptedLocalPublication[] WriteCandidates(CampaignCanonicalWriter w, CampaignCompositionCandidateSet set,
        CampaignSelectedCompositionEvidence evidence, CampaignAcceptedOwnerEvidence owner, ProofIndex proofs, CancellationToken token,
        out CampaignPlanConsent[] localConsents) =>
        WriteCandidates(w, set, evidence, CampaignEconomicReadWindow.FromAccepted(owner.Header),
            owner.Publications, owner.Consents, proofs, token, out localConsents);

    private static CampaignAcceptedLocalPublication[] WriteCandidates(CampaignCanonicalWriter w, CampaignCompositionCandidateSet set,
        CampaignSelectedCompositionEvidence evidence, CampaignEconomicReadWindow window,
        IReadOnlyList<CampaignAcceptedPublication> ownerPublications, IReadOnlyList<CampaignPlanConsent> ownerConsents,
        ProofIndex proofs, CancellationToken token, out CampaignPlanConsent[] localConsents)
    {
        Need(evidence.Sources is not null && ownerPublications is not null && ownerConsents is not null
            && evidence.Sources.Count == set.Candidates.Count && ownerPublications.Count == set.Candidates.Count);
        w.ChargeRows(evidence.Sources.Count, ownerPublications.Count);
        var sources = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign>();
        foreach (var source in evidence.Sources)
        {
            token.ThrowIfCancellationRequested();
            Need(source?.Candidate?.Id is not null && sources.TryAdd(source.Candidate.Id, source));
        }
        // All candidate publications, not just the eventual winner. Selected is deliberately not supplied by owner.
        var publications = new Dictionary<Guid, CampaignAcceptedPublication>();
        foreach (var publication in ownerPublications)
        {
            token.ThrowIfCancellationRequested();
            Need(publication?.Revision is not null && publications.TryAdd(publication.Revision.RevisionId, publication));
        }
        var consents = new Dictionary<(Guid, Guid, string), CampaignPlanConsent>();
        localConsents = w.SortedUnique(ownerConsents, x => (x.RevisionId, x.SellerId, x.Role),
            Comparer<(Guid, Guid, string)>.Create((a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1)
                : a.Item2 != b.Item2 ? a.Item2.CompareTo(b.Item2) : StringComparer.Ordinal.Compare(a.Item3, b.Item3)));
        foreach (var c in localConsents)
        {
            Required(c.Role); Required(c.ProofReference); Need(CampaignCanonicalWriter.IsFingerprint(c.TermsFingerprint));
            Window(window, c.AcceptedAt, c.ValidUntil);
            consents.Add((c.RevisionId, c.SellerId, c.Role), c);
            w.Id(c.RevisionId); w.Id(c.SellerId); w.Text(c.Role); w.Text(c.ProofReference); w.Text(c.TermsFingerprint);
            w.Time(c.AcceptedAt); w.Time(c.ValidUntil);
        }
        var result = new List<CampaignAcceptedLocalPublication>(set.Candidates.Count);
        foreach (var c in w.SortedUnique(set.Candidates, x => x.Id.RevisionId, Comparer<Guid>.Default))
        {
            token.ThrowIfCancellationRequested();
            Need(sources.TryGetValue(c.Id, out var s) && ReferenceEquals(s.Candidate, c)
                && s.Terms is not null);
            Need(publications.TryGetValue(c.Id.RevisionId, out var p));
            var r = p.Revision;
            Need(p.Complete && p.Active && !r.Selected && r.CampaignId == c.Id.CampaignId
                && r.CommercialRevision == c.CommercialRevision && r.CommercialRevision > 0
                && r.PromotionId == s.Terms.PromotionId && r.PromotionVersionId == s.Terms.PromotionVersionId
                && r.RuleVersion == s.Terms.RuleVersion && r.RuleVersion > 0 && r.TermsFingerprint == c.TermsFingerprint
                && r.PayloadHash == s.PayloadHash && r.SellerId == c.SellerPartyId
                && r.PublicationVersion > 0 && r.Epoch > 0 && CampaignCanonicalWriter.IsFingerprint(r.PayloadHash)
                && CampaignCanonicalWriter.IsFingerprint(r.TermsFingerprint));
            Required(p.Reference); Window(window, p.ValidFrom, p.ValidUntil);
            proofs.Require(CampaignAcceptedProofKind.CandidateSources, c.Id.RevisionId.ToString("N"));
            w.Id(r.CampaignId); w.Id(r.RevisionId); w.Number(r.CommercialRevision); w.Id(r.PromotionId); w.Id(r.PromotionVersionId);
            w.Number(r.RuleVersion); w.Text(r.TermsFingerprint); w.Text(r.PayloadHash); w.Id(r.SellerId);
            w.Number(r.PublicationVersion); w.Number(r.Epoch); w.Text(p.Reference); w.Time(p.ValidFrom); w.Time(p.ValidUntil);
            w.Flag(c.CombinableWithCampaigns); w.Flag(c.InvariantClaimsComplete);
            if (c.SelectionOrder is { } order)
            {
                Need(order.Policy == window.Policy && order.Scope == window.Scope);
                Window(window, order.ValidFrom, order.ValidUntil);
                proofs.Require(CampaignAcceptedProofKind.SelectionOrder, c.Id.RevisionId.ToString("N"),
                    order.ProofReference, Version(order.Version));
                w.Number(order.Rank); w.Number(order.Version); w.Text(order.ProofReference);
                w.Time(order.ValidFrom); w.Time(order.ValidUntil);
            }
            WriteIds(w, c.BenefitIds); WriteIds(w, c.MatchedLineIds); WriteIds(w, c.AuthorizedPaidSellers);
            foreach (var slice in w.SortedUnique(c.InvariantClaims, x => (ResourceOrder(x.Key), x.OffsetScaled),
                Comparer<((int, Guid, Guid, Guid?, long?, Guid?, int?), long)>.Default))
            { WriteResourceKey(w, slice.Key); w.Number(slice.Scale); w.Number(slice.OffsetScaled); w.Number(slice.QuantityScaled); }
            foreach (var gate in w.SortedUnique(c.Gates!.Decisions, x => x.GateId, StringComparer.Ordinal))
            {
                Need(gate.Status == CampaignGateStatus.SatisfiedByApprovedEvidence && gate.Reason == CampaignGateReason.Verified
                    && gate.Scope == window.Scope && gate.Policy == window.Policy
                    && gate.CampaignId == c.Id.CampaignId && gate.RevisionId == c.Id.RevisionId
                    && gate.CommercialRevision == c.CommercialRevision && gate.EffectiveTo.HasValue);
                Required(gate.ProofReference); Window(window, gate.EffectiveFrom, gate.EffectiveTo);
                w.Text(gate.GateId); w.Text(gate.ProofReference); w.Time(gate.EffectiveFrom); w.Time(gate.EffectiveTo);
            }
            foreach (var gate in w.SortedUnique(c.RequiredGates, x => x, StringComparer.Ordinal)) w.Text(gate);
            var selling = new HashSet<Guid>();
            foreach (var requirement in w.SortedUnique(p.RequiredConsents, x => (x.SellerId, x.Role),
                Comparer<(Guid, string)>.Create((a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : StringComparer.Ordinal.Compare(a.Item2, b.Item2))))
            {
                Need(consents.Remove((r.RevisionId, requirement.SellerId, requirement.Role), out var consent)
                    && consent.TermsFingerprint == r.TermsFingerprint);
                if (requirement.Role == "selling") selling.Add(requirement.SellerId);
                w.Id(requirement.SellerId); w.Text(requirement.Role);
            }
            if (window.Scope.Edition == ToobaEdition.Marketplace && c.SellerPartyId is null)
            {
                w.ChargeRows(c.AuthorizedPaidSellers.Count, 0);
                Need(c.AuthorizedPaidSellers.All(selling.Contains));
            }
            result.Add(new(r.CampaignId, r.RevisionId, r.CommercialRevision, r.TermsFingerprint, r.PayloadHash, r.PublicationVersion, r.Epoch));
        }
        Need(consents.Count == 0);
        return result.ToArray();
    }

    private static (int, Guid, Guid, Guid?, long?, Guid?, int?) ResourceOrder(CampaignCompositionResourceKey k) =>
        ((int)k.Kind, k.SellerId, k.SubjectId, k.BundleId, k.BundleRevision, k.ComponentOfferId, (int?)k.Dimension);

    private static void WriteResourceKey(CampaignCanonicalWriter w, CampaignCompositionResourceKey k)
    {
        w.Number((int)k.Kind); w.Id(k.SellerId); w.Id(k.SubjectId); w.Id(k.BundleId);
        w.Number(k.BundleRevision); w.Id(k.ComponentOfferId); w.Number((int?)k.Dimension);
    }
}
