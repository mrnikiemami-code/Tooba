using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Typed S11 benefit row persisted in promotion.campaign_benefits. Covers the nine approved benefit
/// families as a single form and the tiered receipt form (form=tiered, family=null).
/// </summary>
public sealed class CampaignBenefit
{
    private CampaignBenefit() { }

    /// <summary>Stable benefit identity within the revision.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Deterministic ordering inside the revision.</summary>
    public int BenefitOrder { get; private set; }
    /// <summary>single | tiered.</summary>
    public string Form { get; private set; } = "";
    /// <summary>One of the nine approved families for single form; null for tiered form.</summary>
    public string? Family { get; private set; }
    /// <summary>quantity | spend for tiered form; null for single.</summary>
    public string? TierBasis { get; private set; }
    /// <summary>final | cumulative for tiered form; marginal stays gated.</summary>
    public string? TierMode { get; private set; }
    /// <summary>Authoritative aggregate quantity precision 0..9 for quantity-tiered benefits.</summary>
    public short? QuantityPrecision { get; private set; }
    /// <summary>once | repeating.</summary>
    public string? ReceiptMode { get; private set; }
    /// <summary>Completed eligible paid quantity per repetition when repeating.</summary>
    public decimal? RepeatStep { get; private set; }
    /// <summary>Optional repetition cap.</summary>
    public int? RepeatCap { get; private set; }
    /// <summary>PercentageOff rate in basis points 0..10000.</summary>
    public int? PercentageBps { get; private set; }
    /// <summary>FixedAmountOff amount in campaign currency minor units.</summary>
    public long? AmountMinor { get; private set; }
    /// <summary>total | per_unit | repeating_combination.</summary>
    public string? FixedMode { get; private set; }
    /// <summary>unit | bundle for SetPrice.</summary>
    public string? SetPriceVariant { get; private set; }
    /// <summary>Items-bound exact Offer matrix; null denotes the legacy explicit-target shape.</summary>
    public string? SetPriceScopeMode { get; private set; }
    /// <summary>Owner-derived exact market, currency and eligible Offer identity binding.</summary>
    public string? SetPriceScopeBinding { get; private set; }
    /// <summary>Catalog-owned bundle identity for SetPrice bundle variant.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Immutable Catalog bundle revision.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>fixed_all_of | choose_n (choose_n stays gated).</summary>
    public string? BundleCompositionMode { get; private set; }
    /// <summary>Gated choose-N count.</summary>
    public int? ChooseNCount { get; private set; }
    /// <summary>Bundle special price in minor units.</summary>
    public long? BundlePriceMinor { get; private set; }
    /// <summary>GiftChoice fixed choose count (always 1).</summary>
    public int? ChooseCount { get; private set; }
    /// <summary>free | percentage | fixed.</summary>
    public string? ShippingDiscountKind { get; private set; }
    /// <summary>all_authorized | selected.</summary>
    public string? ShippingMethodScope { get; private set; }
    /// <summary>Shipping percentage rate in basis points.</summary>
    public int? ShippingPercentageBps { get; private set; }
    /// <summary>Shipping fixed amount in minor units.</summary>
    public long? ShippingAmountMinor { get; private set; }
    /// <summary>Cashback credit version (2).</summary>
    public short? CreditVersion { get; private set; }
    /// <summary>percentage | fixed for cashback.</summary>
    public string? CreditKind { get; private set; }
    /// <summary>Cashback percentage rate in basis points.</summary>
    public int? CreditPercentageBps { get; private set; }
    /// <summary>Cashback fixed amount in minor units.</summary>
    public long? CreditAmountMinor { get; private set; }
    /// <summary>never | days.</summary>
    public string? CreditExpiryKind { get; private set; }
    /// <summary>Credit expiry days measured from release.</summary>
    public int? CreditExpiryDays { get; private set; }
    /// <summary>LoyaltyPoints version (2).</summary>
    public short? LoyaltyVersion { get; private set; }
    /// <summary>fixed | per_spend_increment.</summary>
    public string? LoyaltyAwardMode { get; private set; }
    /// <summary>Fixed loyalty points awarded once.</summary>
    public int? LoyaltyFixedPoints { get; private set; }
    /// <summary>Spend increment in minor units for per_spend_increment mode.</summary>
    public long? LoyaltyIncrementMinor { get; private set; }
    /// <summary>Points per completed increment.</summary>
    public int? LoyaltyPointsPerIncrement { get; private set; }
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Creates one typed benefit row satisfying every frozen check constraint.</summary>
    public static CampaignBenefit Create(Guid revisionId, int order, BenefitInput input, DateTimeOffset now)
    {
        if (revisionId == Guid.Empty || input.BenefitId == Guid.Empty || order < 0)
            throw Invalid();
        var single = input.Form == CampaignContractRules.Single;
        if (!single && input.Form != CampaignContractRules.Tiered) throw Invalid();
        if (single && (input.Family is null || !CampaignContractRules.Families.Contains(input.Family)
            || input.TierBasis is not null || input.TierMode is not null || input.QuantityPrecision is not null))
            throw Invalid();
        if (!single && (input.Family is not null
            || input.TierBasis is not ("quantity" or "spend")
            || input.TierMode is not ("final" or "cumulative")
            || (input.TierBasis == "quantity"
                ? input.QuantityPrecision is not (>= 0 and <= 6)
                : input.QuantityPrecision is not null)))
            throw Invalid();
        if (input.ReceiptMode is not (null or "once" or "repeating")) throw Invalid();
        if (input.RepeatStep is { } step && !CampaignQuantity.IsExactAtAnyScale(step, 6) || input.RepeatCap is < 1) throw Invalid();
        if (input.PercentageBps is (< 0 or > 10000) || input.AmountMinor is <= 0) throw Invalid();
        if (input.FixedMode is not (null or "total" or "per_unit" or "repeating_combination")) throw Invalid();
        if (input.SetPriceVariant is not (null or "unit" or "bundle")) throw Invalid();
        CampaignScopedPriceMatrix.RequireShape(input, requireBinding: true);
        if (input.BundleId == Guid.Empty || input.BundleRevision is < 1) throw Invalid();
        if (input.BundleCompositionMode is not (null or "fixed_all_of" or "choose_n")) throw Invalid();
        if (input.ChooseNCount is < 1 || input.BundlePriceMinor is <= 0 || input.ChooseCount is < 1) throw Invalid();
        if ((input.BundleCompositionMode == "choose_n") != (input.ChooseNCount is not null)) throw Invalid();
        if (input.ShippingDiscountKind is not (null or "free" or "percentage" or "fixed")) throw Invalid();
        if (input.ShippingMethodScope is not (null or "all_authorized" or "selected")) throw Invalid();
        if (input.ShippingPercentageBps is < 1 or > 10000 || input.ShippingAmountMinor is <= 0) throw Invalid();
        if (input.CreditVersion is not (null or 2) || input.CreditKind is not (null or "percentage" or "fixed")
            || input.CreditPercentageBps is < 1 or > 10000 || input.CreditAmountMinor is <= 0
            || input.CreditExpiryKind is not (null or "never" or "days") || input.CreditExpiryDays is < 1)
            throw Invalid();
        if (input.LoyaltyVersion is not (null or 2)
            || input.LoyaltyAwardMode is not (null or "fixed" or "per_spend_increment")
            || input.LoyaltyFixedPoints is < 1 || input.LoyaltyIncrementMinor is <= 0
            || input.LoyaltyPointsPerIncrement is < 1)
            throw Invalid();
        return Build(revisionId, order, input, now, single);
    }

