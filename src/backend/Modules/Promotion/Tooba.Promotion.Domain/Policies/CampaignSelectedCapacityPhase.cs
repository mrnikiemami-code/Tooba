using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Only accepts original calculation inputs, never a caller-produced cost vector.
/// Versioned capacity is read-only and all additional demands are checked together.</summary>
internal static class CampaignSelectedCapacityPhase
{
    private sealed record Requirement(CampaignSelectedMovementIdentity Identity, CampaignCompositionCandidate Candidate,
        string PayloadHash, int Scale, long Units, long? AuthoredCap);

    internal static CampaignSelectedCapacityPhaseResult Calculate(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        IReadOnlyList<CampaignSelectedFundingOwnerEvidence>? fundingEvidence, CampaignCompositionCapacitySnapshot? capacity,
        CampaignSelectedCapacityOwnerEvidence? owner, ICampaignCompositionWorkBudget budget, CancellationToken token)
        => CalculateForPlanFence(basis, authority, selected, policy, giftEvidence, shippingEvidence,
            deferredEvidence, fundingEvidence, capacity, owner, budget, token, out _);

    internal static CampaignSelectedCapacityPhaseResult CalculateForPlanFence(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        IReadOnlyList<CampaignSelectedFundingOwnerEvidence>? fundingEvidence, CampaignCompositionCapacitySnapshot? capacity,
        CampaignSelectedCapacityOwnerEvidence? owner, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out CampaignSelectedMerchandiseExecution? completed, CampaignCompositionCapacityPolicy? preparedCapacity = null)
    {
        completed = null;
        token.ThrowIfCancellationRequested();
        try
        {
            var cost = CampaignSelectedCostPhase.CalculateForCapacityPhase(basis, authority, selected, policy, giftEvidence,
                shippingEvidence, deferredEvidence, fundingEvidence, budget, token, out var execution);
            if (cost.Preview is not { } preview || execution is null)
                return new(cost.Status switch
                {
                    CampaignSelectedCostPhaseStatus.PolicyBlocked => CampaignSelectedCapacityPhaseStatus.PolicyBlocked,
                    CampaignSelectedCostPhaseStatus.ChoiceRequired => CampaignSelectedCapacityPhaseStatus.ChoiceRequired,
                    CampaignSelectedCostPhaseStatus.ResourceLimit => CampaignSelectedCapacityPhaseStatus.ResourceLimit,
                    _ => CampaignSelectedCapacityPhaseStatus.IncompleteFacts
                }, CampaignSelectedCapacityPhaseReason.CostStageBlocked, CostReason: cost.Reason);
            var result = Check(preview, execution, selected!, policy!, capacity, owner, budget, token, preparedCapacity);
            if (result.Status == CampaignSelectedCapacityPhaseStatus.Prepared && result.Preview is not null) completed = execution;
            return result;
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return Fail(CampaignSelectedCapacityPhaseReason.ResourceExhausted, CampaignSelectedCapacityPhaseStatus.ResourceLimit);
        }
    }

