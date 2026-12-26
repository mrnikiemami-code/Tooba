using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Versioned seller proposal replacing exactly one of that seller's gift rows in the current
/// participation letter. Both displayed sides (original and proposed) are frozen at submission;
/// the proposal never edits global campaign terms and never accepts the letter by itself.
/// </summary>
public sealed class CampaignGiftReplacementProposal
{
    private CampaignGiftReplacementProposal() { }

    /// <summary>Stable proposal identity.</summary>
    public Guid ProposalId { get; private set; }
    /// <summary>Owning participation request (one open proposal per request).</summary>
    public Guid RequestId { get; private set; }
    /// <summary>Owning commercial campaign.</summary>
    public Guid CampaignId { get; private set; }
    /// <summary>Exact campaign revision of the request.</summary>
    public long CampaignRevision { get; private set; }
    /// <summary>Exact frozen contract revision identity.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Combined fingerprint binding request, revision, supplier and both displayed sides.</summary>
    public string TermsFingerprint { get; private set; } = "";
    /// <summary>Fingerprint of the displayed original side terms.</summary>
    public string OriginalTermsFingerprint { get; private set; } = "";
    /// <summary>Fingerprint of the displayed proposed side terms.</summary>
    public string ProposedTermsFingerprint { get; private set; } = "";
    /// <summary>Eligible supplier seller that submitted the proposal.</summary>
    public Guid SellerPartyId { get; private set; }
    /// <summary>One-based proposal version within the request.</summary>
    public int ProposalVersion { get; private set; }
    /// <summary>pending | approved | rejected | withdrawn | invalidated.</summary>
    public string Status { get; private set; } = GiftReplacementProposalStatuses.Pending;
    /// <summary>Owning benefit of the replaced row.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Tier identity for tier gift rows; null for benefit-level rows.</summary>
    public Guid? TierId { get; private set; }
    /// <summary>Benefit gift row when a benefit-level row is replaced.</summary>
    public Guid? GiftItemId { get; private set; }
    /// <summary>Tier gift row when a tier-level row is replaced.</summary>
    public Guid? TierGiftId { get; private set; }
    /// <summary>Original row kind: offer | bundle.</summary>
    public string OriginalRowKind { get; private set; } = "";
    /// <summary>Original reference Offer identity.</summary>
    public Guid OriginalReferenceOfferId { get; private set; }
    /// <summary>Original bundle identity for bundle rows.</summary>
    public Guid? OriginalBundleId { get; private set; }
    /// <summary>Original bundle revision for bundle rows.</summary>
    public long? OriginalBundleRevision { get; private set; }
    /// <summary>Proposed row kind: offer | bundle.</summary>
    public string ProposedRowKind { get; private set; } = "";
    /// <summary>Proposed reference Offer identity (seller-owned and gift eligible).</summary>
    public Guid ProposedReferenceOfferId { get; private set; }
    /// <summary>Proposed bundle identity for bundle rows.</summary>
    public Guid? ProposedBundleId { get; private set; }
    /// <summary>Proposed bundle revision for bundle rows.</summary>
    public long? ProposedBundleRevision { get; private set; }
    /// <summary>Fixed awarded quantity shared by both sides.</summary>
    public decimal Quantity { get; private set; }
    /// <summary>Fixed authority derived from the unchanged funding plan.</summary>
    public string Authority { get; private set; } = "";
    /// <summary>Fixed effective funding plan identity.</summary>
    public Guid PlanId { get; private set; }
    /// <summary>Campaign market used for price resolution.</summary>
    public string Market { get; private set; } = "";
    /// <summary>ISO 4217 currency of the contract and resolved price.</summary>
    public string Currency { get; private set; } = "";
    /// <summary>Active currency minor-unit scale at submission.</summary>
    public int CurrencyDecimalPlaces { get; private set; }
    /// <summary>Reference Offer sales channel used for price resolution.</summary>
    public int SalesChannel { get; private set; }
    /// <summary>Resolved active base price identity for the proposed reference.</summary>
    public Guid ProposedPriceId { get; private set; }
    /// <summary>Proposed unit price in minor units.</summary>
    public long ProposedUnitPriceMinor { get; private set; }
    /// <summary>Proposed total in minor units.</summary>
    public long ProposedTotalMinor { get; private set; }
    /// <summary>The customer never pays for a gift.</summary>
    public long CustomerChargeMinor { get; private set; }
    /// <summary>Frozen original side JSON (including all shares).</summary>
    public string OriginalTermsJson { get; private set; } = "";
    /// <summary>Frozen proposed side JSON (including recalculated shares).</summary>
    public string ProposedTermsJson { get; private set; } = "";
    /// <summary>Letter response deadline bound at submission.</summary>
    public DateTimeOffset ResponseDeadline { get; private set; }
    /// <summary>Authenticated seller party that submitted the proposal.</summary>
    public Guid SubmittedByPartyId { get; private set; }
    /// <summary>Submission instant.</summary>
    public DateTimeOffset SubmittedAt { get; private set; }
    /// <summary>Authenticated admin actor that decided the proposal, when decided.</summary>
    public Guid? DecidedByActorId { get; private set; }
    /// <summary>Decision or invalidation instant.</summary>
    public DateTimeOffset? DecidedAt { get; private set; }
    /// <summary>Optimistic concurrency version; increments on every decision transition.</summary>
    public int Version { get; private set; }

