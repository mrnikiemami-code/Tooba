using Tooba.BuildingBlocks.Results;

namespace Tooba.Promotion.Contracts.Checkout.V2;

/// <summary>Read-only economic proposal for the actual cart. Unlike the diagnostic assessment,
/// a Quoted result has a complete server-calculated, tax-exclusive promotion projection.
/// No result constitutes an Order acceptance, claim, reserve, or authorization to charge.</summary>
public interface IPromotionQuoteV2
{
    /// <summary>Reuse the existing identity-only input; actor and commerce scope come from the server.
    /// Coupon admission is a separate command. This port must never write or issue a coupon.</summary>
    Task<Result<PromotionQuoteOutcome>> QuoteCartAsync(CheckoutAssessmentRequest request, CancellationToken token);
}

/// <summary>Only a complete positive or negative evaluation carries a quote identity.</summary>
public enum PromotionQuoteStatus
{
    /// <summary>داده‌های لازم برای محاسبه کامل یا معتبر نیستند.</summary>
    IncompleteFacts = 0,
    /// <summary>نسخه یا انتخاب مؤثر سبد نیاز به قیمت‌گذاری مجدد دارد.</summary>
    RepriceRequired,
    /// <summary>محدودیت ارزیابی اجازهٔ نتیجهٔ کامل را نمی‌دهد.</summary>
    ResourceLimit,
    /// <summary>ارزیابی کامل انجام شد و هیچ مزیتی احراز نشد.</summary>
    NoEligible,
    /// <summary>سیاست معتبر و جاری برای محاسبه در دسترس نیست.</summary>
    PolicyBlocked,
    /// <summary>انتخاب مشتری برای تکمیل ارزیابی لازم است.</summary>
    ChoiceRequired,
    /// <summary>پیشنهاد قیمت کامل و قابل بازبینی تولید شد.</summary>
    Quoted
}

/// <summary>Stable, non-sensitive projection reason. Owner diagnostics and approval material stay internal.</summary>
public enum PromotionQuoteReason
{
    /// <summary>شواهد معتبر برای داده‌های مؤثر کافی نیست.</summary>
    UnprovedFacts = 0,
    /// <summary>سبد یا یکی از انتخاب‌های مؤثر تغییر کرده است.</summary>
    StaleCartOrSelection,
    /// <summary>ظرفیت مجاز پردازش ارزیابی پایان یافته است.</summary>
    ResourceExhausted,
    /// <summary>مزیتی برای سبد احراز نشده است.</summary>
    NoGrant,
    /// <summary>سیاست معتبر در دسترس نیست.</summary>
    PolicyUnavailable,
    /// <summary>مشتری باید گزینهٔ هدیه را انتخاب کند.</summary>
    GiftChoiceRequired,
    /// <summary>پیشنهاد قیمت آمادهٔ بازبینی است.</summary>
    ProposalPrepared
}

/// <summary>Pre-acceptance identity in one currency partition, with a server-verified validity window.
/// ProposalId and MaterialFingerprint must use a distinct canonical purpose/version and bind the
/// full authorized scope, subject, cart, selections, policy, facts, candidates (including non-winners)
/// and actual allocation material. They are NOT the S14 accepted PlanId/PlanFingerprint: those
/// additionally require the real Order checkout/intent identifiers and verified owner acceptance.
/// Neither hash, nor this DTO, is an authorization or a signature.</summary>
public sealed record PromotionQuoteIdentity(Guid CartId, int CartVersion, string Currency, int CurrencyScale,
    long PolicyVersion, string PolicyFingerprint, long Generation, string ProposalId, string MaterialFingerprint,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, long? ShippingSelectionRevision, Guid? PaymentMethodId);

/// <summary>One actual benefit application on a paid line, in the canonical application order.
/// Quantities use the line's owner precision; only the discount enters the current payable.</summary>
public sealed record PromotionQuoteLineAward(Guid BenefitId, long MatchedQuantityScaled,
    long ConsumedQuantityScaled, long PreBenefitMinor, long DiscountMinor, long RemainingMinor);

/// <summary>Every paid line in the verified partition, including unmatched lines.
/// All amounts are nonnegative tax-exclusive minor units. Order must reconcile with its owner price.</summary>
public sealed record PromotionQuoteLine(Guid LineId, Guid SellerId, Guid PriceId, decimal Quantity,
    int QuantityPrecision, long OriginalMinor, long RemainingMinor, IReadOnlyList<PromotionQuoteLineAward> Awards);

/// <summary>One shipping benefit application with exact group attribution.</summary>
public sealed record PromotionQuoteShippingAward(Guid BenefitId, long DiscountMinor);

/// <summary>Actual selected shipping group and its tax-exclusive customer charge, not carrier cost.
/// Group membership and selection revision must match the Order-owned capture.</summary>
public sealed record PromotionQuoteShippingGroup(Guid GroupId, Guid SellerId, long SelectionRevision,
    IReadOnlyList<Guid> PaidLineIds, long OriginalMinor, long RemainingMinor,
    IReadOnlyList<PromotionQuoteShippingAward> Awards);

/// <summary>Actual proposed gift identity and quantity; no reserved stock or supplier funding disclosure.
/// The effective commitment, reference offer and exact bundle revision must come from the owner.</summary>
public sealed record PromotionQuoteGift(CheckoutGiftSelection Selection, Guid ReferenceOfferId,
    Guid? BundleId, long? BundleRevision, decimal Quantity, int QuantityPrecision)
{
    /// <summary>Gift is not a paid qualifying line.</summary>
    public long CustomerChargeMinor => 0;
}

