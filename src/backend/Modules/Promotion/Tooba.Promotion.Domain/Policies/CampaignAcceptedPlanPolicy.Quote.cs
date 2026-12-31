using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure acceptance and revalidation boundary for the owning Promotion module.</summary>
public static partial class CampaignAcceptedPlanPolicy
{
    // A proposal has its own canonical purpose and stable validity window.
    // Reuse exactly the accepted economic proof writers and selected evaluator,
    // but never create an accepted-plan header/receipt or a claim.
    /// <summary>Evaluate a quote proposal using verified owner data, without creating an accepted plan.</summary>
    public static CampaignQuoteCalculation EvaluateProposal(CampaignCompositionCandidateSet set,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionCapacitySnapshot capacity,
        CampaignCompositionPolicySnapshot policy, CampaignSelectedCompositionEvidence evidence,
        CampaignQuoteOwnerEvidence owner, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (set is not { Complete: true, Candidates: not null } || authority is not { Complete: true }
            || capacity is null || policy is null || evidence is null
            || owner is not { Complete: true, Window: not null, Subject: not null, Proofs: not null }
            || owner.Window.Scope != authority.Scope || owner.Window.CartId != authority.CartId
            || owner.Window.CartVersion != authority.CartVersion || owner.Window.Policy != policy.Identity
            || owner.Window.Generation <= 0 || owner.Window.ValidFrom >= owner.Window.ValidUntil
            || owner.Window.ValidFrom > authority.EvaluatedAt || owner.Window.ValidUntil <= authority.EvaluatedAt
            || owner.Subject.ActorUserId is not Guid actor || actor == Guid.Empty
            || owner.Subject.CustomerId is not Guid customer || customer == Guid.Empty || owner.Subject.GuestBinding.HasValue
            || owner.InvocationBaselineFingerprint != authority.BaselineFingerprint
            || !CampaignCanonicalWriter.IsFingerprint(owner.RequestFingerprint)
            || !CampaignCanonicalWriter.IsFingerprint(owner.PartitionVersion)
            || !CampaignCanonicalWriter.IsFingerprint(authority.BaselineFingerprint)
            || !authority.Currency.IsValid || !CampaignRewardMath.IsMinor(authority.OriginalDirectPayableMinor)
            || !CampaignEconomicSalesChannel.IsKnown(authority.SalesChannel))
            return new(CampaignCompositionStatus.IncompleteFacts);
        if (!policy.IsCurrent(authority.CurrentApprovedPolicy, authority.Scope, authority.EvaluatedAt)
            || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(policy.Rules)
            || !CampaignCouponPlanFence.MatchesProposal(owner.ProtectedCouponReference, owner.Subject,
                owner.Window, evidence, authority, policy))
            return new(CampaignCompositionStatus.PolicyBlocked);

        try
        {
            var h = owner.Window;
            void Header(CampaignCanonicalWriter w)
            {
                w.Scope(h.Scope); w.Id(actor); w.Id(customer); w.Id(h.CartId); w.Number(h.CartVersion);
                w.Text(authority.Currency.Code); w.Number(authority.Currency.Scale);
                w.Number(h.Policy.Version); w.Text(h.Policy.Fingerprint); w.Number(h.Generation);
                w.Time(h.ValidFrom); w.Time(h.ValidUntil); w.Text(owner.RequestFingerprint);
            }
            using var id = new CampaignCanonicalWriter("tooba.promotion.quote-id-v1", budget, token);
            Header(id);
            var proposalId = id.Complete();
            using var w = new CampaignCanonicalWriter("tooba.promotion.quote-material-v1", budget, token);
            Header(w); w.Text(proposalId);
            Required(owner.ApprovalReference); w.Text(owner.ApprovalReference);
            w.Text(owner.PartitionVersion); w.Text(authority.BaselineFingerprint);
            w.Number(authority.OriginalDirectPayableMinor); w.Number(authority.SalesChannel);
            Window(h, policy.EffectiveFrom, policy.EffectiveTo);
            Required(policy.ApprovalReference);
            w.Time(policy.EffectiveFrom); w.Time(policy.EffectiveTo); w.Text(policy.ApprovalReference);

            var ttl = owner.Ttl;
            Need(ttl is not null && ttl.Scope == h.Scope && ttl.Policy == h.Policy && ttl.Version > 0
                && ttl.MaximumSeconds > 0 && (Int128)(h.ValidUntil - h.ValidFrom).Ticks <= (Int128)ttl.MaximumSeconds * TimeSpan.TicksPerSecond);
            Required(ttl.ApprovalReference); Window(h, ttl.ValidFrom, ttl.ValidUntil);
            w.Number(ttl.Version); w.Text(ttl.ApprovalReference); w.Number(ttl.MaximumSeconds);
            w.Time(ttl.ValidFrom); w.Time(ttl.ValidUntil);
            budget.ChargeWork(owner.Proofs.Count);
            Need(owner.Proofs.All(p => p is not null && p.Kind != CampaignAcceptedProofKind.Checkout));
            var proofs = new ProofIndex(w, h, owner.Proofs);
            proofs.Require(CampaignAcceptedProofKind.Partition, h.CartId.ToString("N"), version: owner.PartitionVersion);
            var payment = owner.Payment;
            Need(payment is not null && payment.NoPaymentRequired == !payment.MethodId.HasValue && payment.MethodId != Guid.Empty);
            Required(payment.Reference); Required(payment.Version);
            // Payment proof is for the CART proposal, not an acceptance/checkout ID.
            proofs.Require(CampaignAcceptedProofKind.Payment, h.CartId.ToString("N"), payment.Reference, payment.Version);
            w.Id(payment.MethodId); w.Flag(payment.NoPaymentRequired); w.Text(payment.Reference); w.Text(payment.Version);
            w.Id(owner.ProtectedCouponReference);
            if (owner.ProtectedCouponReference.HasValue)
            {
                var binding = evidence.Sources[0].Coupon!;
                w.Id(binding.TokenId); w.Id(binding.CampaignId); w.Id(binding.RevisionId);
                w.Number(binding.CommercialRevision); w.Time(binding.ValidFrom); w.Time(binding.ValidUntil);
            }
            Need(evidence.CapacityOwner is not null && evidence.CapacityOwner.CustomerId == customer);
            Required(evidence.CapacityOwner.CustomerProofReference);
            proofs.Require(CampaignAcceptedProofKind.Customer, customer.ToString("N"), evidence.CapacityOwner.CustomerProofReference);
            w.Text(evidence.CapacityOwner.CustomerProofReference);
            // The complete partition and all proof versions are bound, including rejected/non-winning candidates.
            WriteCandidates(w, set, evidence, h, owner.Publications, owner.Consents, proofs, token, out _);
            WriteSources(w, h, authority, evidence, proofs, token);
            WriteCapacity(w, h, capacity, evidence.CapacityOwner, proofs, token);
            var reversals = WriteReversals(w, h, owner.Reversals, evidence, token);

            // EvaluateSelected returns early for zero candidates. Before labeling a
            // complete negative quote, still verify its baseline, shipping and capacity.
            if (set.Candidates.Count == 0)
                Need(CampaignCompositionInputFreeze.TryFreeze(set, authority, budget, token, out var frozen, out _)
                    && CampaignCompositionCapacityPolicy.Freeze(capacity, frozen, budget, token) is not null
                    && CampaignSelectedQuantityFence.Create(evidence.Basis, frozen, budget, token) is not null
                    && CampaignSelectedShippingBasisFence.Prepare(evidence.Basis, frozen, policy, evidence.Shipping, budget, token) is { } shipping
                    && CampaignRewardMath.TryAddMinor(evidence.Basis.Money.TotalMinor, shipping.OriginalChargeMinor, out var original)
                    && original == authority.OriginalDirectPayableMinor);
            var selection = CampaignCompositionPolicy.EvaluateSelected(set, authority, capacity, policy, evidence, budget, token);
            if (selection.Result.Status == CampaignCompositionStatus.NoEligible)
            {
                Need(!payment.NoPaymentRequired || authority.OriginalDirectPayableMinor == 0);
                w.Text("no-eligible");
                return new(CampaignCompositionStatus.NoEligible, proposalId, w.Complete(), selection);
            }
            if (selection.Result.Status != CampaignCompositionStatus.Evaluated)
                return new(selection.Result.Status);
            Need(selection.WinnerReceipt is { HasGrant: true } && selection.Result.Winner is not null);
            var winner = selection.WinnerReceipt;
            var chosen = selection.Result.Winner;
            Need(winner.InvocationBaselineFingerprint == authority.BaselineFingerprint && winner.Policy == policy.Identity
                && winner.Currency == authority.Currency && (!payment.NoPaymentRequired || winner.RemainingDirectPayableMinor == 0)
                && winner.CommitmentFingerprint == chosen.CommitmentFingerprint
                && winner.RemainingDirectPayableMinor == chosen.RemainingDirectPayableMinor
                && winner.CandidateIds.Count == 1 && winner.CandidateIds.SequenceEqual(chosen.CandidateIds));
            RequireReversals(w, winner, reversals, token);
            w.Text("quoted"); w.Text(winner.CommitmentFingerprint); w.Text(winner.SelectedEvidenceFingerprint);
            foreach (var candidate in w.SortedUnique(winner.CandidateIds, x => x.RevisionId, Comparer<Guid>.Default))
            { w.Id(candidate.CampaignId); w.Id(candidate.RevisionId); }
            w.Number(winner.RemainingDirectPayableMinor);
            return new(CampaignCompositionStatus.Evaluated, proposalId, w.Complete(), selection);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignCompositionStatus.ResourceLimit);
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignCompositionStatus.IncompleteFacts);
        }
    }
}
