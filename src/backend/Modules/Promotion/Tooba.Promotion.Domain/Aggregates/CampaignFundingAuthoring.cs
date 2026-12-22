using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Campaign default or per-benefit override funding plan persisted in promotion.campaign_funding_plans.
/// Shares are stored in promotion.campaign_funding_allocations as integer basis points.
/// </summary>
public sealed class CampaignFundingPlan
{
    private CampaignFundingPlan() { }
    /// <summary>Stable plan identity.</summary>
    public Guid PlanId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>campaign_default | benefit_override.</summary>
    public string PlanScope { get; private set; } = "";
    /// <summary>Override target benefit; null for campaign default.</summary>
    public Guid? BenefitId { get; private set; }
    /// <summary>platform | seller | partner | shared.</summary>
    public string Mode { get; private set; } = "";
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Creates one funding plan header satisfying the frozen scope/target shape.</summary>
    public static CampaignFundingPlan Create(Guid revisionId, FundingPlanInput input, DateTimeOffset now)
    {
        if (revisionId == Guid.Empty || input.PlanId == Guid.Empty
            || input.PlanScope is not ("campaign_default" or "benefit_override")
            || input.Mode is not ("platform" or "seller" or "partner" or "shared"))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.PlanScope == "campaign_default" && input.BenefitId is not null)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (input.PlanScope == "benefit_override"
            && (input.BenefitId is null || input.BenefitId == Guid.Empty))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignFundingPlan
        {
            PlanId = input.PlanId, RevisionId = revisionId, PlanScope = input.PlanScope,
            BenefitId = input.BenefitId, Mode = input.Mode, CreatedAt = now, UpdatedAt = now,
        };
    }
}

/// <summary>Funding participant row with integer basis-point share.</summary>
public sealed class CampaignFundingAllocation
{
    private CampaignFundingAllocation() { }
    /// <summary>Stable allocation identity.</summary>
    public Guid AllocationId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning funding plan.</summary>
    public Guid PlanId { get; private set; }
    /// <summary>Allocation ordering inside the plan.</summary>
    public int AllocationOrder { get; private set; }
    /// <summary>platform | seller | partner.</summary>
    public string PartyType { get; private set; } = "";
    /// <summary>Party identity; nullable only where the role resolves contextually.</summary>
    public Guid? PartyId { get; private set; }
    /// <summary>Share in basis points 0..10000; stored without normalization or clamping.</summary>
    public int? ShareBps { get; private set; }

    /// <summary>Creates one funding allocation row.</summary>
    public static CampaignFundingAllocation Create(Guid revisionId, Guid planId, int order,
        FundingAllocationInput input)
    {
        if (revisionId == Guid.Empty || planId == Guid.Empty || input.AllocationId == Guid.Empty || order < 0
            || input.PartyType is not ("platform" or "seller" or "partner")
            || input.PartyId == Guid.Empty || input.ShareBps is < 0 or > 10000)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return new CampaignFundingAllocation
        {
            AllocationId = input.AllocationId, RevisionId = revisionId, PlanId = planId,
            AllocationOrder = order, PartyType = input.PartyType, PartyId = input.PartyId,
            ShareBps = input.ShareBps,
        };
    }
}

