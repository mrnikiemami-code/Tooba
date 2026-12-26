using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Append-only seller-specific approved replacement agreement. The immutable baseline
/// gift commitment stays untouched; effective reads overlay this row for the exact seller and
/// replaced gift row only. Accepted terms cannot be edited in place.
/// </summary>
public sealed class CampaignGiftReplacementAgreement
{
    private CampaignGiftReplacementAgreement() { }

    /// <summary>Stable agreement identity; also the effective commitment identity for the replaced row.</summary>
    public Guid AgreementId { get; private set; }
    /// <summary>Exact approved proposal that produced this agreement.</summary>
    public Guid ProposalId { get; private set; }
    /// <summary>The participation request finalized by this agreement.</summary>
    public Guid RequestId { get; private set; }
    /// <summary>Owning commercial campaign.</summary>
    public Guid CampaignId { get; private set; }
    /// <summary>Exact campaign revision of the request.</summary>
    public long CampaignRevision { get; private set; }
    /// <summary>Exact frozen contract revision identity.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Combined fingerprint of the approved terms.</summary>
    public string TermsFingerprint { get; private set; } = "";
    /// <summary>Fingerprint of the approved original side terms.</summary>
    public string OriginalTermsFingerprint { get; private set; } = "";
    /// <summary>Fingerprint of the approved proposed side terms.</summary>
    public string ProposedTermsFingerprint { get; private set; } = "";
    /// <summary>Eligible supplier seller bound by this agreement.</summary>
    public Guid SellerPartyId { get; private set; }
    /// <summary>Approved proposal version.</summary>
    public int ProposalVersion { get; private set; }
    /// <summary>Owning benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Tier identity for tier gift rows.</summary>
    public Guid? TierId { get; private set; }
    /// <summary>Benefit gift row when a benefit-level row is replaced.</summary>
    public Guid? GiftItemId { get; private set; }
    /// <summary>Tier gift row when a tier-level row is replaced.</summary>
    public Guid? TierGiftId { get; private set; }
    /// <summary>offer | bundle.</summary>
    public string RowKind { get; private set; } = "";
    /// <summary>Approved reference Offer identity.</summary>
    public Guid ReferenceOfferId { get; private set; }
    /// <summary>Approved bundle identity for bundle rows.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Approved bundle revision for bundle rows.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>Fixed awarded gift quantity.</summary>
    public decimal Quantity { get; private set; }
    /// <summary>Fixed authority derived from the unchanged funding plan.</summary>
    public string Authority { get; private set; } = "";
    /// <summary>Fixed effective funding plan identity.</summary>
    public Guid PlanId { get; private set; }
    /// <summary>Campaign market used for price resolution.</summary>
    public string Market { get; private set; } = "";
    /// <summary>ISO 4217 currency of the contract and resolved price.</summary>
    public string Currency { get; private set; } = "";
    /// <summary>Frozen currency minor-unit scale.</summary>
    public int CurrencyDecimalPlaces { get; private set; }
    /// <summary>Reference Offer sales channel used for price resolution.</summary>
    public int SalesChannel { get; private set; }
    /// <summary>Resolved active base price identity.</summary>
    public Guid PriceId { get; private set; }
    /// <summary>Approved unit price in minor units.</summary>
    public long UnitPriceMinor { get; private set; }
    /// <summary>Approved total in minor units.</summary>
    public long TotalMinor { get; private set; }
    /// <summary>The customer never pays for a gift.</summary>
    public long CustomerChargeMinor { get; private set; }
    /// <summary>Frozen original side JSON.</summary>
    public string OriginalTermsJson { get; private set; } = "";
    /// <summary>Frozen approved proposed side JSON.</summary>
    public string ProposedTermsJson { get; private set; } = "";
    /// <summary>Authenticated admin actor that approved the proposal.</summary>
    public Guid ApprovedByActorId { get; private set; }
    /// <summary>Approval instant.</summary>
    public DateTimeOffset ApprovedAt { get; private set; }

    /// <summary>The replaced row identity.</summary>
    public Guid GiftRowId => GiftItemId ?? TierGiftId!.Value;