    private static CampaignBenefit Build(Guid revisionId, int order, BenefitInput input, DateTimeOffset now,
        bool single)
    {
        var row = new CampaignBenefit
        {
            BenefitId = input.BenefitId, RevisionId = revisionId, BenefitOrder = order, Form = input.Form,
            Family = input.Family, TierBasis = input.TierBasis, TierMode = input.TierMode,
            QuantityPrecision = input.QuantityPrecision, ReceiptMode = input.ReceiptMode,
            RepeatStep = input.RepeatStep, RepeatCap = input.RepeatCap, PercentageBps = input.PercentageBps,
            AmountMinor = input.AmountMinor, FixedMode = input.FixedMode, SetPriceVariant = input.SetPriceVariant,
            SetPriceScopeMode = input.SetPriceScopeMode, SetPriceScopeBinding = input.SetPriceScopeBinding,
            BundleId = input.BundleId, BundleRevision = input.BundleRevision,
            BundleCompositionMode = input.BundleCompositionMode, ChooseNCount = input.ChooseNCount,
            BundlePriceMinor = input.BundlePriceMinor, ChooseCount = input.ChooseCount,
            ShippingDiscountKind = input.ShippingDiscountKind, ShippingMethodScope = input.ShippingMethodScope,
            ShippingPercentageBps = input.ShippingPercentageBps, ShippingAmountMinor = input.ShippingAmountMinor,
            CreditVersion = input.CreditVersion, CreditKind = input.CreditKind,
            CreditPercentageBps = input.CreditPercentageBps, CreditAmountMinor = input.CreditAmountMinor,
            CreditExpiryKind = input.CreditExpiryKind, CreditExpiryDays = input.CreditExpiryDays,
            LoyaltyVersion = input.LoyaltyVersion, LoyaltyAwardMode = input.LoyaltyAwardMode,
            LoyaltyFixedPoints = input.LoyaltyFixedPoints, LoyaltyIncrementMinor = input.LoyaltyIncrementMinor,
            LoyaltyPointsPerIncrement = input.LoyaltyPointsPerIncrement,
            CreatedAt = now, UpdatedAt = now,
        };
        if (!single)
        {
            var tieredClean = row.PercentageBps is null && row.AmountMinor is null && row.FixedMode is null
                && row.SetPriceVariant is null && row.BundleId is null && row.BundleRevision is null
                && row.BundleCompositionMode is null && row.ChooseNCount is null && row.BundlePriceMinor is null
                && row.ChooseCount is null && row.ShippingDiscountKind is null && row.ShippingMethodScope is null
                && row.ShippingPercentageBps is null && row.ShippingAmountMinor is null
                && row.CreditVersion is null && row.CreditKind is null && row.CreditPercentageBps is null
                && row.CreditAmountMinor is null && row.CreditExpiryKind is null && row.CreditExpiryDays is null
                && row.LoyaltyVersion is null && row.LoyaltyAwardMode is null && row.LoyaltyFixedPoints is null
                && row.LoyaltyIncrementMinor is null && row.LoyaltyPointsPerIncrement is null
                && row.ReceiptMode is null && row.RepeatStep is null && row.RepeatCap is null;
            if (!tieredClean) throw Invalid();
            return row;
        }
        var valid = row.Family switch
        {
            "percentage_off" => row.ReceiptMode == "once" && row.RepeatStep is null && row.RepeatCap is null
                && row.PercentageBps is not null && SingleClean(row, "percentage"),
            "fixed_amount_off" => row.ReceiptMode is not null && row.AmountMinor is not null && row.FixedMode is not null
                && SingleClean(row, "fixed")
                && (row.FixedMode == "repeating_combination"
                    ? row.ReceiptMode == "repeating" && row.RepeatStep is null && row.PercentageBps is null
                    : row.FixedMode is "total" or "per_unit" && row.ReceiptMode == "once"
                        && row.RepeatStep is null && row.RepeatCap is null),
            "set_price" => SingleClean(row, "setprice")
                && (row.SetPriceVariant == "unit"
                    ? row.ReceiptMode == "once" && row.RepeatStep is null && row.RepeatCap is null
                        && row.BundleId is null && row.BundleRevision is null && row.BundleCompositionMode is null
                        && row.BundlePriceMinor is null && row.ChooseNCount is null
                    : row.ReceiptMode is "once" or "repeating" && row.RepeatStep is null
                        && (row.ReceiptMode == "repeating" || row.RepeatCap is null)
                        && row.BundleId is not null && row.BundleRevision is not null
                        && row.BundleCompositionMode is not null && row.BundlePriceMinor is not null),
            "gift_product" or "gift_bundle" => SingleClean(row, "gift") && row.ChooseCount is null
                && (row.ReceiptMode == "once" && row.RepeatStep is null && row.RepeatCap is null
                    || row.ReceiptMode == "repeating" && row.RepeatStep is not null),
            "gift_choice" => SingleClean(row, "gift") && row.ChooseCount == 1 && row.ReceiptMode == "once"
                && row.RepeatStep is null && row.RepeatCap is null,
            "shipping_discount" => SingleClean(row, "shipping") && row.ReceiptMode == "once"
                && row.RepeatStep is null && row.RepeatCap is null
                && row.ShippingDiscountKind is not null && row.ShippingMethodScope is not null
                && (row.ShippingDiscountKind == "free" ? row.ShippingPercentageBps is null && row.ShippingAmountMinor is null
                    : row.ShippingDiscountKind == "percentage" ? row.ShippingPercentageBps is not null && row.ShippingAmountMinor is null
                    : row.ShippingPercentageBps is null && row.ShippingAmountMinor is not null),
            "cashback" => SingleClean(row, "cashback") && row.ReceiptMode == "once" && row.RepeatStep is null
                && row.RepeatCap is null && row.CreditVersion == 2 && row.CreditKind is not null
                && row.CreditExpiryKind is not null
                && (row.CreditKind == "percentage"
                    ? row.CreditPercentageBps is not null && row.CreditAmountMinor is null
                    : row.CreditPercentageBps is null && row.CreditAmountMinor is not null)
                && (row.CreditExpiryKind == "never" ? row.CreditExpiryDays is null : row.CreditExpiryDays is not null),
            "loyalty_points" => SingleClean(row, "loyalty") && row.ReceiptMode == "once" && row.RepeatStep is null
                && row.RepeatCap is null && row.LoyaltyVersion == 2 && row.LoyaltyAwardMode is not null
                && (row.LoyaltyAwardMode == "fixed"
                    ? row.LoyaltyFixedPoints is not null && row.LoyaltyIncrementMinor is null
                        && row.LoyaltyPointsPerIncrement is null
                    : row.LoyaltyFixedPoints is null && row.LoyaltyIncrementMinor is not null
                        && row.LoyaltyPointsPerIncrement is not null),
            _ => false,
        };
        if (!valid) throw Invalid();
        return row;
    }

