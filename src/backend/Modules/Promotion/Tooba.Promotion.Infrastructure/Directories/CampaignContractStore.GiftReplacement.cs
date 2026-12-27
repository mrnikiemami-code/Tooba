using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private sealed record GiftRowPlacement(BenefitInput Benefit, Guid? TierId, GiftRowInput Row);

    /// <summary>Promotion infrastructure public member.</summary>
    public async Task<CampaignGiftReplacementQuote> QuoteGiftReplacementAsync(Guid campaignId,
        long revisionNumber, Guid sellerPartyId, Guid giftRowId, string proposedRowKind,
        Guid proposedReferenceOfferId, Guid? proposedBundleId, long? proposedBundleRevision,
        CancellationToken token)
    {
        proposedRowKind = (proposedRowKind ?? "").Trim().ToLowerInvariant();
        if (campaignId == Guid.Empty || revisionNumber < 1 || sellerPartyId == Guid.Empty
            || giftRowId == Guid.Empty || proposedReferenceOfferId == Guid.Empty)
            throw RejectReplacement();
        if (!ValidReplacementIdentity(proposedRowKind, proposedReferenceOfferId,
                proposedBundleId, proposedBundleRevision))
            throw RejectReplacement();

        var now = Canonical(clock.UtcNow);
        await using var readTx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token) : null;
        var campaign = await db.Set<CommercialCampaign>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        if (campaign is null || campaign.SellerPartyId is not null
            || campaign.Status != CampaignStatuses.Confirmed || campaign.ConfirmedRevision != revisionNumber)
            throw RejectReplacement();
        var revision = await db.Set<CampaignContractRevision>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId && x.RevisionNumber == revisionNumber, token);
        if (revision is null || revision.SellerPartyId is not null || revision.ConfirmedAt is null
            || !string.Equals(campaign.ParticipationFingerprint, revision.TermsFingerprint, StringComparison.Ordinal)
            || campaign.ParticipationDeadline != revision.ParticipationDeadline
            || revision.Lifecycle is not (CampaignContractLifecycles.Confirmed
                or CampaignContractLifecycles.Published or CampaignContractLifecycles.Active))
            throw RejectReplacement();
        if (!revision.AllowSellerGiftReplacement)
            throw new ContractOperationException(PromotionErrorCodes.GiftReplacementNotAllowed);
        if (revision.ParticipationDeadline is not { } deadline || deadline <= now)
            throw RejectReplacement();

        var frozen = await db.Set<CampaignConsentScopeSnapshot>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.RevisionId == revision.RevisionId, token);
        if (frozen is null || !string.Equals(frozen.TermsFingerprint, revision.TermsFingerprint, StringComparison.Ordinal))
            throw RejectReplacement();
        CampaignContractDocument document;
        try
        {
            var scopeMaterial = await BuildScopeMaterialAsync(campaignId, token);
            if (!string.Equals(scopeMaterial, frozen.ScopeMaterial, StringComparison.Ordinal))
                throw RejectReplacement();
            document = await ReadDocumentAsync(revision, token, verifyFingerprint: true,
                verifiedScopeMaterial: scopeMaterial);
        }
        catch (ContractOperationException)
        {
            throw RejectReplacement();
        }

        var commitment = await db.Set<CampaignGiftCommitment>().AsNoTracking()
            .Where(x => x.RevisionId == revision.RevisionId
                && (x.GiftItemId == giftRowId || x.TierGiftId == giftRowId))
            .SingleOrDefaultAsync(token);
        if (commitment is null || commitment.SupplierPartyId != sellerPartyId)
            throw RejectReplacement();
        var commitmentShares = await db.Set<CampaignGiftCommitmentShare>().AsNoTracking()
            .Where(x => x.CommitmentId == commitment.CommitmentId)
            .OrderBy(x => x.AllocationOrder).ThenBy(x => x.AllocationId).ToArrayAsync(token);
        if (commitmentShares.Length == 0) throw RejectReplacement();

        ResolvedReferences references;
        GiftRowPlacement placement;
        try
        {
            references = await ResolveReferencesAsync(document, campaign.SellerPartyId, token);
            placement = LocateGiftRow(document, giftRowId);
        }
        catch (ContractOperationException)
        {
            throw RejectReplacement();
        }
        if (placement.Benefit.BenefitId != commitment.BenefitId
            || placement.Row.RowKind != commitment.RowKind
            || placement.Row.OfferId != commitment.ReferenceOfferId
            || placement.Row.BundleId != commitment.BundleId
            || placement.Row.BundleRevision != commitment.BundleRevision
            || placement.Row.Quantity != commitment.Quantity)
            throw RejectReplacement();

        var newRow = placement.Row with
        {
            RowKind = proposedRowKind,
            OfferId = proposedReferenceOfferId,
            BundleId = proposedRowKind == "bundle" ? proposedBundleId : null,
            BundleRevision = proposedRowKind == "bundle" ? proposedBundleRevision : null,
        };
        if (newRow.RowKind == placement.Row.RowKind && newRow.OfferId == placement.Row.OfferId
            && newRow.BundleId == placement.Row.BundleId
            && newRow.BundleRevision == placement.Row.BundleRevision)
            throw RejectReplacement();

        var modified = ReplaceGiftRow(document, placement.Benefit.BenefitId, placement.TierId,
            giftRowId, newRow);
        ResolvedReferences proposedReferences;
        try
        {
            proposedReferences = await ResolveReferencesAsync(modified, campaign.SellerPartyId, token);
        }
        catch (ContractOperationException)
        {
            throw RejectReplacement();
        }
        Guid resolvedSupplier;
        try
        {
            resolvedSupplier = ResolveGiftSupplier(newRow, proposedReferences);
        }
        catch (ContractOperationException)
        {
            throw RejectReplacement();
        }
        if (resolvedSupplier != sellerPartyId) throw RejectReplacement();

        // ResolveReferencesAsync already validates the entire modified document. For stock,
        // check only the proposed row, even for a choice or tier. A different available
        // option cannot satisfy this proposal, and unrelated sellers must not block it.
        var stockScope = modified with
        {
            Benefits = [placement.Benefit with { GiftItems = [newRow], Tiers = [] }],
        };
        try
        {
            await ValidateExternalFactsAsync(stockScope, token);
        }
        catch (Exception ex) when (ex is ContractOperationException or OverflowException)
        {
            throw RejectReplacement();
        }

        var plan = EffectivePlan(document, placement.Benefit.BenefitId) ?? throw RejectReplacement();
        var authority = CampaignContractRules.ExpectedGiftOfferAuthority(plan.Allocations ?? []);
        if (plan.PlanId != commitment.PlanId
            || !string.Equals(authority, commitment.Authority, StringComparison.Ordinal))
            throw RejectReplacement();
        var market = (revision.Market ?? campaign.Market ?? "").Trim();
        var currency = (revision.Currency ?? "").Trim().ToUpperInvariant();
        if (market.Length == 0
            || !string.Equals(currency, (document.Currency ?? "").Trim().ToUpperInvariant(), StringComparison.Ordinal)
            || !string.Equals(market, commitment.Market, StringComparison.Ordinal)
            || !string.Equals(currency, commitment.Currency, StringComparison.Ordinal))
            throw RejectReplacement();
        var decimalPlaces = await ReadActiveCurrencyScaleAsync(currency, token) ?? throw RejectReplacement();
        var originalScale = commitment.CurrencyDecimalPlaces ?? throw RejectReplacement();
        if (originalScale != decimalPlaces) throw RejectReplacement();

        if (!proposedReferences.GiftReferenceOffers.TryGetValue(proposedReferenceOfferId, out var offerRef)
            || offerRef is null)
            throw RejectReplacement();
        long unitMinor;
        long totalMinor;
        long[] amounts;
        Guid priceId;
        try
        {
            var resolvedPrices = await prices.ResolvePricesBatchAsync([proposedReferenceOfferId], market,
                offerRef.Channel, currency, now, token);
            if (resolvedPrices is null || !resolvedPrices.TryGetValue(proposedReferenceOfferId, out var quote)
                || quote is null || quote.OfferId != proposedReferenceOfferId || quote.PriceId == Guid.Empty
                || quote.Channel != offerRef.Channel
                || !string.Equals((quote.Market ?? "").Trim(), market, StringComparison.OrdinalIgnoreCase)
                || !string.Equals((quote.Currency ?? "").Trim().ToUpperInvariant(), currency, StringComparison.Ordinal)
                || quote.Amount <= 0m || !quote.IsAuthored)
                throw RejectReplacement();
            unitMinor = ToMinorUnits(quote.Amount, decimalPlaces);
            totalMinor = CampaignContractRules.ComputeAuthorizedGiftValueMinor(unitMinor, newRow.Quantity,
                "per_unit");
            var allocations = plan.Allocations ?? [];
            if (allocations.Count == 0) throw RejectReplacement();
            amounts = CampaignContractRules.AllocateShares(totalMinor,
                allocations.Select(a => (int?)(a.ShareBps ?? 10000)).ToArray());
            priceId = quote.PriceId;
        }
        catch (ContractOperationException)
        {
            throw RejectReplacement();
        }

        var originalSide = new GiftReplacementSideTerms(revision.RevisionId, commitment.BenefitId,
            placement.TierId, giftRowId, commitment.RowKind, commitment.ReferenceOfferId,
            commitment.BundleId, commitment.BundleRevision, commitment.Quantity, commitment.Authority,
            commitment.PlanId, commitment.Market, commitment.Currency, originalScale,
            commitment.SalesChannel, commitment.PriceId, commitment.UnitPriceMinor, commitment.TotalMinor,
            commitment.CustomerChargeMinor,
            commitmentShares.Select(share => new GiftReplacementShareTerms(share.AllocationId,
                share.AllocationOrder, share.PartyType, share.PartyId, share.ShareBps,
                share.ShareAmountMinor)).ToArray());
        var planAllocations = plan.Allocations ?? [];
        var proposedShares = planAllocations.Select((allocation, index) =>
            new GiftReplacementShareTerms(allocation.AllocationId, index, allocation.PartyType,
                allocation.PartyId, allocation.ShareBps ?? 10000, amounts[index])).ToArray();
        var proposedSide = new GiftReplacementSideTerms(revision.RevisionId, commitment.BenefitId,
            placement.TierId, giftRowId, newRow.RowKind, proposedReferenceOfferId, newRow.BundleId,
            newRow.BundleRevision, newRow.Quantity, authority, plan.PlanId, market, currency,
            decimalPlaces, (int)offerRef.Channel, priceId, unitMinor, totalMinor, 0L, proposedShares);

        var originalJson = GiftReplacementTerms.Serialize(originalSide);
        var proposedJson = GiftReplacementTerms.Serialize(proposedSide);
        var originalFingerprint = GiftReplacementTerms.Fingerprint(originalSide);
        var proposedFingerprint = GiftReplacementTerms.Fingerprint(proposedSide);
        if (readTx is not null) await readTx.CommitAsync(token);
        return new CampaignGiftReplacementQuote(campaign.CampaignId, revision.RevisionNumber,
            revision.RevisionId, revision.TermsFingerprint, deadline, sellerPartyId, originalSide,
            proposedSide, originalFingerprint, proposedFingerprint, originalJson, proposedJson);
    }

    private async Task InvalidatePendingGiftReplacementProposalsAsync(IReadOnlyCollection<Guid> requestIds,
        DateTimeOffset now, CancellationToken token)
    {
        if (requestIds.Count == 0) return;
        var pending = await db.Set<CampaignGiftReplacementProposal>()
            .Where(x => requestIds.Contains(x.RequestId)
                && x.Status == GiftReplacementProposalStatuses.Pending)
            .ToListAsync(token);
        foreach (var proposal in pending) proposal.Invalidate(now);
    }

    private static bool ValidReplacementIdentity(string rowKind, Guid referenceOfferId,
        Guid? bundleId, long? bundleRevision)
    {
        if (referenceOfferId == Guid.Empty) return false;
        if (rowKind == "offer") return bundleId is null && bundleRevision is null;
        if (rowKind == "bundle")
            return bundleId is not null && bundleId != Guid.Empty && bundleRevision is >= 1;
        return false;
    }

    private static GiftRowPlacement LocateGiftRow(CampaignContractDocument document, Guid rowId)
    {
        foreach (var benefit in document.Benefits)
        {
            var gift = benefit.GiftItems.FirstOrDefault(x => x.RowId == rowId);
            if (gift is not null) return new GiftRowPlacement(benefit, null, gift);
            foreach (var tier in benefit.Tiers)
            {
                var tierGift = tier.Gifts.FirstOrDefault(x => x.RowId == rowId);
                if (tierGift is not null) return new GiftRowPlacement(benefit, tier.TierId, tierGift);
            }
        }
        throw RejectReplacement();
    }

    private static CampaignContractDocument ReplaceGiftRow(CampaignContractDocument document,
        Guid benefitId, Guid? tierId, Guid rowId, GiftRowInput replacement)
    {
        var benefits = document.Benefits.Select(benefit =>
        {
            if (benefit.BenefitId != benefitId) return benefit;
            if (tierId is null)
                return benefit with
                {
                    GiftItems = benefit.GiftItems.Select(g => g.RowId == rowId ? replacement : g).ToArray(),
                };
            return benefit with
            {
                Tiers = benefit.Tiers.Select(tier => tier.TierId == tierId
                    ? tier with
                    {
                        Gifts = tier.Gifts.Select(g => g.RowId == rowId ? replacement : g).ToArray(),
                    }
                    : tier).ToArray(),
            };
        }).ToArray();
        return document with { Benefits = benefits };
    }

    private static ContractOperationException RejectReplacement() =>
        new(PromotionErrorCodes.GiftReplacementRejected);
}
