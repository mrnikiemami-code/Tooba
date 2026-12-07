using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Domain.Aggregates;

/// <summary>نسخه مشترک تمام انتساب‌های یک مشتری در محدوده؛ مانع تغییر همزمان متناقض.</summary>
public sealed class AudienceCustomerState
{
    private AudienceCustomerState() { }

    /// <summary>کلید tenant.</summary>
    public string TenantKey { get; private set; } = "";
    /// <summary>بازار دقیق.</summary>
    public string Market { get; private set; } = "";
    /// <summary>مالک پلتفرم یا فروشنده.</summary>
    public Guid SellerKey { get; private set; }
    /// <summary>شناسه مشتری در مالک اصلی.</summary>
    public Guid CustomerUserId { get; private set; }
    /// <summary>نسخه خوش‌بینانه تمام انتساب‌ها.</summary>
    public long Revision { get; private set; }

    /// <summary>ساخت وضعیت اولیه بدون انتساب.</summary>
    public static AudienceCustomerState Create(AudienceScope scope, Guid customerUserId)
    {
        AudienceMaster.RequireScope(scope, AudienceReferenceKind.MembershipLevel);
        if (customerUserId == Guid.Empty) throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
        return new() { TenantKey = scope.TenantId ?? "", Market = scope.Market,
            SellerKey = scope.SellerPartyId ?? Guid.Empty, CustomerUserId = customerUserId };
    }

    /// <summary>کنترل نسخه حتی برای درخواست بدون تغییر.</summary>
    public void RequireRevision(long expected)
    {
        if (expected != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
    }

    /// <summary>ثبت یک تغییر منطقی در طبقه‌بندی مشتری.</summary>
    public void Advance(long expected)
    {
        RequireRevision(expected);
        Revision++;
    }
}