    private static CampaignSelectedCapacityPhaseResult Check(CampaignSelectedCostPhasePreview preview,
        CampaignSelectedMerchandiseExecution execution, IReadOnlyList<CampaignSelectedMerchandiseCampaign> selected,
        CampaignCompositionPolicySnapshot policy, CampaignCompositionCapacitySnapshot? capacity,
        CampaignSelectedCapacityOwnerEvidence? owner, ICampaignCompositionWorkBudget budget, CancellationToken token,
        CampaignCompositionCapacityPolicy? preparedCapacity)
    {
        var authority = execution.Authority;
        var frozen = preparedCapacity is null ? CampaignCompositionCapacityPolicy.Freeze(capacity, authority, budget, token)
            : preparedCapacity.Matches(capacity, authority) ? preparedCapacity : null;
        if (frozen is null) return Fail(CampaignSelectedCapacityPhaseReason.CapacitySnapshotUnproved);
        if (owner is not { Complete: true, Bindings: not null } || owner.Scope != authority.Scope
            || owner.CartId != authority.CartId || owner.CartVersion != authority.CartVersion
            || owner.EvaluatedAt != authority.EvaluatedAt || owner.Currency != authority.Currency
            || owner.BaselineFingerprint != authority.BaselineFingerprint || owner.Policy != policy.Identity
            || authority.SalesChannel is not > 0 || owner.SalesChannel != authority.SalesChannel
            || owner.CustomerId == Guid.Empty || (owner.CustomerId.HasValue != !string.IsNullOrWhiteSpace(owner.CustomerProofReference)))
            return Fail(CampaignSelectedCapacityPhaseReason.MovementBindingUnproved);

        budget.ChargeWork((long)owner.Bindings.Count + execution.Candidates.Count + selected.Count + preview.Campaigns.Count);
        var candidates = execution.Candidates.ToDictionary(c => c.Id);
        var payloads = selected.ToDictionary(s => s.Candidate.Id, s => s.PayloadHash);
        // A bucket may not alias another semantic identity, including across selected campaigns.
        var bindings = new Dictionary<CampaignSelectedMovementIdentity, CampaignSelectedCapacityBinding>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var customerWindows = new Dictionary<(Guid Campaign, Guid? Customer, string? Period), CampaignSelectedMovementIdentity>();
        foreach (var b in owner.Bindings)
        {
            token.ThrowIfCancellationRequested();
            if (b?.Identity is null || b.Identity.CampaignId == Guid.Empty || string.IsNullOrWhiteSpace(b.BucketKey)
                || string.IsNullOrWhiteSpace(b.ProofReference) || b.OwnerVersion <= 0
                || !bindings.TryAdd(b.Identity, b) || !keys.Add(b.BucketKey))
                return Fail(CampaignSelectedCapacityPhaseReason.MovementBindingUnproved);
            if (b.Identity.Kind == CampaignSelectedMovementKind.CustomerCount
                && !customerWindows.TryAdd((b.Identity.CampaignId, b.Identity.CustomerId, b.Identity.Period), b.Identity))
                return Fail(CampaignSelectedCapacityPhaseReason.CustomerWindowUnproved);
            budget.ChargePayload(160L + 4L * (b.BucketKey.Length + (long)b.ProofReference.Length
                + (b.GateProofReference?.Length ?? 0) + (b.TermsFingerprint?.Length ?? 0) + (b.PayloadHash?.Length ?? 0)));
        }

        var gift = preview.Calculation.ShippingPhase.GiftPhase;
        var giftsByCampaign = new HashSet<CampaignCompositionCandidateId>();
        foreach (var g in gift.Gifts)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (g.Recalculation.Calculation.Rows.Count > 0) giftsByCampaign.Add(g.Id.CandidateId);
        }
        var requirements = new List<Requirement>();
        var campaignIds = new HashSet<Guid>();
        bool hasGrant = false;
        foreach (var campaign in preview.Campaigns)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1L + campaign.Funders.Count);
            if (!campaignIds.Add(campaign.Id.CampaignId) || !candidates.TryGetValue(campaign.Id, out var candidate)
                || !payloads.TryGetValue(campaign.Id, out var payloadHash) || !CampaignCanonicalWriter.IsFingerprint(payloadHash))
                return Fail(CampaignSelectedCapacityPhaseReason.MovementBindingUnproved);
            bool granted = campaign.TotalCostMinor > 0 || giftsByCampaign.Contains(campaign.Id);
            if (!granted) continue;
            hasGrant = true;
            var id = campaign.Id.CampaignId;
            void Add(CampaignSelectedMovementIdentity identity, int scale, long units, long? cap) =>
                requirements.Add(new(identity, candidate, payloadHash!, scale, units, cap));

            if (campaign.TotalCostMinor > 0)
                Add(new(CampaignSelectedMovementKind.LifetimeBudget, id, authority.Currency.Code),
                    authority.Currency.Scale, campaign.TotalCostMinor, campaign.Limits.BudgetCapMinor);
            // Exactly one distinct order count, even for a multi-benefit grant or a zero-cost physical gift.
            Add(new(CampaignSelectedMovementKind.OrderCount, id), 0, 1, campaign.Limits.MaxCampaignOrders);
            if (campaign.Limits.MaxUsesPerCustomer is int customerCap)
            {
                if (owner.CustomerId is not Guid customer || campaign.Limits.PerCustomerPeriod is not { } period)
                    return Fail(CampaignSelectedCapacityPhaseReason.CustomerWindowUnproved);
                // Resolve only a single owner-proved half-open window for this semantic customer counter.
                budget.ChargeWork(1);
                if (!customerWindows.TryGetValue((id, customer, period), out var match)
                    || match.WindowStart is not DateTimeOffset start
                    || start.Offset != TimeSpan.Zero || start > authority.EvaluatedAt
                    || !ValidWindow(bindings[match].WindowEnd, start, authority.EvaluatedAt, period))
                    return Fail(CampaignSelectedCapacityPhaseReason.CustomerWindowUnproved);
                Add(new(CampaignSelectedMovementKind.CustomerCount, id, CustomerId: customer, Period: period,
                    WindowStart: start), 0, 1, customerCap);
            }
            foreach (var funder in campaign.Funders)
            {
                token.ThrowIfCancellationRequested();
                if (funder.Minor > 0)
                    Add(new(CampaignSelectedMovementKind.FunderCost, id, authority.Currency.Code,
                        funder.PartyType, funder.ProviderPartyId), authority.Currency.Scale, funder.Minor, funder.AuthoredLimit.CapMinor);
            }
        }

        var demands = new List<CampaignCompositionAdditionalDemand>();
        var movements = new List<CampaignSelectedCapacityMovement>();
        foreach (var req in requirements)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1L + req.Candidate.Gates!.Decisions.Count);
            if (!bindings.Remove(req.Identity, out var binding) || !Matches(req, binding))
                return Fail(CampaignSelectedCapacityPhaseReason.MovementBindingUnproved);
            var key = new CampaignCompositionCapacityKey(CampaignCompositionCapacityKind.ClaimBucket, BucketKey: binding.BucketKey);
            if (binding.LimitMode == "limited")
            {
                if (binding.EffectiveLimitUnits is not long effective || effective < 0
                    || req.AuthoredCap is long authored && effective > authored
                    || frozen.Find(key) is not { } entry || entry.Scale != req.Scale
                    || entry.OwnerVersion != binding.OwnerVersion || entry.ProofReference != binding.ProofReference
                    || entry.BaselineDemand != 0 || entry.AvailableUnits is not long available || available > effective)
                    return Fail(CampaignSelectedCapacityPhaseReason.MovementBindingUnproved);
                demands.Add(new(key, req.Scale, req.Units));
                movements.Add(new(binding, req.Units, req.AuthoredCap, available));
            }
            else if (binding.LimitMode == "unlimited" && binding.EffectiveLimitUnits is null
                && req.AuthoredCap is null && frozen.Find(key) is null)
                movements.Add(new(binding, req.Units, null, null));
            else return Fail(CampaignSelectedCapacityPhaseReason.MovementBindingUnproved);
        }
        if (bindings.Count != 0) return Fail(CampaignSelectedCapacityPhaseReason.MovementBindingUnproved);

        foreach (var pool in gift.Aggregate.Demand)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            int scale = pool.QuantityPolicy.DecimalPlaces;
            var key = new CampaignCompositionCapacityKey(CampaignCompositionCapacityKind.OfferSupply, pool.SupplierPartyId, pool.OfferId);
            if (!CampaignRewardMath.TryQuantity(pool.PaidQuantity, scale, pool.QuantityPolicy.Step, false, true, out var paid)
                || !CampaignRewardMath.TryQuantity(pool.AdditionalGiftQuantity, scale, pool.QuantityPolicy.Step, false, false, out var extra)
                || !CampaignRewardMath.TryQuantity(pool.AvailableQuantity, scale, null, false, true, out var available)
                || frozen.Find(key) is not { } entry || entry.Scale != scale || entry.BaselineDemand != paid
                || entry.AvailableUnits != available) return Fail(CampaignSelectedCapacityPhaseReason.SupplyEvidenceUnproved);
            demands.Add(new(key, scale, extra));
        }
        var check = frozen.Check(demands, budget, token, out var normalized);
        if (check == CampaignCompositionCapacityCheck.Exceeds)
            return Fail(CampaignSelectedCapacityPhaseReason.CapacityExceeded, CampaignSelectedCapacityPhaseStatus.PolicyBlocked);
        if (check != CampaignCompositionCapacityCheck.Fits) return Fail(CampaignSelectedCapacityPhaseReason.CapacitySnapshotUnproved);
        CampaignCompositionInputFreeze.ChargeSort(movements.Count, budget);
        budget.ChargeWork(normalized.Count);
        return new(CampaignSelectedCapacityPhaseStatus.Prepared, CampaignSelectedCapacityPhaseReason.Prepared,
            new(preview, frozen.Snapshot, normalized,
                Array.AsReadOnly(movements.OrderBy(m => m.Binding.BucketKey, StringComparer.Ordinal).ToArray()), hasGrant,
                Array.AsReadOnly(normalized.Select(d => frozen.Find(d.Key)!).ToArray())));
    }

    private static bool ValidWindow(DateTimeOffset? end, DateTimeOffset start, DateTimeOffset evaluated, string period) =>
        end is DateTimeOffset until ? until.Offset == TimeSpan.Zero && until > start && evaluated < until : period == "campaign";

    private static bool Matches(Requirement req, CampaignSelectedCapacityBinding b)
    {
        var gate = req.Candidate.Gates!.Decisions.SingleOrDefault(g => g.GateId == "GATE-BUDGET-FUNDING-RESIDUAL-REFUND");
        return b.CandidateId == req.Candidate.Id && b.CommercialRevision == req.Candidate.CommercialRevision
            && b.TermsFingerprint == req.Candidate.TermsFingerprint && b.PayloadHash == req.PayloadHash
            && b.Scale == req.Scale && gate is { Status: CampaignGateStatus.SatisfiedByApprovedEvidence }
            && gate.ProofReference == b.GateProofReference && !string.IsNullOrWhiteSpace(b.GateProofReference)
            && (req.Identity.Kind == CampaignSelectedMovementKind.CustomerCount || b.WindowEnd is null);
    }

    private static CampaignSelectedCapacityPhaseResult Fail(CampaignSelectedCapacityPhaseReason reason,
        CampaignSelectedCapacityPhaseStatus status = CampaignSelectedCapacityPhaseStatus.IncompleteFacts) => new(status, reason);
}
