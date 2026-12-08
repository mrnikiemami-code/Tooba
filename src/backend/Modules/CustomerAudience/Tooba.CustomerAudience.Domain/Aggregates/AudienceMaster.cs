using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;

namespace Tooba.CustomerAudience.Domain.Aggregates;

/// <summary>مرجع مستقل سطح یا گروه با شناسه ثابت، بازنشستگی و نسخه خوش‌بینانه.</summary>
public sealed class AudienceMaster
{
    private readonly List<AudienceMasterLabel> _labels = [];
    private AudienceMaster() { }

    /// <summary>شناسه مرجع.</summary>
    public Guid Id { get; private set; }
    /// <summary>کلید tenant؛ رشته خالی فقط نشان‌دهنده Marketplace است.</summary>
    public string TenantKey { get; private set; } = "";
    /// <summary>بازار دقیق.</summary>
    public string Market { get; private set; } = "";
    /// <summary>کلید مالک؛ Guid.Empty فقط نشان‌دهنده مالک پلتفرم است.</summary>
    public Guid SellerKey { get; private set; }
    /// <summary>نوع ثابت مرجع.</summary>
    public AudienceReferenceKind Kind { get; private set; }
    /// <summary>کد ثابت و مستقل از زبان.</summary>
    public string Code { get; private set; } = "";
    /// <summary>آیا قابل انتخاب جدید است.</summary>
    public bool IsActive { get; private set; }
    /// <summary>نسخه خوش‌بینانه.</summary>
    public long Revision { get; private set; }
    /// <summary>زمان ایجاد.</summary>
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>زمان آخرین تغییر.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>زمان بازنشستگی بدون حذف تاریخچه.</summary>
    public DateTimeOffset? RetiredAt { get; private set; }
    /// <summary>ترجمه‌های ثبت شده.</summary>
    public IReadOnlyCollection<AudienceMasterLabel> Labels => _labels.AsReadOnly();

    /// <summary>اعتبارسنجی محدوده بدون تولید بازار یا مالک پیش‌فرض.</summary>
    public static void RequireScope(AudienceScope scope, AudienceReferenceKind kind)
    {
        if (scope is null || scope.SellerPartyId == Guid.Empty
            || (scope.TenantId is { } tenant && (string.IsNullOrWhiteSpace(tenant) || tenant.Length > 128 || tenant != tenant.Trim()))
            || string.IsNullOrWhiteSpace(scope.Market) || scope.Market.Length > 16 || scope.Market != scope.Market.Trim()
            || kind is not (AudienceReferenceKind.MembershipLevel or AudienceReferenceKind.CustomerGroup)) Invalid();
    }

    /// <summary>ساخت مرجع جدید با ترجمه‌های اعتبارسنجی‌شده در مالک Registry.</summary>
    public static AudienceMaster Create(Guid id, AudienceScope scope, AudienceReferenceKind kind, string code,
        IReadOnlyList<AudienceLabelValue> labels, DateTimeOffset now)
    {
        RequireScope(scope, kind);
        if (id == Guid.Empty) Invalid();
        var normalized = code?.Trim().ToUpperInvariant() ?? "";
        if (normalized.Length is < 1 or > 64 || normalized.Any(c => !(c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-'))) Invalid();
        var entity = new AudienceMaster { Id = id, TenantKey = scope.TenantId ?? "", Market = scope.Market,
            SellerKey = scope.SellerPartyId ?? Guid.Empty, Kind = kind, Code = normalized, IsActive = true,
            Revision = 1, CreatedAt = now, UpdatedAt = now };
        entity.ApplyLabels(ValidateLabels(labels));
        return entity;
    }

    /// <summary>ویرایش ترجمه بدون تغییر نوع، مالکیت یا کد.</summary>
    public void Rename(long expectedRevision, IReadOnlyList<AudienceLabelValue> labels, DateTimeOffset now)
    {
        RequireRevision(expectedRevision);
        if (!IsActive) throw new ContractOperationException(CustomerAudienceErrorCodes.Retired);
        ApplyLabels(ValidateLabels(labels));
        Revision++;
        UpdatedAt = now;
    }

    /// <summary>بازنشستگی غیرمخرب مرجع.</summary>
    public void Retire(long expectedRevision, DateTimeOffset now)
    {
        RequireRevision(expectedRevision);
        if (!IsActive) throw new ContractOperationException(CustomerAudienceErrorCodes.Retired);
        IsActive = false;
        RetiredAt = now;
        Revision++;
        UpdatedAt = now;
    }

    /// <summary>فعال‌سازی دوباره مرجع بازنشسته؛ شناسه، کد و تاریخچه حفظ می‌شوند.</summary>
    public void Reactivate(long expectedRevision, DateTimeOffset now)
    {
        RequireRevision(expectedRevision);
        if (IsActive) throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
        IsActive = true;
        RetiredAt = null;
        Revision++;
        UpdatedAt = now;
    }

    /// <summary>ساخت کپی مستقل برای مصرف‌کننده.</summary>
    public AudienceReference ToReference() => new(Id, Kind, Code, IsActive, Revision,
        _labels.OrderBy(x => x.LanguageId).Select(x => new AudienceLabelValue(x.LanguageId, x.Text)).ToArray());

    private void RequireRevision(long expected)
    {
        if (expected != Revision || Revision == long.MaxValue)
            throw new ContractOperationException(CustomerAudienceErrorCodes.Conflict);
    }

    private static AudienceLabelValue[] ValidateLabels(IReadOnlyList<AudienceLabelValue> labels)
    {
        if (labels is null || labels.Count is < 1 or > 200) Invalid();
        var items = labels!.ToArray();
        if (items.Any(x => x is null || x.LanguageId == Guid.Empty || string.IsNullOrWhiteSpace(x.Text) || x.Text.Trim().Length > 128)
            || items.Select(x => x.LanguageId).Distinct().Count() != items.Length) Invalid();
        return items.Select(x => new AudienceLabelValue(x.LanguageId, x.Text.Trim())).ToArray();
    }

    private void ApplyLabels(AudienceLabelValue[] values)
    {
        var keep = values.Select(x => x.LanguageId).ToHashSet();
        _labels.RemoveAll(x => !keep.Contains(x.LanguageId));
        foreach (var value in values)
        {
            var existing = _labels.SingleOrDefault(x => x.LanguageId == value.LanguageId);
            if (existing is null) _labels.Add(new AudienceMasterLabel(Id, value.LanguageId, value.Text));
            else existing.Rename(value.Text);
        }
    }

    private static void Invalid() => throw new ContractOperationException(CustomerAudienceErrorCodes.Invalid);
}
