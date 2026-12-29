using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Last pure selected-arithmetic fence. Only original, owner-bound input is accepted.
/// No caller-provided selected preview, arbitrary allocator IDs, synthetic PlanId or accepted fingerprint.
/// Full checkout binding and exact search integration must consume this receipt, not bypass it.</summary>
internal static class CampaignSelectedPlanFence
{
    internal static CampaignSelectedPlanFenceResult Calculate(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        IReadOnlyList<CampaignSelectedFundingOwnerEvidence>? fundingEvidence, CampaignCompositionCapacitySnapshot? capacity,
        CampaignSelectedCapacityOwnerEvidence? owner, ICampaignCompositionWorkBudget budget, CancellationToken token,
        CampaignCompositionCapacityPolicy? preparedCapacity = null, CampaignSelectedSearchPreparation? prepared = null)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var result = CampaignSelectedCapacityPhase.CalculateForPlanFence(basis, authority, selected, policy,
                giftEvidence, shippingEvidence, deferredEvidence, fundingEvidence, capacity, owner, budget, token, out var execution, preparedCapacity, prepared);
            if (result.Preview is not { } preview || execution is null)
                return new(result.Status switch
                {
                    CampaignSelectedCapacityPhaseStatus.PolicyBlocked => CampaignSelectedPlanFenceStatus.PolicyBlocked,
                    CampaignSelectedCapacityPhaseStatus.ChoiceRequired => CampaignSelectedPlanFenceStatus.ChoiceRequired,
                    CampaignSelectedCapacityPhaseStatus.ResourceLimit => CampaignSelectedPlanFenceStatus.ResourceLimit,
                    _ => CampaignSelectedPlanFenceStatus.IncompleteFacts
                }, CampaignSelectedPlanFenceReason.CapacityStageBlocked, CapacityReason: result.Reason, CostReason: result.CostReason);
            var ship = preview.Calculation.Calculation.ShippingPhase;
            if (!CampaignRewardMath.TrySubtractMinor(execution.Authority.OriginalDirectPayableMinor,
                ship.RemainingDirectPayableMinor, out var reduction)
                || (!preview.HasGrant && (reduction != 0 || preview.AdditionalDemands.Count != 0 || preview.Movements.Count != 0)))
                return new(CampaignSelectedPlanFenceStatus.PolicyBlocked, CampaignSelectedPlanFenceReason.MaterialUnproved);
            if (ship.RemainingDirectPayableMinor < policy!.Rules.PayableFloorMinor)
                return new(CampaignSelectedPlanFenceStatus.PolicyBlocked, CampaignSelectedPlanFenceReason.PayableFloorExceeded);
            var commitment = CampaignSelectedCommitmentWriter.Compute(preview, basis!, execution, giftEvidence!, budget, token);
            var evidence = WriteSelectedEvidence(commitment, execution, selected!, owner!, budget, token);
            budget.ChargeWork(execution.Candidates.Count);
            var ids = Array.AsReadOnly(execution.Candidates.Select(c => c.Id).ToArray());
            return new(CampaignSelectedPlanFenceStatus.Prepared, CampaignSelectedPlanFenceReason.Prepared,
                new(commitment, evidence, execution.Authority.BaselineFingerprint, policy.Identity,
                    execution.Authority.Currency, ids, ship.RemainingDirectPayableMinor, preview.HasGrant, preview));
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignSelectedPlanFenceStatus.ResourceLimit, CampaignSelectedPlanFenceReason.ResourceExhausted);
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignSelectedPlanFenceStatus.IncompleteFacts, CampaignSelectedPlanFenceReason.MaterialUnproved);
        }
    }

    // Actual commitment is streamed once, then referenced by this second, smaller digest.
    // No request-local authority hash, evaluation timestamp, checkout random ID or secret enters a stable digest.
    private static string WriteSelectedEvidence(string commitment, CampaignSelectedMerchandiseExecution execution,
        IReadOnlyList<CampaignSelectedMerchandiseCampaign> selected, CampaignSelectedCapacityOwnerEvidence owner,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var a = execution.Authority;
        using var w = new CampaignCanonicalWriter("tooba.promotion.selected-evidence", budget, token);
        w.Text(commitment); w.Number(a.SalesChannel); w.Number(a.ShippingSelectionRevision);
        w.Text(a.ShippingSelectionProofReference); w.Id(owner.CustomerId); w.Text(owner.CustomerProofReference);
        budget.ChargeWork(selected.Count);
        var sources = selected.ToDictionary(s => s.Candidate.Id);
        // InputFreeze already canonicalizes candidate and Guid sets. Preserve this order;
        // zero-award candidates affect selected evidence, not the economic tie digest.
        w.OrderedCount(execution.Candidates.Count);
        foreach (var c in execution.Candidates)
        {
            token.ThrowIfCancellationRequested();
            var source = sources[c.Id]; var terms = source.Terms;
            w.Id(c.Id.CampaignId); w.Id(c.Id.RevisionId); w.Number(c.CommercialRevision);
            w.Text(c.TermsFingerprint); w.Text(source.PayloadHash); w.Id(c.SellerPartyId); w.Flag(c.CombinableWithCampaigns);
            w.Id(terms.PromotionId); w.Id(terms.PromotionVersionId); w.Number(terms.RuleVersion);
            WriteIds(w, c.BenefitIds); WriteIds(w, c.MatchedLineIds); WriteIds(w, c.AuthorizedPaidSellers);
            foreach (var g in w.SortedUnique(c.Gates!.Decisions, x => x.GateId, StringComparer.Ordinal))
            {
                w.Text(g.GateId); w.Text(g.ProofReference); w.Time(g.EffectiveFrom); w.Time(g.EffectiveTo);
            }
        }
        return w.Complete();
    }

    private static void WriteIds(CampaignCanonicalWriter w, IReadOnlyList<Guid> ids)
    {
        w.OrderedCount(ids.Count);
        foreach (var id in ids) w.Id(id);
    }
}
