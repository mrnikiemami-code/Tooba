using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Translate the exact winning S14 invocation into the H0 customer-relevant projection.
/// The quote orchestration must first obtain verified owner material and a canonical proposal identity.
/// This is not an evaluator, authority provider, accepted-plan producer, or reserve entry point.</summary>
internal static class CampaignQuoteProjection
{
    // This intermediate contains only the reconciled calculation. It has no
    // quote/acceptance identity and can also be used by an isolated admin scenario.
    internal sealed record CalculatedEconomics(Guid CampaignId, Guid RevisionId, long CommercialRevision,
        string TermsFingerprint, CampaignRewardCurrency Currency, IReadOnlyList<PromotionQuoteLine> Lines,
        IReadOnlyList<PromotionQuoteShippingGroup> ShippingGroups, IReadOnlyList<Guid> NonShippablePaidLineIds,
        IReadOnlyList<PromotionQuoteGift> Gifts, IReadOnlyList<PromotionQuoteDeferredAward> DeferredAwards,
        long MerchandiseOriginalMinor, long MerchandiseNetMinor, long ShippingOriginalMinor, long ShippingNetMinor);

    internal static PromotionQuoteProposal? Project(PromotionQuoteIdentity identity,
        CampaignSelectedCompositionEvaluation evaluation, CampaignSelectedCompositionEvidence evidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var basis = evidence.Basis;
        var receipt = evaluation.WinnerReceipt;
        if (receipt is null || identity.CartId != basis.CartId || identity.CartVersion != basis.CartVersion
            || identity.Currency != receipt.Currency.Code || identity.CurrencyScale != receipt.Currency.Scale
            || identity.PolicyVersion != receipt.Policy.Version || identity.PolicyFingerprint != receipt.Policy.Fingerprint
            || identity.Generation <= 0 || !CampaignCanonicalWriter.IsFingerprint(identity.ProposalId)
            || !CampaignCanonicalWriter.IsFingerprint(identity.MaterialFingerprint)
            || identity.ValidFrom > basis.EvaluatedAt || identity.ValidUntil <= basis.EvaluatedAt
            || evidence.Shipping?.Selection?.SelectionRevision != identity.ShippingSelectionRevision)
            return null;

        var economics = ProjectEconomics(evaluation, evidence, budget, token);
        return economics is null ? null : new(identity, economics.CampaignId, economics.RevisionId,
            economics.CommercialRevision, economics.TermsFingerprint, economics.Lines, economics.ShippingGroups,
            economics.NonShippablePaidLineIds, economics.Gifts, economics.DeferredAwards, economics.MerchandiseOriginalMinor,
            economics.MerchandiseNetMinor, economics.ShippingOriginalMinor, economics.ShippingNetMinor);
    }

