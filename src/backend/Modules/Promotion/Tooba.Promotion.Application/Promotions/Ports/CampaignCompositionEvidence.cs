namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>سرآیند دقیق و تثبیت‌شده S11؛ این زمان انتشار، مجوز publication اقتصادی S14 نیست.</summary>
public sealed record CampaignCompositionRevisionHeader(Guid RevisionId, Guid CampaignId, long RevisionNumber,
    string TermsFingerprint, string Currency, Guid? SellerPartyId, string? Market, bool CombinableWithCampaigns,
    bool AllowSellerGiftReplacement, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo,
    DateTimeOffset? ConfirmedAt, DateTimeOffset? PublishedAt, DateTimeOffset? ActivatedAt,
    DateTimeOffset? ParticipationDeadline);

/// <summary>رضایت واقعی نقش فروش برای همان نسخه، با شناسه و زمان پاسخ نامه مالک.</summary>
public sealed record CampaignCompositionSellingConsent(Guid RevisionId, Guid RequestId, Guid SellerPartyId,
    string Roles, DateTimeOffset RespondedAt, DateTimeOffset ResponseDeadline);

/// <summary>شاهد خواندنی S11/S12 تحت کنترل نهایی؛ فاقد generation، execution epoch و publication S14.</summary>
public sealed record CampaignCompositionEvidence(bool Complete, bool Marketplace,
    IReadOnlyList<string> Currencies, IReadOnlyList<CampaignCompositionRevisionHeader> Revisions,
    IReadOnlyList<CampaignCompositionSellingConsent> SellingConsents,
    CampaignCompositionSelectionEvidence? Selections = null);

/// <summary>گروه و خطوط مجاز از انتخاب ثبت‌شده Order؛ فاقد آدرس، مبلغ یا ضمانت تحویل.</summary>
public sealed record CampaignCompositionShippingGroup(Guid GroupId, Guid SellerId, string Currency,
    string MethodCode, IReadOnlyList<Guid> LineIds);

/// <summary>اثبات شناسه‌های انتخاب همان سبد؛ قابل انتخاب بودن روش پرداخت، مجوز پرداخت یا quote نیست.</summary>
public sealed record CampaignCompositionSelectionEvidence(Guid CartId, int CartVersion,
    CampaignSelectedPaymentMethod? Payment, long? ShippingSelectionRevision,
    IReadOnlyList<CampaignCompositionShippingGroup> ShippingGroups);
