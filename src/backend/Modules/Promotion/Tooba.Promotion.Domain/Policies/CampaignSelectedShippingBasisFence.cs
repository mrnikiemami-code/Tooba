using System.Collections.ObjectModel;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Validate and freeze one actual owner quote snapshot against the entire
/// paid currency partition, including groups unrelated to a selected campaign.</summary>
internal static class CampaignSelectedShippingBasisFence
{
    internal static CampaignSelectedShippingBasis? Prepare(CampaignSelectedMerchandiseBasis basis,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionPolicySnapshot policy,
        CampaignSelectedShippingOwnerEvidence? evidence, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (evidence is null || evidence.Scope != authority.Scope || evidence.Currency != authority.Currency
            || evidence.EvaluatedAt != authority.EvaluatedAt || evidence.BaselineFingerprint != authority.BaselineFingerprint
            || evidence.Policy != policy.Identity || authority.SalesChannel is not > 0
            || evidence.SalesChannel != authority.SalesChannel
            || string.IsNullOrWhiteSpace(authority.ShippingSelectionProofReference)
            || evidence.SelectionProofReference != authority.ShippingSelectionProofReference
            || authority.ShippingSelectionRevision is not > 0
            || evidence.Selection is not { Complete: true, Groups: not null, NonShippablePaidLineIds: not null } selection
            || selection.CartId != authority.CartId || selection.CartVersion != authority.CartVersion
            || selection.SelectionRevision != authority.ShippingSelectionRevision
            || selection.Currency != authority.Currency.Code || evidence.GroupProofReferences is null
            || evidence.GroupProofReferences.Count != selection.Groups.Count) return null;
        budget.ChargePayload(4L * evidence.SelectionProofReference.Length);
        budget.ChargeWork((long)authority.Resources.Count + selection.Groups.Count + selection.NonShippablePaidLineIds.Count
            + evidence.GroupProofReferences.Count);
        budget.ChargePayload(112L * selection.Groups.Count + 16L * selection.NonShippablePaidLineIds.Count);

        var sellers = new Dictionary<Guid, Guid>();
        foreach (var group in basis.Money.Groups)
            foreach (var line in group.Lines)
            {
                token.ThrowIfCancellationRequested();
                budget.ChargeWork(1); budget.ChargePayload(32);
                if (!sellers.TryAdd(line.LineId, group.Key.SellerId)) return null;
            }
        var resources = authority.Resources.Where(r => r.Key.Kind == CampaignCompositionResourceKind.ShipmentGroup)
            .ToDictionary(r => r.Key.SubjectId);
        if (resources.Count != selection.Groups.Count) return null;
        var coveredLines = new HashSet<Guid>();
        foreach (var line in selection.NonShippablePaidLineIds)
        {
            token.ThrowIfCancellationRequested();
            if (!sellers.ContainsKey(line) || !coveredLines.Add(line)) return null;
        }

        var quotes = new HashSet<(string Capture, long Revision, string Quote)>();
        var groups = new List<CampaignRewardShippingGroup>();
        var groupIds = new HashSet<Guid>();
        long fee = 0;
        foreach (var group in selection.Groups)
        {
            token.ThrowIfCancellationRequested();
            if (group is null || group.GroupId == Guid.Empty || !groupIds.Add(group.GroupId)
                || group.SellerId == Guid.Empty || !CampaignRewardShippingPolicy.MethodCodeValid(group.MethodCode)
                || group.PaidLineIds is not { Count: > 0 } || group.Charge is not { } charge
                || !resources.TryGetValue(group.GroupId, out var resource) || resource.Key.SellerId != group.SellerId
                || resource.Scale != 0 || resource.QuantityScaled != 1
                || !evidence.GroupProofReferences.TryGetValue(group.GroupId, out var reference)
                || reference != resource.ProofReference
                || resource.ShipmentLineIds.Count != group.PaidLineIds.Count
                || !CampaignRewardShippingPolicy.QuoteMatches(charge, group, selection, authority.CartId, authority.CartVersion,
                    authority.Currency.Code!, authority.Currency.Scale, authority.EvaluatedAt)
                || !quotes.Add((charge.CaptureId, charge.CaptureRevision, charge.QuoteId))
                || !CampaignRewardMath.TryAddMinor(fee, charge.ChargeMinor, out fee)) return null;
            budget.ChargePayload(4L * ((long)reference.Length + charge.CaptureId.Length + charge.QuoteId.Length
                + group.MethodCode.Length) + 16L * group.PaidLineIds.Count);
            budget.ChargeWork((long)resource.ShipmentLineIds.Count + group.PaidLineIds.Count);
            var members = resource.ShipmentLineIds.ToHashSet();
            foreach (var line in group.PaidLineIds)
            {
                token.ThrowIfCancellationRequested();
                if (!members.Remove(line) || !coveredLines.Add(line)
                    || !sellers.TryGetValue(line, out var seller) || seller != group.SellerId) return null;
            }
            if (members.Count != 0) return null;
            CampaignCompositionInputFreeze.ChargeSort(group.PaidLineIds.Count, budget);
            groups.Add(group with { PaidLineIds = Array.AsReadOnly(group.PaidLineIds.Order().ToArray()) });
        }
        // A missing charge outside the campaign still prevents a complete direct-payable baseline.
        // No residual total is inferred as shipping; taxes/other price dimensions belong to their owners.
        if (coveredLines.Count != sellers.Count
            || !CampaignRewardMath.TryAddMinor(basis.Money.TotalMinor, fee, out var direct)
            || direct != authority.OriginalDirectPayableMinor) return null;
        CampaignCompositionInputFreeze.ChargeSort(groups.Count, budget);
        CampaignCompositionInputFreeze.ChargeSort(selection.NonShippablePaidLineIds.Count, budget);
        var frozen = selection with { Groups = Array.AsReadOnly(groups.OrderBy(g => g.GroupId).ToArray()),
            NonShippablePaidLineIds = Array.AsReadOnly(selection.NonShippablePaidLineIds.Order().ToArray()) };
        return new(frozen, new ReadOnlyDictionary<Guid, Guid>(sellers),
            new ReadOnlyDictionary<Guid, CampaignCompositionResourceAuthority>(resources), fee);
    }
}