    internal static CalculatedEconomics? ProjectEconomics(CampaignSelectedCompositionEvaluation evaluation,
        CampaignSelectedCompositionEvidence evidence, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (evaluation.Result.Status != CampaignCompositionStatus.Evaluated
            || evaluation.Result.Winner is not { } winner
            || evaluation.WinnerReceipt is not { HasGrant: true } receipt
            || receipt.CandidateIds.Count != 1 || !receipt.CandidateIds.SequenceEqual(winner.CandidateIds)
            || receipt.CommitmentFingerprint != winner.CommitmentFingerprint
            || receipt.RemainingDirectPayableMinor != winner.RemainingDirectPayableMinor
            || !CampaignCanonicalWriter.IsFingerprint(receipt.CommitmentFingerprint)
            || !CampaignCanonicalWriter.IsFingerprint(receipt.SelectedEvidenceFingerprint)) return null;

        var basis = evidence.Basis;
        var shippingEvidence = evidence.Shipping;
        if (basis.Money.Currency != receipt.Currency
            || shippingEvidence.Scope != basis.Scope || shippingEvidence.EvaluatedAt != basis.EvaluatedAt
            || shippingEvidence.Currency != receipt.Currency || shippingEvidence.Policy != receipt.Policy
            || shippingEvidence.BaselineFingerprint != receipt.InvocationBaselineFingerprint
            || shippingEvidence.Selection is not { Complete: true, NonShippablePaidLineIds: not null } selection
            || selection.CartId != basis.CartId || selection.CartVersion != basis.CartVersion
            || selection.Currency != receipt.Currency.Code || selection.SelectionRevision <= 0) return null;

        var selectedId = receipt.CandidateIds[0];
        budget.ChargeWork(evidence.Sources.Count);
        var sources = evidence.Sources.Where(s => s.Candidate.Id == selectedId).Take(2).ToArray();
        if (sources.Length != 1) return null;
        var source = sources[0];
        var candidate = source.Candidate;
        if (candidate.CommercialRevision <= 0 || !CampaignCanonicalWriter.IsFingerprint(candidate.TermsFingerprint)
            || source.Terms.CampaignId != selectedId.CampaignId || source.Terms.RevisionId != selectedId.RevisionId
            || source.Terms.TermsFingerprint != candidate.TermsFingerprint) return null;

        // No new reward math. Read the final reconciled capacity/cost/deferred/ship/gift/merchandise
        // receipt (including any existing order-cap replay) and preserve application order.
        var deferred = receipt.Calculation.Calculation.Calculation;
        var shipping = deferred.ShippingPhase;
        var merchandise = shipping.GiftPhase.Merchandise;
        if (merchandise.Policy != receipt.Policy || !merchandise.CandidateIds.SequenceEqual(receipt.CandidateIds)
            || merchandise.MerchandiseFingerprint != basis.MerchandiseFingerprint
            || merchandise.OriginalMinor != basis.Money.TotalMinor
            || shipping.RemainingDirectPayableMinor != receipt.RemainingDirectPayableMinor
            || !CampaignRewardMath.TryAddMinor(merchandise.RemainingMinor, shipping.RemainingShippingMinor, out var direct)
            || direct != receipt.RemainingDirectPayableMinor) return null;

        var lines = ProjectLines(basis, merchandise, candidate, budget, token);
        if (lines is null) return null;
        var groups = ProjectShipping(receipt.Currency, shipping, selection, lines, candidate, budget, token);
        if (groups is null) return null;
        var gifts = ProjectGifts(shipping.GiftPhase, candidate, budget, token);
        if (gifts is null) return null;
        var awards = new List<PromotionQuoteDeferredAward>(deferred.Deferred.Count);
        budget.ChargeWork(deferred.Deferred.Count);
        budget.ChargePayload(64L * deferred.Deferred.Count);
        foreach (var step in deferred.Deferred)
        {
            token.ThrowIfCancellationRequested();
            if (step.Id.CandidateId != selectedId || step.Id.BenefitId == Guid.Empty
                || (step.Credit is null) == (step.Loyalty is null)
                || step.Credit?.AwardMinor < 0 || step.Loyalty?.AwardPoints < 0) return null;
            awards.Add(new(step.Id.BenefitId, step.Credit?.AwardMinor, step.Loyalty?.AwardPoints));
        }

        return new(selectedId.CampaignId, selectedId.RevisionId, candidate.CommercialRevision,
            candidate.TermsFingerprint, receipt.Currency, lines, groups, Array.AsReadOnly(selection.NonShippablePaidLineIds.ToArray()),
            gifts, awards.AsReadOnly(), merchandise.OriginalMinor, merchandise.RemainingMinor,
            shipping.OriginalShippingMinor, shipping.RemainingShippingMinor);
    }

    private sealed class LineState(CampaignRewardPaidGroupKey key, CampaignRewardPaidMoneyLine line, decimal quantity)
    {
        internal CampaignRewardPaidGroupKey Key { get; } = key;
        internal CampaignRewardPaidMoneyLine Line { get; } = line;
        internal decimal Quantity { get; } = quantity;
        internal long Remaining { get; set; } = line.BaseMinor;
        internal List<PromotionQuoteLineAward> Awards { get; } = [];
    }

