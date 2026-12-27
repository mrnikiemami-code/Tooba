namespace Tooba.Order.Contracts.Shipping;

/// <summary>نسخه دقیق سبدی که مصرف‌کننده قبلاً توسط مالک Cart احراز کرده است.</summary>
public readonly record struct PromotionShippingSelectionKey(Guid CartId, int CartVersion);

/// <summary>فقط هویت گروه و خطوط؛ هیچ نشانی، اطلاعات شخصی یا مبلغی منتقل نمی‌شود.</summary>
public sealed record PromotionShippingSelectionGroup(Guid GroupId, Guid SellerId, string Currency,
    string MethodCode, IReadOnlyList<Guid> LineIds);

/// <summary>انتخاب ثبت‌شده مالک Order، نه گزینه قابل انتخاب یا projection قدیمی تک‌گروهی.</summary>
public sealed record PromotionShippingSelection(PromotionShippingSelectionKey Key, long SelectionRevision,
    IReadOnlyList<PromotionShippingSelectionGroup> Groups);

/// <summary>درز داخلی فقط‌خواندنی؛ پیش‌شرط فراخوانی، احراز دسترسی به نسخه سبد در Cart است.</summary>
public interface IPromotionShippingSelectionReader
{
    /// <summary>Reads the persisted selection revision and groups for the authorized cart versions.</summary>
    Task<IReadOnlyList<PromotionShippingSelection>> ReadAsync(
        IReadOnlyList<PromotionShippingSelectionKey> keys, CancellationToken token);
    /// <summary>Reads only the persisted selection revision for one authorized cart version.</summary>
    Task<long?> ReadRevisionAsync(PromotionShippingSelectionKey key, CancellationToken token);
}
