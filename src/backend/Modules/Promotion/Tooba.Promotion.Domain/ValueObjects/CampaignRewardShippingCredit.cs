namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Exact authenticated cart and confirmed candidate scope. Not a transport DTO
/// or a proof of final economic admission.</summary>
public sealed record CampaignRewardScopeStamp(Guid CartId, int CartVersion, Guid CampaignId,
    Guid RevisionId, string TermsFingerprint, string Currency, int CurrencyScale, IReadOnlyList<Guid> MatchedLineIds);

/// <summary>Independent deferred reward outcomes.</summary>
public enum CampaignRewardDeferredStatus
{
    /// <summary>Terms or arithmetic are invalid.</summary>
    Invalid,
    /// <summary>Required scope or evidence is unresolved.</summary>
    Blocked,
    /// <summary>Final selected net basis is unavailable.</summary>
    PendingNetBasis,
    /// <summary>Proved calculation yields zero award.</summary>
    NoAward,
    /// <summary>Valid independent calculation exists.</summary>
    Calculated,
}

/// <summary>Server-only selected group charge evidence. The owner must supply the actual
/// tax-exclusive customer shipping charge (not a carrier rate or total expenses).
/// No producer exists until the Order/Shipping attribution contract is admitted.</summary>
public sealed record CampaignRewardShippingCharge(Guid CartId, int CartVersion, long SelectionRevision,
    Guid GroupId, Guid SellerId, string MethodCode, string Currency, int CurrencyScale,
    Guid FulfillmentOwnerId, string FulfillmentOwnerKind, string CaptureId, long CaptureRevision,
    string QuoteId, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, long ChargeMinor);

/// <summary>Selected fulfillment group and optional owner charge evidence.</summary>
public sealed record CampaignRewardShippingGroup(Guid GroupId, Guid SellerId, string MethodCode,
    IReadOnlyList<Guid> PaidLineIds, CampaignRewardShippingCharge? Charge,
    Guid? FulfillmentOwnerId = null, string? FulfillmentOwnerKind = null);

/// <summary>A complete owner-projected selection for this authorized cart/currency.
/// Every matched paid line must appear in exactly one group or in the explicit owner
/// non-shippable list. Complete alone is not proof of zero shipping.
/// A null or incomplete selection never means free shipping.</summary>
public sealed record CampaignRewardShippingSelection(Guid CartId, int CartVersion, long SelectionRevision,
    string Currency, bool Complete, IReadOnlyList<CampaignRewardShippingGroup> Groups,
    IReadOnlyList<Guid>? NonShippablePaidLineIds = null);

/// <summary>Proposed discount attributed to one verified charge.</summary>
public sealed record CampaignRewardShippingAllocation(CampaignRewardShippingCharge Charge,
    IReadOnlyList<Guid> PaidLineIds, long DiscountMinor);

/// <summary>Bounded shipping basis, discount and group allocations.</summary>
public sealed record CampaignRewardShippingCalculation(long EligibleChargeMinor, long DiscountMinor,
    long? BenefitCapMinor, long? CampaignOrderCapMinor,
    IReadOnlyList<CampaignRewardShippingAllocation> Groups);

/// <summary>Independent shipping result bound to the exact scope.</summary>
public sealed record CampaignRewardShippingProposal(CampaignRewardScopeStamp Scope, Guid BenefitId,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardShippingCalculation? Calculation,
    IReadOnlyList<string> ExecutionGates);

/// <summary>One final direct merchandise allocation for an eligible paid line, even
/// if its actual discount is zero. Shipping, gifts, tax, points and credit cannot enter this map.</summary>
public sealed record CampaignRewardSelectedNetLine(Guid LineId, Guid PriceId, long BaseMinor, long DirectDiscountMinor);

/// <summary>Future S14 server-only handoff after selection. No client-supplied amount,
/// candidate gross total, or independent proposed discount is a selected-plan proof.
/// RemainingCampaignOrderCapMinor is the selected plan's allowance for this benefit
/// after other campaign monetary awards. For credit, null is permitted only for an unlimited order cap.
/// Loyalty is a separate integer dimension and never consumes this monetary allowance.</summary>
public sealed record CampaignRewardSelectedNetBasis(CampaignRewardScopeStamp Scope, Guid BenefitId,
    Guid SelectedPlanId, string SelectedPlanFingerprint, IReadOnlyList<CampaignRewardSelectedNetLine> Lines,
    long? RemainingCampaignOrderCapMinor);

/// <summary>Verified paid-line base, direct discount and net amount.</summary>
public sealed record CampaignRewardNetMerchandiseLine(Guid LineId, Guid SellerId, Guid PriceId,
    long BaseMinor, long DirectDiscountMinor, long NetMinor);

/// <summary>Selected-plan aggregate and line-level net provenance.</summary>
public sealed record CampaignRewardNetMerchandise(Guid SelectedPlanId, string SelectedPlanFingerprint,
    long BaseMinor, long DirectDiscountMinor, long NetMinor, IReadOnlyList<CampaignRewardNetMerchandiseLine> Lines);

/// <summary>Deferred face value only. Expiry is a duration from eventual release, never
/// a computed order-date expiry. No current payable, posting or wallet operation.</summary>
public sealed record CampaignRewardCreditCalculation(CampaignRewardNetMerchandise Merchandise,
    long DeferredCreditMinor, long? BenefitCapMinor, long? CampaignOrderCapMinor,
    long? RemainingCampaignOrderCapMinor, string ExpiryKind, int? ExpiryDays);

/// <summary>Independent deferred credit and selected net evidence when proved.</summary>
public sealed record CampaignRewardCreditProposal(CampaignRewardScopeStamp Scope, Guid BenefitId,
    CampaignRewardDeferredStatus Status, string Reason, CampaignRewardCreditCalculation? Calculation,
    IReadOnlyList<string> ExecutionGates);