    // Ensures fields outside the family's own shape stay null.
    private static bool SingleClean(CampaignBenefit row, string keep) => keep switch
    {
        "percentage" => row.AmountMinor is null && row.FixedMode is null && row.SetPriceVariant is null
            && row.BundleId is null && row.BundleRevision is null && row.BundleCompositionMode is null
            && row.BundlePriceMinor is null && row.ChooseCount is null && row.ShippingDiscountKind is null
            && row.ShippingMethodScope is null && row.ShippingPercentageBps is null && row.ShippingAmountMinor is null
            && row.CreditVersion is null && row.CreditKind is null && row.CreditPercentageBps is null
            && row.CreditAmountMinor is null && row.CreditExpiryKind is null && row.CreditExpiryDays is null
            && row.LoyaltyVersion is null && row.LoyaltyAwardMode is null && row.LoyaltyFixedPoints is null
            && row.LoyaltyIncrementMinor is null && row.LoyaltyPointsPerIncrement is null,
        "fixed" => row.PercentageBps is null && row.SetPriceVariant is null && row.BundleId is null
            && row.BundleRevision is null && row.BundleCompositionMode is null && row.BundlePriceMinor is null
            && row.ChooseCount is null && row.ShippingDiscountKind is null && row.ShippingMethodScope is null
            && row.ShippingPercentageBps is null && row.ShippingAmountMinor is null && row.CreditVersion is null
            && row.CreditKind is null && row.CreditPercentageBps is null && row.CreditAmountMinor is null
            && row.CreditExpiryKind is null && row.CreditExpiryDays is null && row.LoyaltyVersion is null
            && row.LoyaltyAwardMode is null && row.LoyaltyFixedPoints is null && row.LoyaltyIncrementMinor is null
            && row.LoyaltyPointsPerIncrement is null,
        "setprice" => row.PercentageBps is null && row.AmountMinor is null && row.FixedMode is null
            && row.ChooseCount is null && row.ShippingDiscountKind is null && row.ShippingMethodScope is null
            && row.ShippingPercentageBps is null && row.ShippingAmountMinor is null && row.CreditVersion is null
            && row.CreditKind is null && row.CreditPercentageBps is null && row.CreditAmountMinor is null
            && row.CreditExpiryKind is null && row.CreditExpiryDays is null && row.LoyaltyVersion is null
            && row.LoyaltyAwardMode is null && row.LoyaltyFixedPoints is null && row.LoyaltyIncrementMinor is null
            && row.LoyaltyPointsPerIncrement is null,
        "gift" => row.PercentageBps is null && row.AmountMinor is null && row.FixedMode is null
            && row.SetPriceVariant is null && row.BundleId is null && row.BundleRevision is null
            && row.BundleCompositionMode is null && row.BundlePriceMinor is null && row.ShippingDiscountKind is null
            && row.ShippingMethodScope is null && row.ShippingPercentageBps is null && row.ShippingAmountMinor is null
            && row.CreditVersion is null && row.CreditKind is null && row.CreditPercentageBps is null
            && row.CreditAmountMinor is null && row.CreditExpiryKind is null && row.CreditExpiryDays is null
            && row.LoyaltyVersion is null && row.LoyaltyAwardMode is null && row.LoyaltyFixedPoints is null
            && row.LoyaltyIncrementMinor is null && row.LoyaltyPointsPerIncrement is null,
        "shipping" => row.PercentageBps is null && row.AmountMinor is null && row.FixedMode is null
            && row.SetPriceVariant is null && row.BundleId is null && row.BundleRevision is null
            && row.BundleCompositionMode is null && row.BundlePriceMinor is null && row.ChooseCount is null
            && row.CreditVersion is null && row.CreditKind is null && row.CreditPercentageBps is null
            && row.CreditAmountMinor is null && row.CreditExpiryKind is null && row.CreditExpiryDays is null
            && row.LoyaltyVersion is null && row.LoyaltyAwardMode is null && row.LoyaltyFixedPoints is null
            && row.LoyaltyIncrementMinor is null && row.LoyaltyPointsPerIncrement is null,
        "cashback" => row.PercentageBps is null && row.AmountMinor is null && row.FixedMode is null
            && row.SetPriceVariant is null && row.BundleId is null && row.BundleRevision is null
            && row.BundleCompositionMode is null && row.BundlePriceMinor is null && row.ChooseCount is null
            && row.ShippingDiscountKind is null && row.ShippingMethodScope is null && row.ShippingPercentageBps is null
            && row.ShippingAmountMinor is null && row.LoyaltyVersion is null && row.LoyaltyAwardMode is null
            && row.LoyaltyFixedPoints is null && row.LoyaltyIncrementMinor is null
            && row.LoyaltyPointsPerIncrement is null,
        _ => row.PercentageBps is null && row.AmountMinor is null && row.FixedMode is null
            && row.SetPriceVariant is null && row.BundleId is null && row.BundleRevision is null
            && row.BundleCompositionMode is null && row.BundlePriceMinor is null && row.ChooseCount is null
            && row.ShippingDiscountKind is null && row.ShippingMethodScope is null && row.ShippingPercentageBps is null
            && row.ShippingAmountMinor is null && row.CreditVersion is null && row.CreditKind is null
            && row.CreditPercentageBps is null && row.CreditAmountMinor is null && row.CreditExpiryKind is null
            && row.CreditExpiryDays is null,
    };