    /// <summary>The replaced row identity (benefit gift or tier gift).</summary>
    public Guid GiftRowId => GiftItemId ?? TierGiftId!.Value;
    /// <summary>Whether this proposal still awaits owner review.</summary>
    public bool IsPending => Status == GiftReplacementProposalStatuses.Pending;

    /// <summary>Creates one pending proposal version from the server-quoted exact terms.</summary>
    public static CampaignGiftReplacementProposal Create(Guid proposalId, Guid requestId, Guid campaignId,
        long campaignRevision, Guid revisionId, string termsFingerprint, string originalTermsFingerprint,
        string proposedTermsFingerprint, Guid sellerPartyId, int proposalVersion, Guid benefitId, Guid? tierId,
        Guid? giftItemId, Guid? tierGiftId, string originalRowKind, Guid originalReferenceOfferId,
        Guid? originalBundleId, long? originalBundleRevision, string proposedRowKind,
        Guid proposedReferenceOfferId, Guid? proposedBundleId, long? proposedBundleRevision, decimal quantity,
        string authority, Guid planId, string market, string currency, int currencyDecimalPlaces,
        int salesChannel, Guid proposedPriceId, long proposedUnitPriceMinor, long proposedTotalMinor,
        long customerChargeMinor, string originalTermsJson, string proposedTermsJson,
        DateTimeOffset responseDeadline, Guid submittedByPartyId, DateTimeOffset submittedAt)
    {
        if (proposalId == Guid.Empty || requestId == Guid.Empty || campaignId == Guid.Empty
            || campaignRevision < 1 || revisionId == Guid.Empty || sellerPartyId == Guid.Empty
            || proposalVersion < 1 || benefitId == Guid.Empty || planId == Guid.Empty
            || proposedReferenceOfferId == Guid.Empty || originalReferenceOfferId == Guid.Empty
            || proposedPriceId == Guid.Empty || submittedByPartyId == Guid.Empty
            || submittedAt == default || responseDeadline <= submittedAt
            || !CampaignContractRevision.IsFingerprint(termsFingerprint)
            || !CampaignContractRevision.IsFingerprint(originalTermsFingerprint)
            || !CampaignContractRevision.IsFingerprint(proposedTermsFingerprint))
            throw Invalid();
        if ((giftItemId is not null) == (tierGiftId is not null)) throw Invalid();
        if (tierId is not null && tierGiftId is null || tierId == Guid.Empty) throw Invalid();
        if (!ValidRow(originalRowKind, originalReferenceOfferId, originalBundleId, originalBundleRevision)
            || !ValidRow(proposedRowKind, proposedReferenceOfferId, proposedBundleId, proposedBundleRevision))
            throw Invalid();
        if (!CampaignQuantity.IsExactAtAnyScale(quantity, proposedRowKind == "bundle" ? 0 : 6)) throw Invalid();
        if (authority is not ("marketplace" or "supplier")) throw Invalid();
        var normalizedMarket = (market ?? "").Trim();
        if (normalizedMarket.Length is < 1 or > 16) throw Invalid();
        var normalizedCurrency = (currency ?? "").Trim().ToUpperInvariant();
        if (normalizedCurrency.Length != 3 || normalizedCurrency.Any(c => c is < 'A' or > 'Z')) throw Invalid();
        if (currencyDecimalPlaces is < 0 or > 4 || salesChannel is < 0 or > 5) throw Invalid();
        if (proposedUnitPriceMinor <= 0 || proposedTotalMinor <= 0 || customerChargeMinor != 0) throw Invalid();
        if (string.IsNullOrWhiteSpace(originalTermsJson) || originalTermsJson.Length > 16384
            || string.IsNullOrWhiteSpace(proposedTermsJson) || proposedTermsJson.Length > 16384)
            throw Invalid();
        return new CampaignGiftReplacementProposal
        {
            ProposalId = proposalId, RequestId = requestId, CampaignId = campaignId,
            CampaignRevision = campaignRevision, RevisionId = revisionId, TermsFingerprint = termsFingerprint,
            OriginalTermsFingerprint = originalTermsFingerprint,
            ProposedTermsFingerprint = proposedTermsFingerprint, SellerPartyId = sellerPartyId,
            ProposalVersion = proposalVersion, Status = GiftReplacementProposalStatuses.Pending,
            BenefitId = benefitId, TierId = tierId, GiftItemId = giftItemId, TierGiftId = tierGiftId,
            OriginalRowKind = originalRowKind, OriginalReferenceOfferId = originalReferenceOfferId,
            OriginalBundleId = originalBundleId, OriginalBundleRevision = originalBundleRevision,
            ProposedRowKind = proposedRowKind, ProposedReferenceOfferId = proposedReferenceOfferId,
            ProposedBundleId = proposedBundleId, ProposedBundleRevision = proposedBundleRevision,
            Quantity = quantity, Authority = authority, PlanId = planId, Market = normalizedMarket,
            Currency = normalizedCurrency, CurrencyDecimalPlaces = currencyDecimalPlaces,
            SalesChannel = salesChannel, ProposedPriceId = proposedPriceId,
            ProposedUnitPriceMinor = proposedUnitPriceMinor, ProposedTotalMinor = proposedTotalMinor,
            CustomerChargeMinor = customerChargeMinor, OriginalTermsJson = originalTermsJson,
            ProposedTermsJson = proposedTermsJson, ResponseDeadline = responseDeadline,
            SubmittedByPartyId = submittedByPartyId, SubmittedAt = submittedAt, Version = 1,
        };
    }

