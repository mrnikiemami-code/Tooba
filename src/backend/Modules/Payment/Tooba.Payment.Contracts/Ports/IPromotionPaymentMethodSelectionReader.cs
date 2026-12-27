namespace Tooba.Payment.Contracts.Ports;

/// <summary>اعتبارسنجی شناسه انتخاب صریح؛ فعال بودن مرجع به تنهایی کافی نیست. انتخاب یا پرداخت ایجاد نمی‌کند.</summary>
public interface IPromotionPaymentMethodSelectionReader
{
    Task<IReadOnlyList<Guid>> ResolveSelectableAsync(IReadOnlyList<Guid> methodIds, CancellationToken token);
}
