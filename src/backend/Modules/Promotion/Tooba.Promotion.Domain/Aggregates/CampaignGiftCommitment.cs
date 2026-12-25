using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Immutable financial basis recorded for one gift row when a contract revision is confirmed.
/// The reference Offer price resolved at that instant is stored permanently so later Offer price
/// changes never alter an already committed financial obligation.
/// </summary>
public sealed class CampaignGiftCommitment
{
    private CampaignGiftCommitment() { }
    /// <summary>Stable commitment identity.</summary>
    public Guid CommitmentId { get; private set; }
    /// <summary>Owning confirmed contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Benefit gift row when the commitment targets a benefit gift.</summary>
    public Guid? GiftItemId { get; private set; }
    /// <summary>Tier gift row when the commitment targets a tier gift.</summary>
    public Guid? TierGiftId { get; private set; }
    /// <summary>offer | bundle.</summary>
    public string RowKind { get; private set; } = "";
    /// <summary>Reference Offer whose active base price defined the financial basis.</summary>
    public Guid ReferenceOfferId { get; private set; }
    /// <summary>Bundle identity for bundle gift rows.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Bundle revision for bundle gift rows.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>Awarded gift quantity.</summary>
    public decimal Quantity { get; private set; }
    /// <summary>Authorized gift supplier Party resolved from the frozen reference.</summary>
    public Guid SupplierPartyId { get; private set; }
    /// <summary>marketplace | supplier reference Offer authority.</summary>
    public string Authority { get; private set; } = "";
    /// <summary>Effective funding plan at confirmation.</summary>
    public Guid PlanId { get; private set; }
    /// <summary>Campaign market used for price resolution.</summary>
    public string Market { get; private set; } = "";
    /// <summary>ISO 4217 currency of the contract document and resolved price.</summary>
    public string Currency { get; private set; } = "";
    /// <summary>Frozen authored minor-unit scale; null only on legacy pre-scale commitments.</summary>
    public int? CurrencyDecimalPlaces { get; private set; }
    /// <summary>Offer sales channel used for price resolution.</summary>
    public int SalesChannel { get; private set; }
    /// <summary>Resolved active base price identity.</summary>
    public Guid PriceId { get; private set; }
    /// <summary>Resolved unit price in minor units.</summary>
    public long UnitPriceMinor { get; private set; }
    /// <summary>Total committed financial basis in minor units.</summary>
    public long TotalMinor { get; private set; }
    /// <summary>The customer never pays for a gift.</summary>
    public long CustomerChargeMinor { get; private set; }
    /// <summary>Confirmation instant.</summary>
    public DateTimeOffset CommittedAt { get; private set; }

    /// <summary>Creates one immutable gift commitment header.</summary>
    public static CampaignGiftCommitment Create(Guid commitmentId, Guid revisionId, Guid benefitId,
        Guid? giftItemId, Guid? tierGiftId, string rowKind, Guid referenceOfferId, Guid? bundleId,
        long? bundleRevision, decimal quantity, Guid supplierPartyId, string authority, Guid planId,
        string market, string currency, int salesChannel, Guid priceId, long unitPriceMinor, long totalMinor,
        DateTimeOffset committedAt, int currencyDecimalPlaces)
    {
        if (commitmentId == Guid.Empty || revisionId == Guid.Empty || benefitId == Guid.Empty
            || giftItemId == Guid.Empty || tierGiftId == Guid.Empty || referenceOfferId == Guid.Empty
            || bundleId == Guid.Empty || supplierPartyId == Guid.Empty || planId == Guid.Empty
            || priceId == Guid.Empty || !CampaignQuantity.IsExactAtAnyScale(quantity, rowKind == "bundle" ? 0 : 6) || unitPriceMinor <= 0 || totalMinor <= 0
            || committedAt == default || currencyDecimalPlaces is < 0 or > 4)
            throw Invalid();
        if ((giftItemId is not null) == (tierGiftId is not null)) throw Invalid();
        var offer = rowKind == "offer";
        var bundle = rowKind == "bundle";
        if (!offer && !bundle) throw Invalid();
        if (offer && (bundleId is not null || bundleRevision is not null)) throw Invalid();
        if (bundle && (bundleId is null || bundleRevision is < 1)) throw Invalid();
        if (authority is not ("marketplace" or "supplier")) throw Invalid();
        var normalizedMarket = (market ?? "").Trim();
        if (normalizedMarket.Length is < 1 or > 16) throw Invalid();
        var normalizedCurrency = (currency ?? "").Trim().ToUpperInvariant();
        if (normalizedCurrency.Length != 3 || normalizedCurrency.Any(c => c is < 'A' or > 'Z')) throw Invalid();
        if (salesChannel is < 0 or > 5) throw Invalid();
        return new CampaignGiftCommitment
        {
            CommitmentId = commitmentId, RevisionId = revisionId, BenefitId = benefitId,
            GiftItemId = giftItemId, TierGiftId = tierGiftId, RowKind = rowKind,
            ReferenceOfferId = referenceOfferId, BundleId = bundleId, BundleRevision = bundleRevision,
            Quantity = quantity, SupplierPartyId = supplierPartyId, Authority = authority, PlanId = planId,
            Market = normalizedMarket, Currency = normalizedCurrency, CurrencyDecimalPlaces = currencyDecimalPlaces,
            SalesChannel = salesChannel,
            PriceId = priceId, UnitPriceMinor = unitPriceMinor, TotalMinor = totalMinor,
            CustomerChargeMinor = 0, CommittedAt = committedAt,
        };
    }

    private static ContractOperationException Invalid() =>
        new(PromotionErrorCodes.CampaignValidation);
}

/// <summary>Committed share of one funding participant for a confirmed gift basis.</summary>
public sealed class CampaignGiftCommitmentShare
{
    private CampaignGiftCommitmentShare() { }
    /// <summary>Stable share identity.</summary>
    public Guid ShareId { get; private set; }
    /// <summary>Owning gift commitment.</summary>
    public Guid CommitmentId { get; private set; }
    /// <summary>Owning confirmed contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Funding allocation that produced this share.</summary>
    public Guid AllocationId { get; private set; }
    /// <summary>Allocation ordering inside the funding plan.</summary>
    public int AllocationOrder { get; private set; }
    /// <summary>platform | seller | partner.</summary>
    public string PartyType { get; private set; } = "";
    /// <summary>Concrete partner Party for partner shares; null where context resolves the party.</summary>
    public Guid? PartyId { get; private set; }
    /// <summary>Effective normalized share in basis points.</summary>
    public int ShareBps { get; private set; }
    /// <summary>Committed share amount in minor units.</summary>
    public long ShareAmountMinor { get; private set; }

    /// <summary>Creates one immutable committed funding share row.</summary>
    public static CampaignGiftCommitmentShare Create(Guid shareId, Guid commitmentId, Guid revisionId,
        Guid allocationId, int allocationOrder, string partyType, Guid? partyId, int shareBps,
        long shareAmountMinor)
    {
        if (shareId == Guid.Empty || commitmentId == Guid.Empty || revisionId == Guid.Empty
            || allocationId == Guid.Empty || allocationOrder < 0
            || partyType is not ("platform" or "seller" or "partner")
            || partyId == Guid.Empty || shareBps is < 0 or > 10000 || shareAmountMinor < 0)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignGiftCommitmentShare
        {
            ShareId = shareId, CommitmentId = commitmentId, RevisionId = revisionId,
            AllocationId = allocationId, AllocationOrder = allocationOrder, PartyType = partyType,
            PartyId = partyId, ShareBps = shareBps, ShareAmountMinor = shareAmountMinor,
        };
    }
}