    private static ContractOperationException Invalid() =>
        new(PromotionErrorCodes.CampaignValidation);
}

/// <summary>Typed Offer or Bundle gift row persisted in promotion.campaign_benefit_gift_items.</summary>
public sealed class CampaignBenefitGiftItem
{
    private CampaignBenefitGiftItem() { }
    /// <summary>Stable gift row identity.</summary>
    public Guid GiftItemId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Row ordering inside the benefit.</summary>
    public int RowOrder { get; private set; }
    /// <summary>offer | bundle.</summary>
    public string RowKind { get; private set; } = "";
    /// <summary>Reference Offer identity for both row kinds.</summary>
    public Guid? OfferId { get; private set; }
    /// <summary>Bundle identity for row_kind=bundle.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Immutable bundle revision for row_kind=bundle.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>Gift quantity (positive, trusted precision).</summary>
    public decimal Quantity { get; private set; }
    /// <summary>Authorized supplier Party when resolved.</summary>
    public Guid? SupplierPartyId { get; private set; }

    /// <summary>Creates one typed gift row; supplier is server-resolved, never client-supplied.</summary>
    public static CampaignBenefitGiftItem Create(Guid revisionId, Guid benefitId, int rowOrder,
        GiftRowInput input, Guid? supplierPartyId)
    {
        if (revisionId == Guid.Empty || benefitId == Guid.Empty || input.RowId == Guid.Empty || rowOrder < 0
            || !CampaignQuantity.IsExactAtAnyScale(input.Quantity, input.RowKind == "bundle" ? 0 : 6) || supplierPartyId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var offer = input.RowKind == "offer";
        var bundle = input.RowKind == "bundle";
        if (!offer && !bundle) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.OfferId is null || input.OfferId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (offer && (input.BundleId is not null || input.BundleRevision is not null))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (bundle && (input.BundleId is null || input.BundleId == Guid.Empty || input.BundleRevision is < 1))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitGiftItem
        {
            GiftItemId = input.RowId, RevisionId = revisionId, BenefitId = benefitId, RowOrder = rowOrder,
            RowKind = input.RowKind, OfferId = input.OfferId, BundleId = input.BundleId,
            BundleRevision = input.BundleRevision, Quantity = input.Quantity, SupplierPartyId = supplierPartyId,
        };
    }
}

/// <summary>Explicit Offer or exact bundle-revision special-price target for SetPrice unit variant.</summary>
public sealed class CampaignBenefitSetPriceTarget
{
    private CampaignBenefitSetPriceTarget() { }
    /// <summary>Stable target identity.</summary>
    public Guid TargetId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning SetPrice benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Explicit priceable Offer identity; absent for a bundle.</summary>
    public Guid? OfferId { get; private set; }
    /// <summary>Null is the historical ordinary Offer shape.</summary>
    public string? TargetKind { get; private set; }
    /// <summary>Exact priceable bundle identity.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Exact immutable bundle revision.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>Special price strictly below current price in minor units.</summary>
    public long SpecialPriceMinor { get; private set; }
    /// <summary>ISO 4217 currency of the special price.</summary>
    public string Currency { get; private set; } = "";
    /// <summary>Target ordering inside the benefit.</summary>
    public int TargetOrder { get; private set; }

