using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>
/// محیط‌های بدون دسترسی به مالک CustomerAudience (پیش‌فرض واحد، تست foundation).
/// هیچ درخت تایپ‌شده‌ای ادعا نمی‌شود؛ فقط پروموشن‌هایی که واقعاً شرط سطح/گروه ندارند این‌جا ارزیابی می‌شوند.
/// </summary>
public sealed class UnconstrainedPromotionTargeting : ICampaignCustomerEligibilityFactory
{
    /// <inheritdoc />
    public Task<ICampaignCustomerEligibilityPolicy?> CreateAsync(IReadOnlyList<PromotionDefinition> candidates,
        string? requestMarket, Guid? requestSeller, CancellationToken token) =>
        Task.FromResult<ICampaignCustomerEligibilityPolicy?>(null);
}
