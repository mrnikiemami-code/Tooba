using Tooba.CustomerAudience.Contracts.Dtos;

namespace Tooba.CustomerAudience.Application.Ports;

/// <summary>نوشتن محدود و اتمیک؛ عامل و محدوده فقط از مرز مجاز سرور.</summary>
public interface IAudienceAssignmentStore
{
    /// <summary>تغییر حداکثر ۲۰۰ مشتری با کنترل نسخه و پذیرش جمعیت.</summary>
    Task<AudienceAssignmentReceipt> ApplyAsync(AudienceScope scope, Guid actor, AudienceAssignmentAction action,
        Guid? referenceId, IReadOnlyList<AudienceCustomerRevision> customers, CancellationToken token);
}
