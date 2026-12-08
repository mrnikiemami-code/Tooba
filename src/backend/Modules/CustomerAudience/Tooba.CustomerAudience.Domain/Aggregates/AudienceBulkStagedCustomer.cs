using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Domain.Aggregates;

/// <summary>ردیف موقت انتخاب؛ مالکیت از عملیات والد به ارث می‌رسد، نه از ورودی مرورگر.</summary>
public sealed class AudienceBulkStagedCustomer
{
    private AudienceBulkStagedCustomer() { }

    /// <summary>شناسه عملیات والد.</summary>
    public Guid OperationId { get; private set; }
    /// <summary>شناسه مشتری در Order.</summary>
    public Guid CustomerUserId { get; private set; }
    /// <summary>نسخه دقیق پیش از تغییر.</summary>
    public long ExpectedRevision { get; private set; }

    /// <summary>ساخت ردیف فقط برای جمعیت آماده‌سازی شده سمت سرور.</summary>
    public static AudienceBulkStagedCustomer Create(Guid operationId, Guid customerUserId, long expectedRevision)
    {
        if (operationId == Guid.Empty || customerUserId == Guid.Empty || expectedRevision < 0 || expectedRevision == long.MaxValue)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
        return new() { OperationId = operationId, CustomerUserId = customerUserId, ExpectedRevision = expectedRevision };
    }
}