    /// <summary>Creates one explicit set-price target.</summary>
    public static CampaignBenefitSetPriceTarget Create(Guid revisionId, Guid benefitId, int targetOrder,
        SetPriceTargetInput input)
    {
        var currency = (input.Currency ?? "").Trim().ToUpperInvariant();
        if (revisionId == Guid.Empty || benefitId == Guid.Empty || input.TargetId == Guid.Empty
            || !CampaignScopedPriceMatrix.HasValidTargetKey(input) || input.SpecialPriceMinor <= 0 || targetOrder < 0
            || currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitSetPriceTarget
        {
            TargetId = input.TargetId, RevisionId = revisionId, BenefitId = benefitId, OfferId = input.OfferId,
            TargetKind = input.TargetKind, BundleId = input.BundleId, BundleRevision = input.BundleRevision,
            SpecialPriceMinor = input.SpecialPriceMinor, Currency = currency, TargetOrder = targetOrder,
        };
    }
}

/// <summary>Configured eligible product quantity for repeating-combination FixedAmountOff.</summary>
public sealed class CampaignBenefitCombinationItem
{
    private CampaignBenefitCombinationItem() { }
    /// <summary>Stable combination row identity.</summary>
    public Guid CombinationItemId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning FixedAmountOff benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Eligible Catalog product identity.</summary>
    public Guid ProductId { get; private set; }
    /// <summary>Required quantity per complete composition.</summary>
    public int RequiredQuantity { get; private set; }
    /// <summary>Row ordering inside the benefit.</summary>
    public int ItemOrder { get; private set; }

