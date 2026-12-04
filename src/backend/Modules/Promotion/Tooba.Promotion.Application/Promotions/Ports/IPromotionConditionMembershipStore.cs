namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>
/// مرز داخلی ذخیره‌سازی عضویت مستقیم؛ scope باید از Use Case مجاز به‌دست آید.
/// این قرارداد به تنهایی مجوز HTTP یا اعتبارسنجی مرجع خارجی نیست.
/// </summary>
public interface IPromotionConditionMembershipStore
{
    Task<PromotionMembershipTarget> InspectAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId, CancellationToken token);
    Task<PromotionMembershipPage> ReadPageAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
        int page, int pageSize, CancellationToken token);
    Task<PromotionMembershipPage> ProbeAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
        IReadOnlyCollection<Guid> ids, CancellationToken token);
    Task<PromotionMembershipReceipt> ApplyAdmittedDeltaAsync(PromotionMembershipScope scope, Guid versionId, Guid nodeId,
        string expectedFact, Guid? expectedOwnerSellerId, long expectedRevision, IReadOnlyCollection<Guid> add, IReadOnlyCollection<Guid> remove,
        CancellationToken token);
}

/// <summary>شناسه‌های یک صفحه یا نتیجهٔ آزمون عضویت؛ برچسب در ماژول مالک بازیابی می‌شود.</summary>
public sealed record PromotionMembershipPage(IReadOnlyList<Guid> ReferenceIds, int TotalCount, long Revision);

/// <summary>رسید تغییرات واقعی، همراه نسخهٔ جدید و تعداد کل.</summary>
public sealed record PromotionMembershipReceipt(int Added, int Removed, int TotalCount, long Revision);

/** Marker: null seller is permitted only for an already authorized admin caller. */
public sealed record PromotionMembershipScope(Guid PromotionId, Guid? SellerPartyId);

/// <summary>Actual persisted promotion owner, independent of caller scope (null means platform-owned).</summary>
public sealed record PromotionMembershipTarget(string Fact, int TotalCount, long Revision, Guid? OwnerSellerId);
