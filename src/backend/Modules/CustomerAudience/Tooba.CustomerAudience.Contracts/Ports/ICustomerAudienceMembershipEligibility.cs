using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Contracts.Ports;

/// <summary>
/// بررسی محدود صلاحیت مصرف‌کننده Promotion؛ حداکثر یک شناسه مشتری در هر فراخوانی.
/// نتیجه هرگز جمعیت، شناسه یا حتی تعداد اعضای مرجع را افشا نمی‌کند؛ حالت سمت مالک داده مرجع اعمال می‌شود.
/// </summary>
public interface ICustomerAudienceMembershipEligibility
{
    /// <summary>
    /// آیا مشتری دقیقاً یک عضو جاری سطح یا گروه مشخص در محدوده دقیق است.
    /// مرجع ناشناخته، محدوده ناهمخوان، بازنشسته یا خارج از محدوده داخلی حالت عدم عضویت است.
    /// </summary>
    async Task<bool> IsMemberAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId, Guid customerUserId,
        CancellationToken token) => await ProbeAsync(scope, kind, referenceId, customerUserId, token) == true;

    /// <summary>Null means the owner cannot establish an active reference in this scope; false means
    /// a valid active reference with no current membership. Never negate an unknown reference.</summary>
    Task<bool?> ProbeAsync(AudienceScope scope, AudienceReferenceKind kind, Guid referenceId, Guid customerUserId,
        CancellationToken token);
}