    /// <summary>Creates one repeating-combination product row.</summary>
    public static CampaignBenefitCombinationItem Create(Guid revisionId, Guid benefitId, int itemOrder,
        CombinationItemInput input)
    {
        if (revisionId == Guid.Empty || benefitId == Guid.Empty || input.CombinationItemId == Guid.Empty
            || input.ProductId == Guid.Empty || input.RequiredQuantity < 1 || itemOrder < 0)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitCombinationItem
        {
            CombinationItemId = input.CombinationItemId, RevisionId = revisionId, BenefitId = benefitId,
            ProductId = input.ProductId, RequiredQuantity = input.RequiredQuantity, ItemOrder = itemOrder,
        };
    }
}

/// <summary>Selected shipping method code for shipping_discount with selected scope.</summary>
public sealed class CampaignBenefitShippingMethod
{
    private CampaignBenefitShippingMethod() { }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning ShippingDiscount benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Authoritative shipping method code.</summary>
    public string MethodCode { get; private set; } = "";
    /// <summary>Method ordering inside the benefit.</summary>
    public int MethodOrder { get; private set; }

    /// <summary>Creates one selected shipping method row.</summary>
    public static CampaignBenefitShippingMethod Create(Guid revisionId, Guid benefitId, int methodOrder,
        string? methodCode)
    {
        var code = (methodCode ?? "").Trim();
        if (revisionId == Guid.Empty || benefitId == Guid.Empty || methodOrder < 0
            || code.Length is < 1 or > 64)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitShippingMethod
        {
            RevisionId = revisionId, BenefitId = benefitId, MethodOrder = methodOrder, MethodCode = code,
        };
    }
}

/// <summary>Inclusive quantity or spend tier bound to a tiered benefit.</summary>
public sealed class CampaignBenefitTier
{
    private CampaignBenefitTier() { }
    /// <summary>Stable tier identity.</summary>
    public Guid TierId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning tiered benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>quantity | spend.</summary>
    public string Basis { get; private set; } = "";
    /// <summary>Tier ordering inside the benefit.</summary>
    public int TierOrder { get; private set; }
    /// <summary>Inclusive quantity lower bound.</summary>
    public decimal? QuantityFrom { get; private set; }
    /// <summary>Inclusive quantity upper bound.</summary>
    public decimal? QuantityTo { get; private set; }
    /// <summary>Inclusive spend lower bound in minor units.</summary>
    public long? SpendFromMinor { get; private set; }
    /// <summary>Inclusive spend upper bound in minor units.</summary>
    public long? SpendToMinor { get; private set; }