/// <summary>Deferred awards are never a current-payable reduction. Wallet issuance and points
/// posting remain separate owner operations. A missing award is not an unknown amount.</summary>
public sealed record PromotionQuoteDeferredAward(Guid BenefitId, long? CreditMinor, long? LoyaltyPoints);

/// <summary>Exactly one selected campaign/revision, with all its reconciled benefit allocations.
/// Lists must be frozen by the producing use case; Order receives only customer-relevant economics.
/// Actual funding, capacity and approval evidence are bound in the canonical digest and remain with
/// Promotion/authorized owners. Tax, final payable and acceptance are owned exclusively by Order.</summary>
public sealed record PromotionQuoteProposal(PromotionQuoteIdentity Identity, Guid CampaignId, Guid RevisionId,
    long CommercialRevision, string TermsFingerprint, IReadOnlyList<PromotionQuoteLine> Lines,
    IReadOnlyList<PromotionQuoteShippingGroup> ShippingGroups, IReadOnlyList<Guid> NonShippablePaidLineIds,
    IReadOnlyList<PromotionQuoteGift> Gifts, IReadOnlyList<PromotionQuoteDeferredAward> DeferredAwards,
    long MerchandiseOriginalMinor, long MerchandiseNetMinor, long ShippingOriginalMinor, long ShippingNetMinor);

/// <summary>Discriminated in-process result; incomplete, stale and blocked results cannot carry money.
/// The producer must verify the complete fact/candidate set and all economic proposal gates before
/// constructing NoEligible/Quoted. The factories enforce shape, not authenticity or financial policy.</summary>
public sealed class PromotionQuoteOutcome
{
    private PromotionQuoteOutcome(PromotionQuoteStatus status, PromotionQuoteReason reason,
        PromotionQuoteIdentity? identity = null, PromotionQuoteProposal? proposal = null,
        IReadOnlyList<CheckoutGiftChoiceRequirement>? giftChoices = null)
    {
        Status = status;
        Reason = reason;
        Identity = identity;
        Proposal = proposal;
        GiftChoices = giftChoices;
    }

    /// <summary>وضعیت نهایی ارزیابی.</summary>
    public PromotionQuoteStatus Status { get; }
    /// <summary>علت نتیجه برای مصرف‌کنندهٔ قرارداد.</summary>
    public PromotionQuoteReason Reason { get; }
    /// <summary>Only present for the complete NoEligible or Quoted outcome.</summary>
    public PromotionQuoteIdentity? Identity { get; }
    /// <summary>Only present for Quoted. Not a payable total or an accepted intent.</summary>
    public PromotionQuoteProposal? Proposal { get; }
    /// <summary>Only present for ChoiceRequired, without monetary amounts.</summary>
    public IReadOnlyList<CheckoutGiftChoiceRequirement>? GiftChoices { get; }

    /// <summary>نتیجهٔ بدون مبلغ برای داده‌های ناکافی.</summary>
    public static PromotionQuoteOutcome Incomplete() =>
        new(PromotionQuoteStatus.IncompleteFacts, PromotionQuoteReason.UnprovedFacts);
    /// <summary>نتیجهٔ بدون مبلغ برای سبد یا انتخاب منقضی.</summary>
    public static PromotionQuoteOutcome Reprice() =>
        new(PromotionQuoteStatus.RepriceRequired, PromotionQuoteReason.StaleCartOrSelection);
    /// <summary>نتیجهٔ بدون مبلغ هنگام رسیدن به حد پردازش.</summary>
    public static PromotionQuoteOutcome Limited() =>
        new(PromotionQuoteStatus.ResourceLimit, PromotionQuoteReason.ResourceExhausted);
    /// <summary>نتیجهٔ بدون مبلغ هنگام نبود سیاست معتبر.</summary>
    public static PromotionQuoteOutcome Blocked() =>
        new(PromotionQuoteStatus.PolicyBlocked, PromotionQuoteReason.PolicyUnavailable);

    /// <summary>نتیجهٔ کامل بدون مزیت با هویت معتبر پیشنهاد.</summary>
    public static PromotionQuoteOutcome NoEligible(PromotionQuoteIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return new(PromotionQuoteStatus.NoEligible, PromotionQuoteReason.NoGrant, identity);
    }

    /// <summary>گزینه‌های معتبر مشتری برای ادامهٔ ارزیابی.</summary>
    public static PromotionQuoteOutcome ChoiceRequired(IReadOnlyList<CheckoutGiftChoiceRequirement> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var frozen = Array.AsReadOnly(choices.Select(choice => choice with
        {
            Options = Array.AsReadOnly(choice.Options.ToArray())
        }).ToArray());
        if (frozen.Count == 0 || frozen.Any(choice => choice.Options.Count == 0))
            throw new ArgumentException("A choice outcome requires options.", nameof(choices));
        return new(PromotionQuoteStatus.ChoiceRequired, PromotionQuoteReason.GiftChoiceRequired, giftChoices: frozen);
    }

    /// <summary>نتیجهٔ کامل با پیشنهاد قیمت محاسبه‌شده.</summary>
    public static PromotionQuoteOutcome Quoted(PromotionQuoteProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(proposal.Identity);
        return new(PromotionQuoteStatus.Quoted, PromotionQuoteReason.ProposalPrepared, proposal.Identity, proposal);
    }
}
