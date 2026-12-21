namespace Tooba.Party.Domain.Aggregates;

/// <summary>
/// رکورد فقط‌افزودنی تاریخچهٔ قابلیت تجاری؛ تغییر یا حذف در پایگاه‌داده مسدود است.
/// </summary>
public sealed class PartyCapabilityHistory
{
    /// <summary>کلید رکورد تاریخچه.</summary>
    public Guid HistoryId { get; init; }

    /// <summary>Party مالک قابلیت.</summary>
    public Guid PartyId { get; init; }

    /// <summary>ردیف قابلیت مرتبط.</summary>
    public Guid CapabilityId { get; init; }

    /// <summary>کد قابلیت در زمان رویداد.</summary>
    public string CapabilityCode { get; init; } = "";

    /// <summary>کد شریک تجاری در زمان رویداد، در صورت وجود.</summary>
    public string? PartnerCode { get; init; }

    /// <summary>نوع رویداد: granted، reactivated، code_assigned یا revoked.</summary>
    public string Action { get; init; } = "";

    /// <summary>زمان وقوع رویداد.</summary>
    public DateTimeOffset OccurredAt { get; init; }
}