    private static IReadOnlyList<PromotionQuoteLine>? ProjectLines(CampaignSelectedMerchandiseBasis basis,
        CampaignSelectedMerchandisePreview selected, CampaignCompositionCandidate candidate,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var rows = new Dictionary<Guid, LineState>();
        foreach (var group in basis.Money.Groups)
        {
            token.ThrowIfCancellationRequested();
            if (!CampaignRewardMath.TryQuantityFactor(group.Key.QuantityPrecision, out var factor)) return null;
            budget.ChargeWork(group.Lines.Count);
            budget.ChargePayload(128L * group.Lines.Count);
            foreach (var line in group.Lines)
            {
                if (line.LineId == Guid.Empty || line.ScaledQuantity <= 0 || line.BaseMinor < 0
                    || !rows.TryAdd(line.LineId, new(group.Key, line, (decimal)line.ScaledQuantity / factor))) return null;
            }
        }
        if (rows.Count == 0 || selected.RemainingByLine.Count != rows.Count) return null;
        foreach (var step in selected.Steps)
        {
            token.ThrowIfCancellationRequested();
            if (step.Id.CandidateId != candidate.Id || step.Id.BenefitId == Guid.Empty) return null;
            budget.ChargeWork(step.Lines.Count);
            budget.ChargePayload(96L * step.Lines.Count);
            var seen = new HashSet<Guid>();
            foreach (var line in step.Lines)
            {
                token.ThrowIfCancellationRequested();
                if (!seen.Add(line.LineId) || !rows.TryGetValue(line.LineId, out var row)
                    || line.SellerId != row.Key.SellerId || line.PriceId != row.Key.Price.PriceId
                    || line.QuantityPrecision != row.Key.QuantityPrecision || line.OriginalBaseMinor != row.Line.BaseMinor
                    || line.MatchedQuantityScaled < 0 || line.MatchedQuantityScaled > row.Line.ScaledQuantity
                    || line.ConsumedQuantityScaled < 0 || line.ConsumedQuantityScaled > line.MatchedQuantityScaled
                    || line.PreBenefitMinor != row.Remaining
                    || !CampaignRewardMath.TrySubtractMinor(line.PreBenefitMinor, line.DiscountMinor, out var remaining)
                    || remaining != line.RemainingMinor) return null;
                row.Remaining = remaining;
                row.Awards.Add(new(step.Id.BenefitId, line.MatchedQuantityScaled, line.ConsumedQuantityScaled,
                    line.PreBenefitMinor, line.DiscountMinor, line.RemainingMinor));
            }
        }
        var result = new List<PromotionQuoteLine>(rows.Count);
        long original = 0, net = 0;
        budget.ChargeWork(rows.Count);
        foreach (var (id, row) in rows)
        {
            token.ThrowIfCancellationRequested();
            if (!selected.RemainingByLine.TryGetValue(id, out var remaining) || remaining != row.Remaining
                || !CampaignRewardMath.TryAddMinor(original, row.Line.BaseMinor, out original)
                || !CampaignRewardMath.TryAddMinor(net, remaining, out net)) return null;
            result.Add(new(id, row.Key.SellerId, row.Key.Price.PriceId, row.Quantity, row.Key.QuantityPrecision,
                row.Line.BaseMinor, remaining, row.Awards.AsReadOnly()));
        }
        return original == selected.OriginalMinor && net == selected.RemainingMinor ? result.AsReadOnly() : null;
    }

    private sealed class GroupState(CampaignSelectedShippingGroupBalance balance)
    {
        internal CampaignSelectedShippingGroupBalance Balance { get; } = balance;
        internal long Remaining { get; set; } = balance.Charge.ChargeMinor;
        internal List<PromotionQuoteShippingAward> Awards { get; } = [];
    }

