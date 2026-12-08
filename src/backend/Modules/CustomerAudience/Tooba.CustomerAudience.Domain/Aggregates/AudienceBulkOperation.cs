using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Domain.Aggregates;

/// <summary>حالت پایدار عملیات؛ پایان‌ها قابل بازگشایی نیستند.</summary>
public enum AudienceBulkOperationStatus
{
    /// <summary>آماده تأیید.</summary>
    Prepared = 1,
    /// <summary>ثبت نهایی همراه رسید.</summary>
    Committed = 2,
    /// <summary>لغوشده.</summary>
    Cancelled = 3,
    /// <summary>منقضی‌شده.</summary>
    Expired = 4
}

/// <summary>هویت تغییرناپذیر درخواست؛ هش‌ها از پیش‌نمایش مالک و نه مجوز مستقل می‌آیند.</summary>
public sealed record AudienceBulkIdentity(Guid OperationId, AudienceScope Scope, Guid Actor,
    AudienceAssignmentAction Action, Guid? ReferenceId, long? TargetRevision,
    string QueryFingerprint, string SelectionFingerprint, int MatchedCount);

/// <summary>رسید فشرده؛ بدون مجموعه شناسه مشتریان.</summary>
public sealed record AudienceBulkReceipt(Guid OperationId, int MatchedCount, int ChangedCount,
    string SelectionFingerprint, DateTimeOffset CommittedAt);

/// <summary>چرخه دامنه عملیات حجیم. ذخیره، مجوز و تراکنش بر عهده مالک زیرساخت است.</summary>
public sealed class AudienceBulkOperation
{
    private AudienceBulkOperation() { }

    /// <summary>شناسه و محتوای ثابت عملیات.</summary>
    public AudienceBulkIdentity Identity => new(OperationId,
        new AudienceScope(TenantKey.Length == 0 ? null : TenantKey, Market, SellerKey == Guid.Empty ? null : SellerKey),
        Actor, Action, ReferenceId, TargetRevision, QueryFingerprint, SelectionFingerprint, MatchedCount);

    /// <summary>جزء ثابت هویت عملیات: OperationId.</summary>
    public Guid OperationId { get; private set; }
    /// <summary>جزء ثابت هویت عملیات: TenantKey.</summary>
    public string TenantKey { get; private set; } = "";
    /// <summary>جزء ثابت هویت عملیات: Market.</summary>
    public string Market { get; private set; } = "";
    /// <summary>جزء ثابت هویت عملیات: SellerKey.</summary>
    public Guid SellerKey { get; private set; }
    /// <summary>جزء ثابت هویت عملیات: Actor.</summary>
    public Guid Actor { get; private set; }
    /// <summary>جزء ثابت هویت عملیات: Action.</summary>
    public AudienceAssignmentAction Action { get; private set; }
    /// <summary>جزء ثابت هویت عملیات: ReferenceId.</summary>
    public Guid? ReferenceId { get; private set; }
    /// <summary>جزء ثابت هویت عملیات: TargetRevision.</summary>
    public long? TargetRevision { get; private set; }
    /// <summary>جزء ثابت هویت عملیات: QueryFingerprint.</summary>
    public string QueryFingerprint { get; private set; } = "";
    /// <summary>جزء ثابت هویت عملیات: SelectionFingerprint.</summary>
    public string SelectionFingerprint { get; private set; } = "";
    /// <summary>جزء ثابت هویت عملیات: MatchedCount.</summary>
    public int MatchedCount { get; private set; }
    /// <summary>حالت جاری.</summary>
    public AudienceBulkOperationStatus Status { get; private set; }
    /// <summary>نسخه برای کنترل همزمانی در ذخیره‌سازی.</summary>
    public long Revision { get; private set; }
    /// <summary>زمان آماده‌سازی UTC.</summary>
    public DateTimeOffset PreparedAt { get; private set; }
    /// <summary>آخرین زمان مجاز تأیید، غیرشامل.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }
    /// <summary>زمان پایان، مستقل از پاک‌سازی ردیف‌های انتخاب.</summary>
    public DateTimeOffset? FinishedAt { get; private set; }
    /// <summary>شمارش تغییر واقعی، فقط برای عملیات موفق.</summary>
    public int? ChangedCount { get; private set; }

    /// <summary>آماده‌سازی پس از ثبت انتخاب دقیق؛ زمان انقضا از سیاست سرور.</summary>
    public static AudienceBulkOperation Prepare(AudienceBulkIdentity identity, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        Validate(identity);
        // Persisted and returned operation timestamps use the same UTC microsecond precision.
        // Never extend a deadline by rounding up; reject a window that collapses at this precision.
        now = CanonicalTimestamp(now);
        expiresAt = CanonicalTimestamp(expiresAt);
        if (expiresAt <= now) Invalid();
        return new() { OperationId = identity.OperationId, TenantKey = identity.Scope.TenantId ?? "",
            Market = identity.Scope.Market, SellerKey = identity.Scope.SellerPartyId ?? Guid.Empty,
            Actor = identity.Actor, Action = identity.Action, ReferenceId = identity.ReferenceId,
            TargetRevision = identity.TargetRevision, QueryFingerprint = identity.QueryFingerprint,
            SelectionFingerprint = identity.SelectionFingerprint, MatchedCount = identity.MatchedCount,
            Status = AudienceBulkOperationStatus.Prepared, Revision = 1,
            PreparedAt = now.ToUniversalTime(), ExpiresAt = expiresAt.ToUniversalTime() };
    }

