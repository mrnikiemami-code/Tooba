using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Domain.Aggregates;

/// <summary>بازه انتساب غیرقابل حذف مشتری به سطح یا گروه؛ پایان فقط یک بار ثبت می‌شود.</summary>
public sealed class AudienceAssignmentPeriod
{
    private AudienceAssignmentPeriod() { }

    /// <summary>شناسه دوره.</summary>
    public Guid Id { get; private set; }
    /// <summary>tenant مالک.</summary>
    public string TenantKey { get; private set; } = "";
    /// <summary>بازار.</summary>
    public string Market { get; private set; } = "";
    /// <summary>مالک تجاری.</summary>
    public Guid SellerKey { get; private set; }
    /// <summary>شناسه مشتری بدون اطلاعات شخصی.</summary>
    public Guid CustomerUserId { get; private set; }
    /// <summary>شناسه مرجع داخلی.</summary>
    public Guid ReferenceId { get; private set; }
    /// <summary>نوع مرجع ثابت.</summary>
    public AudienceReferenceKind Kind { get; private set; }
    /// <summary>آغاز بازه UTC.</summary>
    public DateTimeOffset From { get; private set; }
    /// <summary>پایان بازه UTC؛ تهی یعنی جاری.</summary>
    public DateTimeOffset? To { get; private set; }
    /// <summary>عامل ثبت از مرز مجوز.</summary>
    public Guid AssignedBy { get; private set; }
    /// <summary>عامل پایان از مرز مجوز.</summary>
    public Guid? EndedBy { get; private set; }

    /// <summary>شروع انتساب به مرجع فعال هم‌محدوده.</summary>
    public static AudienceAssignmentPeriod Start(Guid id, AudienceCustomerState customer, AudienceMaster master,
        Guid actor, DateTimeOffset now)
    {
        if (id == Guid.Empty || actor == Guid.Empty || customer is null || master is null)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
        if (master!.TenantKey != customer!.TenantKey || master.Market != customer.Market || master.SellerKey != customer.SellerKey)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
        if (!master.IsActive) throw new ContractOperationException(CustomerAudienceErrorCodes.Retired);
        return new() { Id = id, TenantKey = customer.TenantKey, Market = customer.Market, SellerKey = customer.SellerKey,
            CustomerUserId = customer.CustomerUserId, ReferenceId = master.Id, Kind = master.Kind,
            From = now.ToUniversalTime(), AssignedBy = actor };
    }

    /// <summary>پایان بازه، بدون بازنویسی آغاز یا مرجع.</summary>
    public void End(Guid actor, DateTimeOffset now)
    {
        if (actor == Guid.Empty || now < From)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
        if (To.HasValue) throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
        To = now.ToUniversalTime();
        EndedBy = actor;
    }

    /// <summary>کپی مستقل تاریخچه.</summary>
    public AudienceAssignment ToDto() => new(Id, ReferenceId, Kind, From, To, AssignedBy, EndedBy);
}