    private static IReadOnlyList<PromotionQuoteShippingGroup>? ProjectShipping(CampaignRewardCurrency currency,
        CampaignSelectedShippingPhasePreview shipping, CampaignRewardShippingSelection selection,
        IReadOnlyList<PromotionQuoteLine> lines, CampaignCompositionCandidate candidate,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        budget.ChargeWork((long)lines.Count + shipping.Groups.Count + selection.Groups.Count
            + selection.NonShippablePaidLineIds!.Count);
        budget.ChargePayload(64L * lines.Count + 112L * shipping.Groups.Count);
        var owners = lines.ToDictionary(l => l.LineId, l => l.SellerId);
        var covered = new HashSet<Guid>();
        foreach (var id in selection.NonShippablePaidLineIds)
            if (!owners.ContainsKey(id) || !covered.Add(id)) return null;

        if (shipping.Groups.Count != selection.Groups.Count) return null;
        var expected = new Dictionary<Guid, CampaignRewardShippingGroup>();
        foreach (var group in selection.Groups)
            if (!expected.TryAdd(group.GroupId, group)) return null;
        var rows = new Dictionary<Guid, GroupState>();
        foreach (var balance in shipping.Groups)
        {
            token.ThrowIfCancellationRequested();
            var charge = balance.Charge;
            if (charge.GroupId == Guid.Empty || charge.SelectionRevision != selection.SelectionRevision
                || charge.CartId != selection.CartId || charge.CartVersion != selection.CartVersion
                || charge.Currency != currency.Code || charge.CurrencyScale != currency.Scale
                || charge.ChargeMinor < 0 || balance.PaidLineIds.Count == 0
                || !expected.Remove(charge.GroupId, out var group) || group.Charge != charge
                || group.PaidLineIds.Count != balance.PaidLineIds.Count
                || !rows.TryAdd(charge.GroupId, new(balance))) return null;
            budget.ChargeWork((long)balance.PaidLineIds.Count + group.PaidLineIds.Count);
            budget.ChargePayload(48L * balance.PaidLineIds.Count);
            var members = group.PaidLineIds.ToHashSet();
            foreach (var id in balance.PaidLineIds)
                if (!members.Remove(id) || !covered.Add(id) || !owners.TryGetValue(id, out var seller)
                    || seller != charge.SellerId) return null;
            if (members.Count != 0) return null;
        }
        if (expected.Count != 0 || covered.Count != owners.Count) return null;
        foreach (var step in shipping.Shipping)
        {
            token.ThrowIfCancellationRequested();
            if (step.Id.CandidateId != candidate.Id || step.Id.BenefitId == Guid.Empty
                || step.Proposal.Calculation is not { } calculation) return null;
            budget.ChargeWork(calculation.Groups.Count);
            budget.ChargePayload(48L * calculation.Groups.Count);
            var seen = new HashSet<Guid>();
            foreach (var award in calculation.Groups)
            {
                if (!seen.Add(award.Charge.GroupId) || !rows.TryGetValue(award.Charge.GroupId, out var row)
                    || award.Charge != row.Balance.Charge
                    || !CampaignRewardMath.TrySubtractMinor(row.Remaining, award.DiscountMinor, out var remaining)) return null;
                row.Remaining = remaining;
                row.Awards.Add(new(step.Id.BenefitId, award.DiscountMinor));
            }
        }
        var result = new List<PromotionQuoteShippingGroup>(rows.Count);
        long original = 0, net = 0;
        foreach (var (id, row) in rows)
        {
            token.ThrowIfCancellationRequested();
            var charge = row.Balance.Charge;
            if (row.Remaining != row.Balance.RemainingMinor
                || !CampaignRewardMath.TryAddMinor(original, charge.ChargeMinor, out original)
                || !CampaignRewardMath.TryAddMinor(net, row.Remaining, out net)) return null;
            result.Add(new(id, charge.SellerId, charge.SelectionRevision, Array.AsReadOnly(row.Balance.PaidLineIds.ToArray()),
                charge.ChargeMinor, row.Remaining, row.Awards.AsReadOnly()));
        }
        return original == shipping.OriginalShippingMinor && net == shipping.RemainingShippingMinor ? result.AsReadOnly() : null;
    }

    private static IReadOnlyList<PromotionQuoteGift>? ProjectGifts(CampaignSelectedGiftPhasePreview phase,
        CampaignCompositionCandidate candidate, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var gifts = new List<PromotionQuoteGift>();
        var seen = new HashSet<(Guid Benefit, Guid Row)>();
        foreach (var step in phase.Gifts)
        {
            token.ThrowIfCancellationRequested();
            var calculation = step.Recalculation.Calculation;
            if (step.Id.CandidateId != candidate.Id || calculation.RevisionId != candidate.Id.RevisionId
                || calculation.TermsFingerprint != candidate.TermsFingerprint || step.Id.BenefitId == Guid.Empty) return null;
            budget.ChargeWork(calculation.Rows.Count);
            budget.ChargePayload(160L * calculation.Rows.Count);
            foreach (var row in calculation.Rows)
            {
                token.ThrowIfCancellationRequested();
                if (!seen.Add((step.Id.BenefitId, row.RowId)) || row.RowId == Guid.Empty
                    || row.EffectiveCommitmentId == Guid.Empty || row.ReferenceOfferId == Guid.Empty
                    || row.RowKind is not ("offer" or "bundle")
                    || row.RowKind == "offer" && (row.BundleId is not null || row.BundleRevision is not null || row.Components.Count != 1)
                    || row.RowKind == "bundle" && (row.BundleId is null || row.BundleId == Guid.Empty || row.BundleRevision is not > 0
                        || !CampaignCanonicalWriter.IsFingerprint(row.CompositionFingerprint))) return null;
                // The canonical commitment writer uses this same owner precision; no quantity is rounded.
                var precision = row.RowKind == "bundle" ? 0 : row.Components[0].QuantityPolicy.DecimalPlaces;
                if (!CampaignQuantity.TryToScaled(row.ProposedQuantity, precision, out _)) return null;
                var identity = new CheckoutGiftSelection(candidate.Id.CampaignId, candidate.Id.RevisionId,
                    candidate.TermsFingerprint, step.Id.BenefitId, row.RowId, row.EffectiveCommitmentId, row.CompositionFingerprint);
                gifts.Add(new(identity, row.ReferenceOfferId, row.BundleId, row.BundleRevision, row.ProposedQuantity, precision));
            }
        }
        return gifts.AsReadOnly();
    }
}