    /// <summary>تکرار همان شناسه فقط با محتوای دقیق مجاز است؛ محدوده بیگانه افشا نمی‌شود.</summary>
    public void RequireIdentity(AudienceBulkIdentity identity)
    {
        Validate(identity);
        if (Identity.Scope != identity.Scope || Identity.Actor != identity.Actor)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Missing);
        if (Identity != identity) Conflict();
    }

    /// <summary>کنترل وضعیت، نسخه و مهلت پیش از شروع هرگونه تغییر عضویت.</summary>
    public void RequirePrepared(long expectedRevision, DateTimeOffset now)
    {
        if (Status != AudienceBulkOperationStatus.Prepared || Revision != expectedRevision
            || now < PreparedAt || now >= ExpiresAt) Conflict();
    }

    /// <summary>فقط پس از تطبیق جمعیت و نسخه‌ها و در همان تراکنش تغییر عضویت فراخوانی شود.</summary>
    public AudienceBulkReceipt Commit(long expectedRevision, int changedCount, DateTimeOffset now)
    {
        RequirePrepared(expectedRevision, now);
        if (changedCount < 0 || changedCount > Identity.MatchedCount) Invalid();
        ChangedCount = changedCount;
        Finish(AudienceBulkOperationStatus.Committed, now);
        return ReadReceipt();
    }

    /// <summary>لغو فقط پیش از تأیید و انقضا.</summary>
    public void Cancel(long expectedRevision, DateTimeOffset now)
    {
        RequirePrepared(expectedRevision, now);
        Finish(AudienceBulkOperationStatus.Cancelled, now);
    }

    /// <summary>لغو یا بازخوانی لغو قبلی؛ فقط با نسخه اولیه و پس از تطبیق هویت و مجوز.</summary>
    public bool CancelOrReplay(long expectedRevision, DateTimeOffset now)
    {
        if (Status == AudienceBulkOperationStatus.Cancelled)
        {
            if (expectedRevision != Revision - 1) Conflict();
            return false;
        }
        Cancel(expectedRevision, now);
        return true;
    }

    /// <summary>انقضا فقط پس از سررسید و با نسخه جاری؛ رسید موفق هرگز حذف نمی‌شود.</summary>
    public void Expire(long expectedRevision, DateTimeOffset now)
    {
        if (Status != AudienceBulkOperationStatus.Prepared || Revision != expectedRevision || now < ExpiresAt) Conflict();
        Finish(AudienceBulkOperationStatus.Expired, now);
    }

    /// <summary>بازخوانی رسید موفق بدون اجرای دوباره تغییرات؛ پس از کنترل هویت و مجوز.</summary>
    public AudienceBulkReceipt ReadReceipt()
    {
        if (Status != AudienceBulkOperationStatus.Committed || ChangedCount is null || FinishedAt is null) Conflict();
        return new(Identity.OperationId, Identity.MatchedCount, ChangedCount!.Value,
            Identity.SelectionFingerprint, FinishedAt!.Value);
    }

    private void Finish(AudienceBulkOperationStatus status, DateTimeOffset now)
    {
        Status = status;
        // RequirePrepared/Expire validate the original clock before this normalization.
        FinishedAt = CanonicalTimestamp(now);
        Revision++;
    }

    // PostgreSQL timestamptz stores microseconds; .NET ticks are 100 ns.
    private static DateTimeOffset CanonicalTimestamp(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        const long ticksPerMicrosecond = 10;
        return new DateTimeOffset(utc.Ticks - utc.Ticks % ticksPerMicrosecond, TimeSpan.Zero);
    }

    private static void Validate(AudienceBulkIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var kind = identity.Action switch
        {
            AudienceAssignmentAction.SetLevel or AudienceAssignmentAction.ClearLevel => AudienceReferenceKind.MembershipLevel,
            AudienceAssignmentAction.AddGroup or AudienceAssignmentAction.RemoveGroup => AudienceReferenceKind.CustomerGroup,
            _ => throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid)
        };
        AudienceMaster.RequireScope(identity.Scope, kind);
        var clear = identity.Action == AudienceAssignmentAction.ClearLevel;
        if (identity.OperationId == Guid.Empty || identity.Actor == Guid.Empty || identity.MatchedCount <= 0
            || (clear ? identity.ReferenceId.HasValue || identity.TargetRevision.HasValue
                : identity.ReferenceId is null || identity.ReferenceId == Guid.Empty || identity.TargetRevision is null or <= 0)
            || string.IsNullOrWhiteSpace(identity.QueryFingerprint) || identity.QueryFingerprint.Length > 128
            || identity.SelectionFingerprint is not { Length: 64 }
            || identity.SelectionFingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'A' and <= 'F'))) Invalid();
    }

    private static void Invalid() => throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
    private static void Conflict() => throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
}
