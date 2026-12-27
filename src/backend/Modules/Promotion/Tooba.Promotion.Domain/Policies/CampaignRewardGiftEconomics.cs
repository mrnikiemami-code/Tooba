using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Recheck frozen economic identity and allocation. The owner reader has already
/// verified the accepted supplier and exact approved agreement; this is not an approval API.</summary>
internal static class CampaignRewardGiftEconomics
{
    internal static bool TryVerify(CampaignRewardSnapshotTerms terms, BenefitInput benefit, GiftRowInput row,
        bool tier, CampaignRewardGiftCommitment original, CampaignRewardEffectiveGift binding,
        FundingPlanInput? plan, IReadOnlySet<Guid> partners, bool marketplace, string market, int channel,
        out CampaignRewardGiftCommitment? effective)
    {
        effective = null;
        if (plan is null || original is null || binding.Original is not { } actual || binding.Effective is not { } e
            || original.Shares is null || actual.Shares is null
            || (actual with { Shares = original.Shares }) != original || !actual.Shares.SequenceEqual(original.Shares)
            || original.BenefitId != benefit.BenefitId
            || original.GiftItemId != (tier ? (Guid?)null : row.RowId) || original.TierGiftId != (tier ? row.RowId : (Guid?)null)
            || original.RowKind != row.RowKind || original.ReferenceOfferId != row.OfferId
            || original.BundleId != row.BundleId || original.BundleRevision != row.BundleRevision
            || original.Quantity != row.Quantity || terms.SellerPartyId is Guid seller && original.SupplierPartyId != seller
            || original.Market != market || original.SalesChannel != channel
            || original.Currency != terms.Document.Currency || original.CurrencyScale != terms.CurrencyScale
            || original.SupplierPartyId == Guid.Empty || original.PlanId != plan.PlanId
            || e.BenefitId != original.BenefitId || e.GiftItemId != original.GiftItemId || e.TierGiftId != original.TierGiftId
            || e.Quantity != original.Quantity || e.SupplierPartyId != original.SupplierPartyId || e.PlanId != original.PlanId
            || e.Authority != original.Authority || e.Currency != original.Currency || e.CurrencyScale != original.CurrencyScale
            || e.Market != original.Market || e.SalesChannel != original.SalesChannel)
            return false;
        // Only the Marketplace platform context allows an admitted external gift supplier
        // overlay. In SingleStore the frozen platform token denotes the store, not a supplier.
        bool externalAdmission = marketplace && terms.SellerPartyId is null;
        if (externalAdmission != (binding.SupplierRequestId is Guid request && request != Guid.Empty)) return false;
        if (binding.AgreementId is Guid agreement)
        {
            if (!externalAdmission || agreement == Guid.Empty || e.CommitmentId != agreement
                || e.CommitmentId == original.CommitmentId || binding.ProposalVersion is not > 0
                || binding.AgreementFingerprint is not { Length: 64 }
                || binding.AgreementFingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
                return false;
        }
        else if (binding.AgreementFingerprint is not null || binding.ProposalVersion is not null
            || e.Shares is null || (e with { Shares = original.Shares }) != original
            || !e.Shares.SequenceEqual(original.Shares)) return false;
        try
        {
            CampaignContractRules.ValidatePlan(plan, terms.SellerPartyId,
                new HashSet<Guid> { benefit.BenefitId }, partners);
            if (original.Authority != CampaignContractRules.ExpectedGiftOfferAuthority(plan.Allocations)
                || !ValidFrozen(original, plan) || !ValidFrozen(e, plan)) return false;
            effective = e;
            return true;
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        { return false; }
    }

    private static bool ValidFrozen(CampaignRewardGiftCommitment g, FundingPlanInput plan)
    {
        if (g.CommitmentId == Guid.Empty || g.ReferenceOfferId == Guid.Empty || g.PriceId == Guid.Empty
            || g.CommittedAt == default || g.RowKind is not ("offer" or "bundle")
            || g.RowKind == "offer" && (g.BundleId is not null || g.BundleRevision is not null)
            || g.RowKind == "bundle" && (g.BundleId is null || g.BundleId == Guid.Empty || g.BundleRevision is not > 0)
            || !CampaignQuantity.IsExactAtAnyScale(g.Quantity, g.RowKind == "bundle" ? 0 : 6)
            || g.UnitPriceMinor <= 0 || !CampaignRewardMath.IsMinor(g.UnitPriceMinor)
            || !CampaignRewardMath.IsMinor(g.TotalMinor)
            || g.TotalMinor != CampaignContractRules.ComputeAuthorizedGiftValueMinor(g.UnitPriceMinor, g.Quantity,
                g.RowKind == "bundle" ? "per_package" : "per_unit")
            || g.Shares is null || g.Shares.Count != plan.Allocations.Count
            || g.Shares.Any(s => s is null || s.ShareId == Guid.Empty)
            || g.Shares.Select(s => s.ShareId).Distinct().Count() != g.Shares.Count) return false;
        var amounts = CampaignContractRules.AllocateShares(g.TotalMinor,
            plan.Allocations.Select(a => (int?)(a.ShareBps ?? 10000)).ToArray());
        for (int i = 0; i < amounts.Length; i++)
        {
            var a = plan.Allocations[i]; var s = g.Shares[i];
            if (s.AllocationOrder != i || s.AllocationId != a.AllocationId || s.PartyId != a.PartyId
                || s.PartyType != a.PartyType || s.ShareBps != (a.ShareBps ?? 10000) || s.ShareAmountMinor != amounts[i])
                return false;
        }
        return true;
    }

    internal static bool TryValue(CampaignRewardGiftCommitment gift, decimal qty, out long cost,
        out IReadOnlyList<CampaignRewardGiftAwardShare> shares)
    {
        cost = 0; shares = [];
        try
        {
            cost = CampaignContractRules.ComputeAuthorizedGiftValueMinor(gift.UnitPriceMinor, qty,
                gift.RowKind == "bundle" ? "per_package" : "per_unit");
            if (!CampaignRewardMath.IsMinor(cost)) return false;
            var amounts = CampaignContractRules.AllocateShares(cost, gift.Shares.Select(s => (int?)s.ShareBps).ToArray());
            shares = Array.AsReadOnly(gift.Shares.Select((s, i) => new CampaignRewardGiftAwardShare(s.ShareId,
                s.AllocationId, s.AllocationOrder, s.PartyType, s.PartyId, s.ShareBps, s.ShareAmountMinor, amounts[i])).ToArray());
            return CampaignRewardMath.TrySumMinor(shares.Select(s => s.ProposedMinor), out var sum) && sum == cost;
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        { return false; }
    }
}