/// <summary>
/// Authoritative gift valuation row persisted in promotion.campaign_gift_valuations.
/// Binds gift identity, authority, basis, approved amount, currency and validity.
/// </summary>
public sealed class CampaignGiftValuation
{
    private CampaignGiftValuation() { }
    /// <summary>Stable valuation identity.</summary>
    public Guid ValuationId { get; private set; }
    /// <summary>Owning contract revision.</summary>
    public Guid RevisionId { get; private set; }
    /// <summary>Owning benefit.</summary>
    public Guid BenefitId { get; private set; }
    /// <summary>Benefit gift row when the valuation targets a benefit gift.</summary>
    public Guid? GiftItemId { get; private set; }
    /// <summary>Tier gift row when the valuation targets a tier gift.</summary>
    public Guid? TierGiftId { get; private set; }
    /// <summary>pending_supplier | valued | blocked.</summary>
    public string Status { get; private set; } = "";
    /// <summary>marketplace | supplier when valued.</summary>
    public string? Authority { get; private set; }
    /// <summary>Party identity of the valuation authority when resolved.</summary>
    public Guid? AuthorityPartyId { get; private set; }
    /// <summary>per_unit | per_package.</summary>
    public string? ValuationBasis { get; private set; }
    /// <summary>Approved economic value in minor units.</summary>
    public long? AmountMinor { get; private set; }
    /// <summary>ISO 4217 currency of the approved value.</summary>
    public string? Currency { get; private set; }
    /// <summary>Validity days when bounded.</summary>
    public int? ValidityDays { get; private set; }
    /// <summary>Supplier agreement or approval reference.</summary>
    public string? AgreementRef { get; private set; }
    /// <summary>Approval instant.</summary>
    public DateTimeOffset? ApprovedAt { get; private set; }
    /// <summary>Approving party identity.</summary>
    public Guid? ApprovedByPartyId { get; private set; }
    /// <summary>Creation instant.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Last update instant.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Creates one authoritative gift valuation row.</summary>
    public static CampaignGiftValuation Create(Guid revisionId, GiftValuationInput input, DateTimeOffset now)
    {
        if (revisionId == Guid.Empty || input.ValuationId == Guid.Empty || input.BenefitId == Guid.Empty
            || input.GiftItemId == Guid.Empty || input.TierGiftId == Guid.Empty
            || input.AuthorityPartyId == Guid.Empty || input.ApprovedByPartyId == Guid.Empty
            || input.Status is not ("pending_supplier" or "valued" or "blocked")
            || input.Authority is not (null or "marketplace" or "supplier")
            || input.ValuationBasis is not (null or "per_unit" or "per_package")
            || input.AmountMinor is <= 0 || input.ValidityDays is < 1)
            throw Invalid();
        var hasGift = input.GiftItemId is not null;
        var hasTierGift = input.TierGiftId is not null;
        if (hasGift == hasTierGift) throw Invalid();
        string? currency = null;
        if (input.Currency is not null)
        {
            currency = input.Currency.Trim().ToUpperInvariant();
            if (currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z')) throw Invalid();
        }
        if (input.Status == "valued")
        {
            if (input.Authority is null || input.ValuationBasis is null || input.AmountMinor is null
                || currency is null || input.ApprovedAt is null)
                throw Invalid();
        }
        else if (input.AmountMinor is not null || currency is not null || input.ApprovedAt is not null)
            throw Invalid();
        var agreement = string.IsNullOrWhiteSpace(input.AgreementRef) ? null : input.AgreementRef.Trim();
        if (agreement is { Length: > 128 }) throw Invalid();
        return new CampaignGiftValuation
        {
            ValuationId = input.ValuationId, RevisionId = revisionId, BenefitId = input.BenefitId,
            GiftItemId = input.GiftItemId, TierGiftId = input.TierGiftId, Status = input.Status,
            Authority = input.Authority, AuthorityPartyId = input.AuthorityPartyId,
            ValuationBasis = input.ValuationBasis, AmountMinor = input.AmountMinor, Currency = currency,
            ValidityDays = input.ValidityDays, AgreementRef = agreement, ApprovedAt = input.ApprovedAt,
            ApprovedByPartyId = input.ApprovedByPartyId, CreatedAt = now, UpdatedAt = now,
        };
    }

    /// <summary>Applies one server-authorized economic approval to a pending valuation row.</summary>
    public void Approve(string authority, Guid authorityPartyId, string basis, long amountMinor,
        string currency, int? validityDays, string? agreementRef, Guid approvedByPartyId,
        DateTimeOffset now)
    {
        if (Status != "pending_supplier" || RevisionId == Guid.Empty || ValuationId == Guid.Empty
            || BenefitId == Guid.Empty || authorityPartyId == Guid.Empty || approvedByPartyId == Guid.Empty
            || authority is not ("marketplace" or "supplier")
            || basis is not ("per_unit" or "per_package") || amountMinor <= 0
            || validityDays is < 1)
            throw Invalid();
        var normalizedCurrency = (currency ?? "").Trim().ToUpperInvariant();
        if (normalizedCurrency.Length != 3 || normalizedCurrency.Any(c => c is < 'A' or > 'Z'))
            throw Invalid();
        var agreement = string.IsNullOrWhiteSpace(agreementRef) ? null : agreementRef.Trim();
        if (agreement is { Length: > 128 }) throw Invalid();
        Status = "valued";
        Authority = authority;
        AuthorityPartyId = authorityPartyId;
        ValuationBasis = basis;
        AmountMinor = amountMinor;
        Currency = normalizedCurrency;
        ValidityDays = validityDays;
        AgreementRef = agreement;
        ApprovedAt = now;
        ApprovedByPartyId = approvedByPartyId;
        UpdatedAt = now;
    }

    private static ContractOperationException Invalid() =>
        new(PromotionErrorCodes.CampaignValidation);
}