    /// <summary>Creates one inclusive tier bound row.</summary>
    public static CampaignBenefitTier Create(Guid revisionId, Guid benefitId, int tierOrder, TierInput input)
    {
        if (revisionId == Guid.Empty || benefitId == Guid.Empty || input.TierId == Guid.Empty || tierOrder < 0)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.Basis == "quantity")
        {
            if (input.QuantityFrom is null || input.QuantityTo is null || input.QuantityFrom <= 0
                || input.QuantityTo < input.QuantityFrom
                || !CampaignQuantity.IsExactAtAnyScale(input.QuantityFrom.Value, 6)
                || !CampaignQuantity.IsExactAtAnyScale(input.QuantityTo.Value, 6) || input.SpendFromMinor is not null
                || input.SpendToMinor is not null)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
        else if (input.Basis == "spend")
        {
            if (input.SpendFromMinor is null || input.SpendToMinor is null || input.SpendFromMinor <= 0
                || input.SpendToMinor < input.SpendFromMinor || input.QuantityFrom is not null
                || input.QuantityTo is not null)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
        else throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitTier
        {
            TierId = input.TierId, RevisionId = revisionId, BenefitId = benefitId, Basis = input.Basis,
            TierOrder = tierOrder, QuantityFrom = input.QuantityFrom, QuantityTo = input.QuantityTo,
            SpendFromMinor = input.SpendFromMinor, SpendToMinor = input.SpendToMinor,
        };
    }
}

/// <summary>Per-tier percentage or fixed monetary component (max one of each per tier).</summary>
public sealed class CampaignBenefitTierComponent
{
    private CampaignBenefitTierComponent() { }
    /// <summary>Stable component identity.</summary>
    public Guid ComponentId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning tier.</summary>
    public Guid TierId { get; private set; }
    /// <summary>percentage | fixed.</summary>
    public string ComponentKind { get; private set; } = "";
    /// <summary>Percentage rate in basis points when component_kind=percentage.</summary>
    public int? PercentageBps { get; private set; }
    /// <summary>Fixed amount in minor units when component_kind=fixed.</summary>
    public long? AmountMinor { get; private set; }
    /// <summary>Component ordering inside the tier.</summary>
    public int ComponentOrder { get; private set; }

