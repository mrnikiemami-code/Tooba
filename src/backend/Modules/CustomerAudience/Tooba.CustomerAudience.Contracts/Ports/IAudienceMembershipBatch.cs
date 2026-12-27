using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Contracts.Ports;

/// <summary>کلید یک مرجع در محدوده تجاری آن.</summary>
public sealed record AudienceProbe(AudienceScope Scope, AudienceReferenceKind Kind, Guid ReferenceId);

/// <summary>خواندن عضویت جاری یک مشتری بدون افشای جمعیت گروه‌ها.</summary>
public interface IAudienceMembershipBatch
{
    /// <summary>مرجع نامعتبر یا ناشناخته با null و عدم عضویت قطعی با false مشخص می‌شود.</summary>
    Task<IReadOnlyDictionary<AudienceProbe, bool?>> ProbeBatchAsync(
        IReadOnlyCollection<AudienceProbe> probes, Guid customerUserId, CancellationToken token);
}