    /// <summary>Approves the exact frozen proposal; only the owning finalization transaction calls this.</summary>
    public void Approve(Guid actorPartyId, DateTimeOffset now)
    {
        if (actorPartyId == Guid.Empty || now == default || !IsPending) throw Rejected();
        Status = GiftReplacementProposalStatuses.Approved;
        DecidedByActorId = actorPartyId;
        DecidedAt = now;
        Version++;
    }

    /// <summary>Rejects a pending proposal; the letter remains unanswered on its original terms.</summary>
    public void Reject(Guid actorPartyId, DateTimeOffset now)
    {
        if (actorPartyId == Guid.Empty || now == default || !IsPending) throw Rejected();
        Status = GiftReplacementProposalStatuses.Rejected;
        DecidedByActorId = actorPartyId;
        DecidedAt = now;
        Version++;
    }

    /// <summary>Withdraws the seller's pending proposal.</summary>
    public void Withdraw(DateTimeOffset now)
    {
        if (now == default || !IsPending) throw Rejected();
        Status = GiftReplacementProposalStatuses.Withdrawn;
        DecidedAt = now;
        Version++;
    }

    /// <summary>Invalidates a pending proposal when its letter or contract stops being current.</summary>
    public void Invalidate(DateTimeOffset now)
    {
        if (now == default || !IsPending) throw Rejected();
        Status = GiftReplacementProposalStatuses.Invalidated;
        DecidedAt = now;
        Version++;
    }

    private static bool ValidRow(string rowKind, Guid referenceOfferId, Guid? bundleId, long? bundleRevision)
    {
        if (referenceOfferId == Guid.Empty) return false;
        if (rowKind == "offer") return bundleId is null && bundleRevision is null;
        if (rowKind == "bundle")
            return bundleId is not null && bundleId != Guid.Empty && bundleRevision is >= 1;
        return false;
    }

    private static ContractOperationException Invalid() =>
        new(PromotionErrorCodes.CampaignValidation);

    private static ContractOperationException Rejected() =>
        new(PromotionErrorCodes.GiftReplacementRejected);
}
