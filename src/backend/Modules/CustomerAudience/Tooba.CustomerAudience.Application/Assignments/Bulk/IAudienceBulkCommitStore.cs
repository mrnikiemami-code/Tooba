using Tooba.BuildingBlocks.Grid;
using Tooba.CustomerAudience.Domain.Aggregates;

namespace Tooba.CustomerAudience.Application.Assignments.Bulk;

/// <summary>درگاه داخلی تأیید؛ عامل و مالک باید در هر فراخوانی از مرز مجاز سرور احراز شوند.</summary>
public interface IAudienceBulkCommitStore
{
    /// <summary>تطبیق انتخاب و نسخه‌ها، ثبت اتمیک عضویت و رسید، یا بازخوانی همان رسید پایدار.</summary>
    Task<AudienceBulkReceipt> CommitAsync(AudienceBulkIdentity identity, long expectedRevision,
        GridQueryRequest filter, CancellationToken token);
}