    /// <summary>Creates one tier component row.</summary>
    public static CampaignBenefitTierComponent Create(Guid revisionId, Guid tierId, int componentOrder,
        TierComponentInput input)
    {
        if (revisionId == Guid.Empty || tierId == Guid.Empty || input.ComponentId == Guid.Empty
            || componentOrder < 0)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var percentage = input.ComponentKind == "percentage" && input.PercentageBps is >= 0 and <= 10000
            && input.AmountMinor is null;
        var fixedAmount = input.ComponentKind == "fixed" && input.AmountMinor is > 0
            && input.PercentageBps is null;
        if (!percentage && !fixedAmount)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitTierComponent
        {
            ComponentId = input.ComponentId, RevisionId = revisionId, TierId = tierId,
            ComponentKind = input.ComponentKind, PercentageBps = input.PercentageBps,
            AmountMinor = input.AmountMinor, ComponentOrder = componentOrder,
        };
    }
}

/// <summary>Per-tier typed gift row persisted in promotion.campaign_benefit_tier_gifts.</summary>
public sealed class CampaignBenefitTierGift
{
    private CampaignBenefitTierGift() { }
    /// <summary>Stable tier gift identity.</summary>
    public Guid TierGiftId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning tier.</summary>
    public Guid TierId { get; private set; }
    /// <summary>Gift ordering inside the tier.</summary>
    public int GiftOrder { get; private set; }
    /// <summary>offer | bundle.</summary>
    public string RowKind { get; private set; } = "";
    /// <summary>Reference Offer identity for both row kinds.</summary>
    public Guid? OfferId { get; private set; }
    /// <summary>Bundle identity for row_kind=bundle.</summary>
    public Guid? BundleId { get; private set; }
    /// <summary>Immutable bundle revision for row_kind=bundle.</summary>
    public long? BundleRevision { get; private set; }
    /// <summary>Gift quantity (positive, trusted precision).</summary>
    public decimal Quantity { get; private set; }
    /// <summary>Resolved reference supplier captured when this revision is saved.</summary>
    public Guid? SupplierPartyId { get; private set; }

    /// <summary>Creates one typed tier gift row.</summary>
    public static CampaignBenefitTierGift Create(Guid revisionId, Guid tierId, int giftOrder, GiftRowInput input,
        Guid? supplierPartyId)
    {
        if (revisionId == Guid.Empty || tierId == Guid.Empty || input.RowId == Guid.Empty || giftOrder < 0
            || supplierPartyId == Guid.Empty
            || !CampaignQuantity.IsExactAtAnyScale(input.Quantity, input.RowKind == "bundle" ? 0 : 6))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        var offer = input.RowKind == "offer";
        var bundle = input.RowKind == "bundle";
        if (!offer && !bundle) throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.OfferId is null || input.OfferId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (offer && (input.BundleId is not null || input.BundleRevision is not null))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (bundle && (input.BundleId is null || input.BundleId == Guid.Empty || input.BundleRevision is < 1))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignBenefitTierGift
        {
            TierGiftId = input.RowId, RevisionId = revisionId, TierId = tierId, GiftOrder = giftOrder,
            RowKind = input.RowKind, OfferId = input.OfferId, BundleId = input.BundleId,
            BundleRevision = input.BundleRevision, Quantity = input.Quantity,
            SupplierPartyId = supplierPartyId,
        };
    }
}