    /// <summary>Creates one append-only agreement from an approved proposal.</summary>
    public static CampaignGiftReplacementAgreement Create(Guid agreementId, CampaignGiftReplacementProposal proposal,
        Guid approvedByActorId, DateTimeOffset approvedAt)
    {
        if (proposal is null || agreementId == Guid.Empty || approvedByActorId == Guid.Empty || approvedAt == default
            || proposal.Status != GiftReplacementProposalStatuses.Approved)
            throw Invalid();
        return new CampaignGiftReplacementAgreement
        {
            AgreementId = agreementId, ProposalId = proposal.ProposalId, RequestId = proposal.RequestId,
            CampaignId = proposal.CampaignId, CampaignRevision = proposal.CampaignRevision,
            RevisionId = proposal.RevisionId, TermsFingerprint = proposal.TermsFingerprint,
            OriginalTermsFingerprint = proposal.OriginalTermsFingerprint,
            ProposedTermsFingerprint = proposal.ProposedTermsFingerprint, SellerPartyId = proposal.SellerPartyId,
            ProposalVersion = proposal.ProposalVersion, BenefitId = proposal.BenefitId, TierId = proposal.TierId,
            GiftItemId = proposal.GiftItemId, TierGiftId = proposal.TierGiftId, RowKind = proposal.ProposedRowKind,
            ReferenceOfferId = proposal.ProposedReferenceOfferId, BundleId = proposal.ProposedBundleId,
            BundleRevision = proposal.ProposedBundleRevision, Quantity = proposal.Quantity,
            Authority = proposal.Authority, PlanId = proposal.PlanId, Market = proposal.Market,
            Currency = proposal.Currency, CurrencyDecimalPlaces = proposal.CurrencyDecimalPlaces,
            SalesChannel = proposal.SalesChannel, PriceId = proposal.ProposedPriceId,
            UnitPriceMinor = proposal.ProposedUnitPriceMinor, TotalMinor = proposal.ProposedTotalMinor,
            CustomerChargeMinor = proposal.CustomerChargeMinor, OriginalTermsJson = proposal.OriginalTermsJson,
            ProposedTermsJson = proposal.ProposedTermsJson, ApprovedByActorId = approvedByActorId,
            ApprovedAt = approvedAt,
        };
    }

    private static ContractOperationException Invalid() =>
        new(PromotionErrorCodes.CampaignValidation);
}

/// <summary>Append-only approved funding share of one seller gift replacement agreement.</summary>
public sealed class CampaignGiftReplacementShare
{
    private CampaignGiftReplacementShare() { }

    /// <summary>Stable share identity.</summary>
    public Guid ShareId { get; private set; }
    /// <summary>Owning approved agreement.</summary>
    public Guid AgreementId { get; private set; }
    /// <summary>Owning frozen contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Funding allocation that produced this share.</summary>
    public Guid AllocationId { get; private set; }
    /// <summary>Allocation ordering inside the funding plan.</summary>
    public int AllocationOrder { get; private set; }
    /// <summary>platform | seller | partner.</summary>
    public string PartyType { get; private set; } = "";
    /// <summary>Concrete partner Party for partner shares; null where context resolves the party.</summary>
    public Guid? PartyId { get; private set; }
    /// <summary>Approved normalized share in basis points.</summary>
    public int ShareBps { get; private set; }
    /// <summary>Approved share amount in minor units.</summary>
    public long ShareAmountMinor { get; private set; }

    /// <summary>Creates one immutable approved share row.</summary>
    public static CampaignGiftReplacementShare Create(Guid shareId, Guid agreementId, Guid revisionId,
        Guid allocationId, int allocationOrder, string partyType, Guid? partyId, int shareBps,
        long shareAmountMinor)
    {
        if (shareId == Guid.Empty || agreementId == Guid.Empty || revisionId == Guid.Empty
            || allocationId == Guid.Empty || allocationOrder < 0
            || partyType is not ("platform" or "seller" or "partner")
            || partyId == Guid.Empty || shareBps is < 0 or > 10000 || shareAmountMinor < 0)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignGiftReplacementShare
        {
            ShareId = shareId, AgreementId = agreementId, RevisionId = revisionId,
            AllocationId = allocationId, AllocationOrder = allocationOrder, PartyType = partyType,
            PartyId = partyId, ShareBps = shareBps, ShareAmountMinor = shareAmountMinor,
        };
    }
}
